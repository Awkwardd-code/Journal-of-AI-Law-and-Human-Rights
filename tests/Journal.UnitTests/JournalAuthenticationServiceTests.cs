using Journal.Application.Authentication;
using Journal.Core;
using Journal.Core.Authentication;
using Microsoft.AspNetCore.Identity;

namespace Journal.UnitTests;

public sealed class JournalAuthenticationServiceTests
{
    private const string Email = "reader@example.org";
    private const string Password = "StrongPassword123!";

    [Fact]
    public void AssignedRolesSupportLegacySingleRoleAndOrderedMultipleRoles()
    {
        var legacyUser = new AuthUser { Role = JournalRoles.Reader };
        Assert.Equal(new[] { JournalRoles.Reader }, JournalRoles.GetAssignedRoles(legacyUser));

        var multiRoleUser = new AuthUser
        {
            Role = JournalRoles.Reader,
            Roles =
            [
                JournalRoles.Author,
                JournalRoles.Reviewer,
                JournalRoles.Editor,
                JournalRoles.Administrator,
                JournalRoles.Reader
            ]
        };

        Assert.Equal(
            new[] { JournalRoles.Administrator, JournalRoles.Editor, JournalRoles.Reviewer, JournalRoles.Author, JournalRoles.Reader },
            JournalRoles.GetAssignedRoles(multiRoleUser));
        Assert.Equal(JournalRoles.Administrator, JournalRoles.GetLandingRole(multiRoleUser));
    }

    [Fact]
    public async Task RegistrationCreatesReaderOnlyAfterValidEmailVerificationAndSessionCanBeRevoked()
    {
        var (service, repository, emailSender, timeProvider) = CreateService();

        var registration = await service.RegisterAsync(CreateRegistration(Email));

        Assert.Equal(AuthResultCode.Success, registration.Code);
        Assert.Empty(repository.Users);
        Assert.Equal(8, Assert.Single(emailSender.VerificationCodes).Length);

        var code = emailSender.VerificationCodes.Single();
        var verification = await service.VerifyEmailAsync(Email, code);

        Assert.True(verification.Succeeded);
        var user = Assert.Single(repository.Users.Values);
        Assert.Equal(JournalRoles.Reader, user.Role);
        Assert.True(user.EmailVerified);
        Assert.NotNull(verification.Value);
        Assert.Equal(timeProvider.GetUtcNow().UtcDateTime.AddDays(7), verification.Value.ExpiresAtUtc);

        var validated = await service.ValidateSessionAsync(verification.Value.SessionToken);
        Assert.NotNull(validated);
        Assert.True(await service.RevokeSessionAsync(user.Id, verification.Value.SessionToken));
        Assert.Null(await service.ValidateSessionAsync(verification.Value.SessionToken));
    }

    [Fact]
    public async Task WorkspaceProfileUpdatePersistsTrimmedDetails()
    {
        var (service, repository, emailSender, _) = CreateService();
        await service.RegisterAsync(CreateRegistration(Email));
        var session = await service.VerifyEmailAsync(Email, emailSender.VerificationCodes.Single());
        var user = Assert.IsType<AuthUser>(session.Value?.User);

        var result = await service.UpdateWorkspaceProfileAsync(user.Id, new ProfileUpdate(
            "  Ada ",
            " Lovelace  ",
            "  University of London ",
            "Research Fellow",
            "United Kingdom",
            "AI law, human rights",
            PhoneNumber: "+44 20 0000 0000",
            WebsiteUrl: "https://example.org/ada",
            LinkedInUrl: "https://www.linkedin.com/in/ada",
            Biography: "Legal scholar and researcher.",
            OrcidId: "0000-0001-2345-6789",
            PreferredLanguage: "English",
            TimeZone: "Europe/London"));

        Assert.True(result.Succeeded);
        Assert.NotNull(result.Value);
        Assert.Equal("Ada", result.Value.FirstName);
        Assert.Equal("Lovelace", result.Value.LastName);
        Assert.Equal("University of London", result.Value.Affiliation);
        Assert.Null(result.Value.ProfileImageUrl);
        Assert.Equal("https://example.org/ada", result.Value.WebsiteUrl);
        Assert.Equal("https://www.linkedin.com/in/ada", result.Value.LinkedInUrl);
        Assert.Equal("Europe/London", result.Value.TimeZone);
        Assert.Same(result.Value, repository.Users[user.Id]);
    }

    [Fact]
    public async Task WorkspaceProfilePersistsCloudinaryImageMetadata()
    {
        var (service, repository, emailSender, _) = CreateService();
        await service.RegisterAsync(CreateRegistration(Email));
        var session = await service.VerifyEmailAsync(Email, emailSender.VerificationCodes.Single());
        var user = Assert.IsType<AuthUser>(session.Value?.User);
        var asset = new ImageAsset
        {
            PublicId = "journal/profile-images/reviewers/profile-test",
            AssetId = "cloudinary-asset-id",
            SecureUrl = "https://res.cloudinary.com/test-cloud/image/upload/profile-test.jpg",
            Format = "jpg",
            ResourceType = "image",
            Width = 480,
            Height = 480,
            FileSize = 12_345,
            Folder = "journal/profile-images/reviewers",
            CreatedAtUtc = DateTime.UtcNow,
            UpdatedAtUtc = DateTime.UtcNow
        };

        var result = await service.UpdateWorkspaceProfileAsync(user.Id, new ProfileUpdate(
            "Ada",
            "Lovelace",
            null,
            null,
            null,
            null,
            asset.SecureUrl,
            UpdateProfileImage: true,
            ProfileImage: asset));

        Assert.True(result.Succeeded);
        Assert.Equal(asset.PublicId, result.Value?.ProfileImage?.PublicId);
        Assert.Equal(asset.SecureUrl, result.Value?.ProfileImageUrl);
        Assert.Equal(asset.Width, repository.Users[user.Id].ProfileImage?.Width);
    }

    [Theory]
    [InlineData("javascript:alert(1)", "https://example.org/photo.png")]
    [InlineData("https://example.org", "//example.org/photo.png")]
    public async Task WorkspaceProfileUpdateRejectsUnsafeReferences(string website, string image)
    {
        var (service, repository, emailSender, _) = CreateService();
        await service.RegisterAsync(CreateRegistration(Email));
        var session = await service.VerifyEmailAsync(Email, emailSender.VerificationCodes.Single());
        var user = Assert.IsType<AuthUser>(session.Value?.User);

        var result = await service.UpdateWorkspaceProfileAsync(user.Id, new ProfileUpdate(
            "Ada", "Lovelace", null, null, null, null, image, null, website,
            UpdateProfileImage: true));

        Assert.Equal(AuthResultCode.InvalidInput, result.Code);
        Assert.Null(result.Value);
        Assert.Equal("Alex", repository.Users[user.Id].FirstName);
        Assert.Null(repository.Users[user.Id].ProfileImageUrl);
    }

    [Fact]
    public async Task VerificationAttemptsLockAndExpiredCodesCanBeResentWithoutCreatingAnAccount()
    {
        var (service, repository, emailSender, timeProvider) = CreateService(maximumVerificationAttempts: 2);

        await service.RegisterAsync(CreateRegistration(Email));
        var code = emailSender.VerificationCodes.Single();
        var wrongCode = (code[0] == '2' ? "3" : "2") + code[1..];

        Assert.Equal(
            AuthResultCode.InvalidVerificationCode,
            (await service.VerifyEmailAsync(Email, wrongCode)).Code);
        Assert.Equal(
            AuthResultCode.TooManyVerificationAttempts,
            (await service.VerifyEmailAsync(Email, wrongCode)).Code);
        Assert.Equal(AuthResultCode.TooManyVerificationAttempts,
            (await service.VerifyEmailAsync(Email, code)).Code);
        Assert.Empty(repository.Users);
        Assert.Equal(AuthResultCode.VerificationPending,
            (await service.ResendVerificationCodeAsync(Email)).Code);
        timeProvider.Advance(TimeSpan.FromSeconds(60));
        Assert.Equal(AuthResultCode.Success,
            (await service.ResendVerificationCodeAsync(Email)).Code);
        Assert.True((await service.VerifyEmailAsync(Email, emailSender.VerificationCodes.Last())).Succeeded);

        await service.RegisterAsync(CreateRegistration("expired@example.org"));
        Assert.Single(repository.Users);
        timeProvider.Advance(TimeSpan.FromMinutes(5));

        Assert.Equal(AuthResultCode.VerificationExpired,
            (await service.VerifyEmailAsync("expired@example.org", emailSender.VerificationCodes.Last())).Code);
        Assert.Single(repository.Users);
        Assert.Equal(AuthResultCode.Success,
            (await service.ResendVerificationCodeAsync("expired@example.org")).Code);
        var newCode = emailSender.VerificationCodes.Last();
        var verified = await service.VerifyEmailAsync("expired@example.org", newCode);

        Assert.True(verified.Succeeded);
        Assert.Equal(2, repository.Users.Count);
    }

    [Fact]
    public async Task PasswordResetIsEnumerationNeutralOneTimeAndInvalidatesExistingSessions()
    {
        var (service, repository, emailSender, _) = CreateService();
        await service.RegisterAsync(CreateRegistration(Email));
        var login = await service.VerifyEmailAsync(Email, emailSender.VerificationCodes.Single());
        Assert.NotNull(login.Value);

        var knownRequest = await service.RequestPasswordResetAsync(Email, "https://journal.example");
        var unknownRequest = await service.RequestPasswordResetAsync("unknown@example.org", "https://journal.example");

        Assert.Equal(knownRequest.Code, unknownRequest.Code);
        Assert.Equal(AuthResultCode.ResetRequested, knownRequest.Code);
        Assert.Single(emailSender.PasswordResetUrls);
        var resetUrl = new Uri(emailSender.PasswordResetUrls.Single());
        var resetToken = Uri.UnescapeDataString(resetUrl.Query["?token=".Length..]);
        Assert.Equal(40, resetToken.Length);
        Assert.True(await service.IsPasswordResetTokenValidAsync(resetToken));

        var reset = await service.ResetPasswordAsync(resetToken, "BrandNewPassword456!", "BrandNewPassword456!");

        Assert.Equal(AuthResultCode.PasswordReset, reset.Code);
        Assert.False(await service.IsPasswordResetTokenValidAsync(resetToken));
        Assert.Equal(
            AuthResultCode.InvalidResetToken,
            (await service.ResetPasswordAsync(resetToken, "BrandNewPassword456!", "BrandNewPassword456!")).Code);
        Assert.Null(await service.ValidateSessionAsync(login.Value.SessionToken));
        Assert.Equal(
            AuthResultCode.InvalidCredentials,
            (await service.LoginAsync(Email, Password)).Code);
        Assert.Equal(AuthResultCode.Success, (await service.LoginAsync(Email, "BrandNewPassword456!")).Code);
        Assert.Single(repository.ResetTokens.Values, token => token.ConsumedAtUtc is not null);
    }

    [Fact]
    public async Task AccountPreferencesAreSavedToTheAuthenticatedUser()
    {
        var (service, repository, emailSender, _) = CreateService();
        await service.RegisterAsync(CreateRegistration(Email));
        var verified = await service.VerifyEmailAsync(Email, emailSender.VerificationCodes.Single());
        var session = Assert.IsType<AuthenticatedSession>(verified.Value);
        var user = session.User;
        var preferences = new AccountPreferences
        {
            ShowProfileInDirectory = true,
            EmailCallsForPapers = true,
            ShareReadingHistory = true
        };

        var result = await service.UpdatePreferencesAsync(user.Id, preferences);

        Assert.True(result.Succeeded);
        Assert.Same(preferences, repository.Users[user.Id].Preferences);
    }

    [Fact]
    public async Task ChangingPasswordRequiresCurrentPasswordAndRevokesExistingSessions()
    {
        var (service, repository, emailSender, _) = CreateService();
        await service.RegisterAsync(CreateRegistration(Email));
        var verified = await service.VerifyEmailAsync(Email, emailSender.VerificationCodes.Single());
        var session = Assert.IsType<AuthenticatedSession>(verified.Value);
        var user = session.User;

        var rejected = await service.ChangePasswordAsync(
            user.Id,
            new PasswordChange("incorrect", "BrandNewPassword456!", "BrandNewPassword456!"));
        Assert.Equal(AuthResultCode.InvalidCredentials, rejected.Code);
        Assert.NotNull(await service.ValidateSessionAsync(session.SessionToken));

        var changed = await service.ChangePasswordAsync(
            user.Id,
            new PasswordChange(Password, "BrandNewPassword456!", "BrandNewPassword456!"));

        Assert.Equal(AuthResultCode.PasswordChanged, changed.Code);
        Assert.Null(await service.ValidateSessionAsync(session.SessionToken));
        Assert.Equal(AuthResultCode.InvalidCredentials, (await service.LoginAsync(Email, Password)).Code);
        Assert.Equal(AuthResultCode.Success, (await service.LoginAsync(Email, "BrandNewPassword456!")).Code);
        Assert.Equal(1, repository.PasswordChangeCount);
    }

    [Fact]
    public async Task GoogleSubjectLinkTakesPrecedenceOverEmailMatchAndPreservesExistingAccountData()
    {
        var (service, repository, _, timeProvider) = CreateService();
        var linkedAccount = new AuthUser
        {
            Id = "linked-account",
            FirstName = "Existing",
            Email = "old-address@example.org",
            NormalizedEmail = "OLD-ADDRESS@EXAMPLE.ORG",
            EmailVerified = true,
            Role = JournalRoles.Administrator,
            Status = AccountStatuses.Active,
            ProfileImageUrl = "https://res.cloudinary.com/test/profile.jpg",
            ProfileImage = new ImageAsset
            {
                PublicId = "journal/profile-images/existing",
                SecureUrl = "https://res.cloudinary.com/test/profile.jpg"
            },
            Providers =
            [
                new AuthProviderIdentity
                {
                    Provider = "Google",
                    Subject = "stable-google-sub",
                    LinkedAtUtc = timeProvider.GetUtcNow().UtcDateTime.AddDays(-10)
                }
            ]
        };
        var emailMatchedAccount = new AuthUser
        {
            Id = "email-matched-account",
            Email = "reader@example.org",
            NormalizedEmail = "READER@EXAMPLE.ORG",
            EmailVerified = true,
            Role = JournalRoles.Reader,
            Status = AccountStatuses.Active
        };
        repository.Users.Add(linkedAccount.Id, linkedAccount);
        repository.Users.Add(emailMatchedAccount.Id, emailMatchedAccount);

        var result = await service.SignInWithGoogleAsync(new GoogleProfile(
            "stable-google-sub",
            "reader@example.org",
            true,
            "New first name",
            "New last name",
            "https://google.example/photo.jpg"));

        var session = Assert.IsType<AuthenticatedSession>(result.Value);
        Assert.Equal(linkedAccount.Id, session.User.Id);
        Assert.Equal(JournalRoles.Administrator, session.User.Role);
        Assert.Equal("Existing", session.User.FirstName);
        Assert.Equal("old-address@example.org", session.User.Email);
        Assert.Equal("https://res.cloudinary.com/test/profile.jpg", session.User.ProfileImageUrl);
        Assert.Equal(timeProvider.GetUtcNow().UtcDateTime,
            Assert.Single(linkedAccount.Providers).LastUsedAtUtc);
        Assert.Empty(emailMatchedAccount.Providers);
    }

    [Fact]
    public async Task GoogleSignInLinksVerifiedMatchingEmailAndStoresProviderMetadata()
    {
        var (service, repository, _, timeProvider) = CreateService();
        var account = new AuthUser
        {
            Id = "existing-account",
            FirstName = "",
            LastName = "Existing",
            Email = Email,
            NormalizedEmail = "READER@EXAMPLE.ORG",
            EmailVerified = true,
            PasswordHash = "existing-password-hash",
            Role = JournalRoles.Author,
            Status = AccountStatuses.Active
        };
        repository.Users.Add(account.Id, account);

        var result = await service.SignInWithGoogleAsync(new GoogleProfile(
            "new-google-sub",
            " Reader@Example.org ",
            true,
            "Google first name",
            "Google last name",
            "https://google.example/photo.jpg"));

        var session = Assert.IsType<AuthenticatedSession>(result.Value);
        Assert.Equal(account.Id, session.User.Id);
        Assert.Equal("Google first name", account.FirstName);
        Assert.Equal("Existing", account.LastName);
        Assert.Equal("existing-password-hash", account.PasswordHash);
        Assert.Equal(JournalRoles.Author, account.Role);
        var provider = Assert.Single(account.Providers);
        Assert.Equal("Google", provider.Provider);
        Assert.Equal("new-google-sub", provider.Subject);
        Assert.Equal("Reader@Example.org", provider.ProviderEmail);
        Assert.True(provider.ProviderEmailVerified);
        Assert.Equal(timeProvider.GetUtcNow().UtcDateTime, provider.LinkedAtUtc);
        Assert.Equal(timeProvider.GetUtcNow().UtcDateTime, provider.LastUsedAtUtc);
    }

    [Fact]
    public async Task GoogleSignInDoesNotReplaceAnExistingGoogleIdentityOnEmailMatch()
    {
        var (service, repository, _, _) = CreateService();
        var account = new AuthUser
        {
            Id = "existing-account",
            Email = Email,
            NormalizedEmail = "READER@EXAMPLE.ORG",
            EmailVerified = true,
            Role = JournalRoles.Reader,
            Status = AccountStatuses.Active,
            Providers =
            [
                new AuthProviderIdentity { Provider = "Google", Subject = "different-google-sub" }
            ]
        };
        repository.Users.Add(account.Id, account);

        var result = await service.SignInWithGoogleAsync(new GoogleProfile(
            "new-google-sub", Email, true, "First", "Last", null));

        Assert.Equal(AuthResultCode.ProviderConflict, result.Code);
        Assert.Equal("different-google-sub", Assert.Single(account.Providers).Subject);
    }

    private static RegistrationInput CreateRegistration(string email) => new(
        "Alex",
        "Reader",
        email,
        Password,
        Password,
        "Research Institute",
        "Researcher",
        "Canada",
        "AI law and human rights",
        false);

    private static (
        JournalAuthenticationService Service,
        FakeAuthenticationRepository Repository,
        FakeEmailSender EmailSender,
        ManualTimeProvider TimeProvider) CreateService(int maximumVerificationAttempts = 5)
    {
        var repository = new FakeAuthenticationRepository();
        var emailSender = new FakeEmailSender();
        var timeProvider = new ManualTimeProvider(new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero));
        var options = new AuthenticationServiceOptions
        {
            MaximumVerificationAttempts = maximumVerificationAttempts
        };
        var service = new JournalAuthenticationService(
            repository,
            emailSender,
            new PasswordHasher<AuthUser>(),
            new PasswordHasher<PendingRegistration>(),
            options,
            timeProvider);
        return (service, repository, emailSender, timeProvider);
    }

    private sealed class ManualTimeProvider(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan duration) => _now = _now.Add(duration);
    }

    private sealed class FakeEmailSender : IEmailSender
    {
        public List<string> VerificationCodes { get; } = [];
        public List<string> PasswordResetUrls { get; } = [];

        public Task SendVerificationCodeAsync(
            string email,
            string firstName,
            string code,
            DateTime expiresAtUtc,
            CancellationToken cancellationToken = default)
        {
            VerificationCodes.Add(code);
            return Task.CompletedTask;
        }

        public Task SendPasswordResetAsync(
            string email,
            string firstName,
            string resetUrl,
            DateTime expiresAtUtc,
            CancellationToken cancellationToken = default)
        {
            PasswordResetUrls.Add(resetUrl);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeAuthenticationRepository : IAuthenticationRepository
    {
        private readonly Dictionary<string, PendingRegistration> _pendingById = [];
        private readonly Dictionary<string, PasswordResetToken> _resetById = [];
        private readonly Dictionary<string, AuthSession> _sessionsByHash = [];

        public Dictionary<string, AuthUser> Users { get; } = [];
        public Dictionary<string, PendingRegistration> PendingByEmail { get; } = [];
        public Dictionary<string, PasswordResetToken> ResetTokens { get; } = [];
        public int RevokedAllSessionsCount { get; private set; }
        public int PasswordChangeCount { get; private set; }

        public Task<AuthUser?> FindUserByEmailAsync(string normalizedEmail, CancellationToken cancellationToken = default) =>
            Task.FromResult(Users.Values.FirstOrDefault(user => user.NormalizedEmail == normalizedEmail));

        public Task<AuthUser?> FindUserByIdAsync(string userId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Users.GetValueOrDefault(userId));

        public Task<AuthUser?> FindUserByProviderAsync(string provider, string subject, CancellationToken cancellationToken = default) =>
            Task.FromResult(Users.Values.FirstOrDefault(user =>
                user.Providers.Any(identity => identity.Provider == provider && identity.Subject == subject)));

        public Task<bool> TryCreatePendingRegistrationAsync(PendingRegistration registration, CancellationToken cancellationToken = default)
        {
            if (PendingByEmail.ContainsKey(registration.NormalizedEmail) ||
                Users.Values.Any(user => user.NormalizedEmail == registration.NormalizedEmail))
            {
                return Task.FromResult(false);
            }

            PendingByEmail.Add(registration.NormalizedEmail, registration);
            _pendingById.Add(registration.Id, registration);
            return Task.FromResult(true);
        }

        public Task<PendingRegistration?> FindPendingRegistrationAsync(string normalizedEmail, CancellationToken cancellationToken = default) =>
            Task.FromResult(PendingByEmail.GetValueOrDefault(normalizedEmail));

        public Task<bool> TryReplaceVerificationCodeAsync(
            string pendingRegistrationId,
            string verificationCodeHash,
            DateTime sentAtUtc,
            DateTime expiresAtUtc,
            DateTime resendCutoffUtc,
            CancellationToken cancellationToken = default)
        {
            if (!_pendingById.TryGetValue(pendingRegistrationId, out var pending) ||
                pending.Status is not ("Pending" or "Locked") ||
                pending.LastVerificationSentAtUtc > resendCutoffUtc)
            {
                return Task.FromResult(false);
            }

            pending.VerificationCodeHash = verificationCodeHash;
            pending.LastVerificationSentAtUtc = sentAtUtc;
            pending.VerificationExpiresAtUtc = expiresAtUtc;
            pending.VerificationAttempts = 0;
            pending.Status = "Pending";
            return Task.FromResult(true);
        }

        public Task<bool> TryIncrementVerificationAttemptsAsync(
            string pendingRegistrationId,
            int maximumAttempts,
            CancellationToken cancellationToken = default)
        {
            if (!_pendingById.TryGetValue(pendingRegistrationId, out var pending) ||
                pending.Status != "Pending" ||
                pending.VerificationAttempts >= maximumAttempts)
            {
                return Task.FromResult(false);
            }

            pending.VerificationAttempts++;
            if (pending.VerificationAttempts >= maximumAttempts)
            {
                pending.Status = "Locked";
                return Task.FromResult(false);
            }

            return Task.FromResult(true);
        }

        public Task<RegistrationCompletionStatus> CompletePendingRegistrationAsync(
            string pendingRegistrationId,
            string expectedVerificationCodeHash,
            AuthUser user,
            DateTime nowUtc,
            CancellationToken cancellationToken = default)
        {
            if (!_pendingById.TryGetValue(pendingRegistrationId, out var pending) ||
                pending.Status != "Pending" ||
                pending.VerificationCodeHash != expectedVerificationCodeHash ||
                pending.VerificationExpiresAtUtc <= nowUtc)
            {
                return Task.FromResult(RegistrationCompletionStatus.AlreadyCompleted);
            }

            if (Users.Values.Any(existing => existing.NormalizedEmail == user.NormalizedEmail))
            {
                return Task.FromResult(RegistrationCompletionStatus.EmailAlreadyRegistered);
            }

            pending.Status = "Completed";
            Users.Add(user.Id, user);
            return Task.FromResult(RegistrationCompletionStatus.Completed);
        }

        public Task DeletePendingRegistrationAsync(string pendingRegistrationId, CancellationToken cancellationToken = default)
        {
            if (_pendingById.Remove(pendingRegistrationId, out var pending))
            {
                PendingByEmail.Remove(pending.NormalizedEmail);
            }

            return Task.CompletedTask;
        }

        public Task<bool> TryCreateUserAsync(AuthUser user, CancellationToken cancellationToken = default)
        {
            if (Users.Values.Any(existing => existing.NormalizedEmail == user.NormalizedEmail))
            {
                return Task.FromResult(false);
            }

            Users.Add(user.Id, user);
            return Task.FromResult(true);
        }

        public Task<bool> TryLinkProviderAsync(string userId, AuthProviderIdentity provider, CancellationToken cancellationToken = default)
        {
            if (!Users.TryGetValue(userId, out var user) ||
                Users.Values.Any(existing => existing.Providers.Any(identity =>
                    identity.Provider == provider.Provider && identity.Subject == provider.Subject)))
            {
                return Task.FromResult(false);
            }

            user.Providers.Add(provider);
            return Task.FromResult(true);
        }

        public Task<bool> UpdateProviderLastUsedAsync(
            string userId,
            string provider,
            string subject,
            DateTime lastUsedAtUtc,
            CancellationToken cancellationToken = default)
        {
            var identity = Users.GetValueOrDefault(userId)?.Providers.FirstOrDefault(candidate =>
                candidate.Provider == provider && candidate.Subject == subject);
            if (identity is null)
            {
                return Task.FromResult(false);
            }

            identity.LastUsedAtUtc = lastUsedAtUtc;
            return Task.FromResult(true);
        }

        public Task<AuthUser?> SynchronizeMissingGoogleProfileAsync(
            string userId,
            string firstName,
            string lastName,
            string? profileImageUrl,
            CancellationToken cancellationToken = default)
        {
            if (!Users.TryGetValue(userId, out var user))
            {
                return Task.FromResult<AuthUser?>(null);
            }

            if (string.IsNullOrWhiteSpace(user.FirstName)) user.FirstName = firstName;
            if (string.IsNullOrWhiteSpace(user.LastName)) user.LastName = lastName;
            if (user.ProfileImage is null && string.IsNullOrWhiteSpace(user.ProfileImageUrl))
            {
                user.ProfileImageUrl = profileImageUrl;
            }
            return Task.FromResult<AuthUser?>(user);
        }

        public Task<int> RecordLoginFailureAsync(
            string userId,
            int maximumFailures,
            DateTime nowUtc,
            DateTime lockoutUntilUtc,
            CancellationToken cancellationToken = default)
        {
            if (!Users.TryGetValue(userId, out var user))
            {
                return Task.FromResult(maximumFailures);
            }

            if (user.LockoutUntilUtc <= nowUtc)
            {
                user.FailedLoginCount = 0;
                user.LockoutUntilUtc = null;
            }

            user.FailedLoginCount++;
            if (user.FailedLoginCount >= maximumFailures)
            {
                user.LockoutUntilUtc = lockoutUntilUtc;
            }

            return Task.FromResult(user.FailedLoginCount);
        }

        public Task ClearLoginFailuresAsync(string userId, CancellationToken cancellationToken = default)
        {
            if (Users.TryGetValue(userId, out var user))
            {
                user.FailedLoginCount = 0;
                user.LockoutUntilUtc = null;
            }

            return Task.CompletedTask;
        }

        public Task UpdatePasswordHashAsync(string userId, string passwordHash, CancellationToken cancellationToken = default)
        {
            if (Users.TryGetValue(userId, out var user)) user.PasswordHash = passwordHash;
            return Task.CompletedTask;
        }

        public Task<bool> ChangePasswordAsync(
            string userId,
            string passwordHash,
            DateTime nowUtc,
            CancellationToken cancellationToken = default)
        {
            if (!Users.TryGetValue(userId, out var user) ||
                !string.Equals(user.Status, AccountStatuses.Active, StringComparison.Ordinal))
            {
                return Task.FromResult(false);
            }

            PasswordChangeCount++;
            user.PasswordHash = passwordHash;
            user.FailedLoginCount = 0;
            user.LockoutUntilUtc = null;
            user.SecurityVersion++;
            foreach (var session in _sessionsByHash.Values.Where(session =>
                         session.UserId == userId && session.RevokedAtUtc is null))
            {
                session.RevokedAtUtc = nowUtc;
            }

            return Task.FromResult(true);
        }

        public Task<bool> TryClaimPasswordResetRequestAsync(
            string userId,
            DateTime requestedAtUtc,
            DateTime resendCutoffUtc,
            CancellationToken cancellationToken = default)
        {
            if (!Users.TryGetValue(userId, out var user) ||
                user.LastPasswordResetRequestedAtUtc > resendCutoffUtc)
            {
                return Task.FromResult(false);
            }

            user.LastPasswordResetRequestedAtUtc = requestedAtUtc;
            return Task.FromResult(true);
        }

        public Task ReplacePasswordResetTokenAsync(PasswordResetToken token, CancellationToken cancellationToken = default)
        {
            foreach (var existing in ResetTokens.Values.Where(existing =>
                         existing.UserId == token.UserId && existing.ConsumedAtUtc is null))
            {
                existing.ConsumedAtUtc = token.CreatedAtUtc;
            }

            ResetTokens[token.TokenHash] = token;
            _resetById[token.Id] = token;
            return Task.CompletedTask;
        }

        public Task<PasswordResetToken?> FindPasswordResetTokenAsync(string tokenHash, CancellationToken cancellationToken = default) =>
            Task.FromResult(ResetTokens.GetValueOrDefault(tokenHash));

        public Task<bool> ConsumePasswordResetTokenAsync(
            string tokenId,
            string tokenHash,
            string newPasswordHash,
            DateTime nowUtc,
            CancellationToken cancellationToken = default)
        {
            if (!_resetById.TryGetValue(tokenId, out var reset) ||
                reset.TokenHash != tokenHash ||
                reset.ConsumedAtUtc.HasValue ||
                reset.ExpiresAtUtc <= nowUtc ||
                !Users.TryGetValue(reset.UserId, out var user))
            {
                return Task.FromResult(false);
            }

            reset.ConsumedAtUtc = nowUtc;
            user.PasswordHash = newPasswordHash;
            user.FailedLoginCount = 0;
            user.LockoutUntilUtc = null;
            user.SecurityVersion++;
            foreach (var session in _sessionsByHash.Values.Where(session => session.UserId == user.Id))
            {
                session.RevokedAtUtc = nowUtc;
            }

            return Task.FromResult(true);
        }

        public Task RevokePasswordResetTokenAsync(string tokenId, DateTime nowUtc, CancellationToken cancellationToken = default)
        {
            if (_resetById.TryGetValue(tokenId, out var reset)) reset.ConsumedAtUtc = nowUtc;
            return Task.CompletedTask;
        }

        public Task CreateSessionAsync(AuthSession session, CancellationToken cancellationToken = default)
        {
            _sessionsByHash.Add(session.SessionIdHash, session);
            return Task.CompletedTask;
        }

        public Task<AuthSession?> FindSessionAsync(string sessionIdHash, CancellationToken cancellationToken = default) =>
            Task.FromResult(_sessionsByHash.GetValueOrDefault(sessionIdHash));

        public Task TouchSessionAsync(
            string sessionIdHash,
            DateTime nowUtc,
            DateTime activityCutoffUtc,
            CancellationToken cancellationToken = default)
        {
            if (_sessionsByHash.TryGetValue(sessionIdHash, out var session) &&
                session.LastActivityAtUtc <= activityCutoffUtc)
            {
                session.LastActivityAtUtc = nowUtc;
            }

            return Task.CompletedTask;
        }

        public Task<List<AuthSession>> GetActiveSessionsAsync(string userId, DateTime nowUtc, CancellationToken cancellationToken = default) =>
            Task.FromResult(_sessionsByHash.Values.Where(session =>
                session.UserId == userId &&
                session.RevokedAtUtc is null &&
                session.ExpiresAtUtc > nowUtc).ToList());

        public Task<bool> RevokeSessionAsync(
            string userId,
            string sessionIdHash,
            DateTime nowUtc,
            CancellationToken cancellationToken = default)
        {
            if (!_sessionsByHash.TryGetValue(sessionIdHash, out var session) ||
                session.UserId != userId ||
                session.RevokedAtUtc.HasValue)
            {
                return Task.FromResult(false);
            }

            session.RevokedAtUtc = nowUtc;
            return Task.FromResult(true);
        }

        public Task<bool> RevokeSessionByIdAsync(string userId, string sessionId, DateTime nowUtc, CancellationToken cancellationToken = default)
        {
            var session = _sessionsByHash.Values.FirstOrDefault(candidate =>
                candidate.UserId == userId && candidate.Id == sessionId && candidate.RevokedAtUtc is null);
            if (session is null) return Task.FromResult(false);
            session.RevokedAtUtc = nowUtc;
            return Task.FromResult(true);
        }

        public Task RevokeAllSessionsAsync(string userId, DateTime nowUtc, CancellationToken cancellationToken = default)
        {
            RevokedAllSessionsCount++;
            foreach (var session in _sessionsByHash.Values.Where(session =>
                         session.UserId == userId && session.RevokedAtUtc is null))
            {
                session.RevokedAtUtc = nowUtc;
            }

            return Task.CompletedTask;
        }

        public Task<AuthUser?> UpdateProfileAsync(
            string userId,
            string firstName,
            string lastName,
            string? affiliation,
            string? designation,
            string? country,
            string? researchInterests,
            CancellationToken cancellationToken = default)
        {
            if (!Users.TryGetValue(userId, out var user)) return Task.FromResult<AuthUser?>(null);
            user.FirstName = firstName;
            user.LastName = lastName;
            user.Affiliation = affiliation;
            user.Designation = designation;
            user.Country = country;
            user.ResearchInterests = researchInterests;
            return Task.FromResult<AuthUser?>(user);
        }

        public Task<AuthUser?> UpdateWorkspaceProfileAsync(
            string userId,
            AuthProfileUpdate profile,
            CancellationToken cancellationToken = default)
        {
            if (!Users.TryGetValue(userId, out var user)) return Task.FromResult<AuthUser?>(null);
            user.FirstName = profile.FirstName;
            user.LastName = profile.LastName;
            user.Affiliation = profile.Affiliation;
            user.Designation = profile.Designation;
            user.Country = profile.Country;
            user.ResearchInterests = profile.ResearchInterests;
            if (profile.UpdateProfileImage)
            {
                user.ProfileImageUrl = profile.ProfileImage?.SecureUrl;
                user.ProfileImage = profile.ProfileImage;
            }
            user.PhoneNumber = profile.PhoneNumber;
            user.WebsiteUrl = profile.WebsiteUrl;
            user.LinkedInUrl = profile.LinkedInUrl;
            user.Biography = profile.Biography;
            user.OrcidId = profile.OrcidId;
            user.PreferredLanguage = profile.PreferredLanguage;
            user.TimeZone = profile.TimeZone;
            return Task.FromResult<AuthUser?>(user);
        }

        public Task<bool> IsProfileImageReferencedAsync(
            string publicId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Users.Values.Any(user => user.ProfileImage?.PublicId == publicId));

        public Task<AuthUser?> UpdatePreferencesAsync(
            string userId,
            AccountPreferences preferences,
            CancellationToken cancellationToken = default)
        {
            if (!Users.TryGetValue(userId, out var user)) return Task.FromResult<AuthUser?>(null);
            user.Preferences = preferences;
            return Task.FromResult<AuthUser?>(user);
        }
    }
}
