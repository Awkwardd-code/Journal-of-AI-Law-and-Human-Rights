using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text;
using Journal.Core;
using Journal.Core.Authentication;
using Microsoft.AspNetCore.Identity;

namespace Journal.Application.Authentication;

public sealed class JournalAuthenticationService : IJournalAuthenticationService
{
    private const string GoogleProvider = "Google";
    private const string VerificationAlphabet = "23456789ABCDEFGHJKLMNPQRSTUVWXYZ";
    private readonly IAuthenticationRepository _repository;
    private readonly IEmailSender _emailSender;
    private readonly IPasswordHasher<AuthUser> _passwordHasher;
    private readonly IPasswordHasher<PendingRegistration> _verificationCodeHasher;
    private readonly AuthenticationServiceOptions _options;
    private readonly TimeProvider _timeProvider;

    public JournalAuthenticationService(
        IAuthenticationRepository repository,
        IEmailSender emailSender,
        IPasswordHasher<AuthUser> passwordHasher,
        IPasswordHasher<PendingRegistration> verificationCodeHasher,
        AuthenticationServiceOptions options,
        TimeProvider timeProvider)
    {
        _repository = repository;
        _emailSender = emailSender;
        _passwordHasher = passwordHasher;
        _verificationCodeHasher = verificationCodeHasher;
        _options = options;
        _timeProvider = timeProvider;
    }

    public async Task<AuthResult<VerificationDispatch>> RegisterAsync(
        RegistrationInput input,
        CancellationToken cancellationToken = default)
    {
        if (!IsValidRegistration(input))
        {
            return new(AuthResultCode.InvalidInput);
        }

        var email = input.Email.Trim();
        var normalizedEmail = NormalizeEmail(email);
        if (await _repository.FindUserByEmailAsync(normalizedEmail, cancellationToken) is not null)
        {
            return new(AuthResultCode.EmailAlreadyRegistered);
        }

        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var existingPending = await _repository.FindPendingRegistrationAsync(normalizedEmail, cancellationToken);
        if (existingPending is not null)
        {
            if (existingPending.Status == "Pending" && existingPending.VerificationExpiresAtUtc > now)
            {
                var resendAfter = existingPending.LastVerificationSentAtUtc
                    .AddSeconds(_options.VerificationResendSeconds);
                return new(
                    AuthResultCode.VerificationPending,
                    new(existingPending.VerificationExpiresAtUtc, resendAfter));
            }
            if (existingPending.Status == "Processing" && existingPending.VerificationExpiresAtUtc > now)
            {
                return new(AuthResultCode.VerificationPending);
            }
            if (existingPending.Status == "Locked" && existingPending.VerificationExpiresAtUtc > now)
            {
                return new(AuthResultCode.TooManyVerificationAttempts);
            }

            await _repository.DeletePendingRegistrationAsync(existingPending.Id, cancellationToken);
        }

        var code = GenerateVerificationCode();
        var expiresAt = now.AddMinutes(_options.VerificationCodeMinutes);
        var pending = new PendingRegistration
        {
            FirstName = input.FirstName.Trim(),
            LastName = input.LastName.Trim(),
            Email = email,
            NormalizedEmail = normalizedEmail,
            PasswordHash = _passwordHasher.HashPassword(
                new AuthUser { Email = email, NormalizedEmail = normalizedEmail },
                input.Password),
            Affiliation = TrimToNull(input.Affiliation),
            Designation = TrimToNull(input.Designation),
            Country = TrimToNull(input.Country),
            ResearchInterests = TrimToNull(input.ResearchInterests),
            NewsletterConsent = input.NewsletterConsent,
            VerificationCodeHash = _verificationCodeHasher.HashPassword(new PendingRegistration(), code),
            VerificationExpiresAtUtc = expiresAt,
            LastVerificationSentAtUtc = now
        };

        if (!await _repository.TryCreatePendingRegistrationAsync(pending, cancellationToken))
        {
            return new(AuthResultCode.VerificationPending);
        }

        try
        {
            await _emailSender.SendVerificationCodeAsync(
                email,
                pending.FirstName,
                code,
                expiresAt,
                cancellationToken);
        }
        catch (EmailDeliveryException)
        {
            await _repository.DeletePendingRegistrationAsync(pending.Id, cancellationToken);
            return new(AuthResultCode.EmailUnavailable);
        }

        return new(
            AuthResultCode.Success,
            new(expiresAt, now.AddSeconds(_options.VerificationResendSeconds)));
    }

    public async Task<AuthResult<VerificationDispatch>> ResendVerificationCodeAsync(
        string email,
        CancellationToken cancellationToken = default)
    {
        if (!IsValidEmail(email))
        {
            return new(AuthResultCode.InvalidInput);
        }

        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var pending = await _repository.FindPendingRegistrationAsync(NormalizeEmail(email), cancellationToken);
        if (pending is null || pending.Status is not ("Pending" or "Locked"))
        {
            return new(AuthResultCode.VerificationExpired);
        }

        var code = GenerateVerificationCode();
        var expiresAt = now.AddMinutes(_options.VerificationCodeMinutes);
        var resendCutoff = now.AddSeconds(-_options.VerificationResendSeconds);
        var codeHash = _verificationCodeHasher.HashPassword(new PendingRegistration(), code);
        if (!await _repository.TryReplaceVerificationCodeAsync(
                pending.Id,
                codeHash,
                now,
                expiresAt,
                resendCutoff,
                cancellationToken))
        {
            return new(
                AuthResultCode.VerificationPending,
                new(pending.VerificationExpiresAtUtc,
                    pending.LastVerificationSentAtUtc.AddSeconds(_options.VerificationResendSeconds)));
        }

        try
        {
            await _emailSender.SendVerificationCodeAsync(
                pending.Email,
                pending.FirstName,
                code,
                expiresAt,
                cancellationToken);
        }
        catch (EmailDeliveryException)
        {
            return new(AuthResultCode.EmailUnavailable);
        }

        return new(AuthResultCode.Success, new(expiresAt, now.AddSeconds(_options.VerificationResendSeconds)));
    }

    public async Task<AuthResult<AuthenticatedSession>> VerifyEmailAsync(
        string email,
        string code,
        CancellationToken cancellationToken = default)
    {
        if (!IsValidEmail(email) || !IsValidVerificationCode(code))
        {
            return new(AuthResultCode.InvalidInput);
        }

        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var pending = await _repository.FindPendingRegistrationAsync(NormalizeEmail(email), cancellationToken);
        if (pending?.Status == "Locked")
        {
            return new(AuthResultCode.TooManyVerificationAttempts);
        }
        if (pending is null || pending.Status != "Pending")
        {
            return new(AuthResultCode.VerificationExpired);
        }

        if (pending.VerificationExpiresAtUtc <= now)
        {
            return new(AuthResultCode.VerificationExpired);
        }

        var verification = _verificationCodeHasher.VerifyHashedPassword(
            pending,
            pending.VerificationCodeHash,
            code.ToUpperInvariant());
        if (verification == PasswordVerificationResult.Failed)
        {
            var attemptRecorded = await _repository.TryIncrementVerificationAttemptsAsync(
                pending.Id,
                _options.MaximumVerificationAttempts,
                cancellationToken);
            return new(attemptRecorded
                ? AuthResultCode.InvalidVerificationCode
                : AuthResultCode.TooManyVerificationAttempts);
        }

        var user = new AuthUser
        {
            FirstName = pending.FirstName,
            LastName = pending.LastName,
            Email = pending.Email,
            NormalizedEmail = pending.NormalizedEmail,
            EmailVerified = true,
            Role = JournalRoles.Reader,
            Status = AccountStatuses.Active,
            PasswordHash = pending.PasswordHash,
            Affiliation = pending.Affiliation,
            Designation = pending.Designation,
            Country = pending.Country,
            ResearchInterests = pending.ResearchInterests,
            NewsletterConsent = pending.NewsletterConsent
        };

        var completion = await _repository.CompletePendingRegistrationAsync(
            pending.Id,
            pending.VerificationCodeHash,
            user,
            now,
            cancellationToken);
        if (completion == RegistrationCompletionStatus.EmailAlreadyRegistered)
        {
            return new(AuthResultCode.EmailAlreadyRegistered);
        }
        if (completion != RegistrationCompletionStatus.Completed)
        {
            return new(AuthResultCode.VerificationExpired);
        }

        return new(AuthResultCode.Success, await CreateSessionAsync(user, now, cancellationToken));
    }

    public async Task<AuthResult<AuthenticatedSession>> LoginAsync(
        string email,
        string password,
        CancellationToken cancellationToken = default)
    {
        if (!IsValidEmail(email) || string.IsNullOrEmpty(password))
        {
            return new(AuthResultCode.InvalidInput);
        }

        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var user = await _repository.FindUserByEmailAsync(NormalizeEmail(email), cancellationToken);
        if (user is null)
        {
            return new(AuthResultCode.InvalidCredentials);
        }

        if (!user.EmailVerified)
        {
            return new(AuthResultCode.EmailNotVerified);
        }
        if (!string.Equals(user.Status, AccountStatuses.Active, StringComparison.Ordinal))
        {
            return new(AuthResultCode.AccountUnavailable);
        }
        if (user.LockoutUntilUtc > now)
        {
            return new(AuthResultCode.AccountLocked);
        }
        if (string.IsNullOrEmpty(user.PasswordHash))
        {
            return new(AuthResultCode.GoogleOnlyAccount);
        }

        var verification = _passwordHasher.VerifyHashedPassword(user, user.PasswordHash, password);
        if (verification == PasswordVerificationResult.Failed)
        {
            var failures = await _repository.RecordLoginFailureAsync(
                user.Id,
                _options.MaximumLoginFailures,
                now,
                now.AddMinutes(_options.LoginLockoutMinutes),
                cancellationToken);
            return new(failures >= _options.MaximumLoginFailures
                ? AuthResultCode.AccountLocked
                : AuthResultCode.InvalidCredentials);
        }

        if (verification == PasswordVerificationResult.SuccessRehashNeeded)
        {
            user.PasswordHash = _passwordHasher.HashPassword(user, password);
            await _repository.UpdatePasswordHashAsync(user.Id, user.PasswordHash, cancellationToken);
        }

        await _repository.ClearLoginFailuresAsync(user.Id, cancellationToken);
        return new(AuthResultCode.Success, await CreateSessionAsync(user, now, cancellationToken));
    }

    public async Task<AuthResult<AuthenticatedSession>> SignInWithGoogleAsync(
        GoogleProfile profile,
        CancellationToken cancellationToken = default)
    {
        if (!profile.EmailVerified)
        {
            return new(AuthResultCode.ProviderEmailUnverified);
        }
        if (string.IsNullOrWhiteSpace(profile.Subject) || !IsValidEmail(profile.Email))
        {
            return new(AuthResultCode.InvalidInput);
        }

        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var provider = new AuthProviderIdentity
        {
            Provider = GoogleProvider,
            Subject = profile.Subject,
            ProviderEmail = profile.Email.Trim(),
            ProviderEmailVerified = profile.EmailVerified,
            LinkedAtUtc = now,
            LastUsedAtUtc = now
        };
        var user = await _repository.FindUserByProviderAsync(GoogleProvider, profile.Subject, cancellationToken);
        if (user is null)
        {
            user = await _repository.FindUserByEmailAsync(NormalizeEmail(profile.Email), cancellationToken);
            if (user is null)
            {
                var newUser = new AuthUser
                {
                    FirstName = Limit(profile.FirstName, 80) ?? "",
                    LastName = Limit(profile.LastName, 80) ?? "",
                    Email = profile.Email.Trim(),
                    NormalizedEmail = NormalizeEmail(profile.Email),
                    EmailVerified = true,
                    Role = JournalRoles.Reader,
                    Status = AccountStatuses.Active,
                    Providers = [provider]
                };
                if (await _repository.TryCreateUserAsync(newUser, cancellationToken))
                {
                    user = newUser;
                }
                else
                {
                    user = await _repository.FindUserByProviderAsync(
                               GoogleProvider, profile.Subject, cancellationToken)
                           ?? await _repository.FindUserByEmailAsync(
                               NormalizeEmail(profile.Email), cancellationToken);
                    if (user is null)
                    {
                        return new(AuthResultCode.ProviderConflict);
                    }
                }
            }
            else
            {
                if (!user.EmailVerified)
                {
                    return new(AuthResultCode.EmailNotVerified);
                }
                if (user.Providers.Any(identity =>
                        string.Equals(identity.Provider, GoogleProvider, StringComparison.Ordinal) &&
                        !string.Equals(identity.Subject, profile.Subject, StringComparison.Ordinal)))
                {
                    return new(AuthResultCode.ProviderConflict);
                }
                if (!await _repository.TryLinkProviderAsync(user.Id, provider, cancellationToken))
                {
                    var linkedUser = await _repository.FindUserByProviderAsync(
                        GoogleProvider, profile.Subject, cancellationToken);
                    if (linkedUser is null)
                    {
                        return new(AuthResultCode.ProviderConflict);
                    }

                    user = linkedUser;
                }
            }
        }

        if (!user.EmailVerified)
        {
            return new(AuthResultCode.EmailNotVerified);
        }
        if (!string.Equals(user.Status, AccountStatuses.Active, StringComparison.Ordinal))
        {
            return new(AuthResultCode.AccountUnavailable);
        }

        if (!user.Providers.Any(x =>
                string.Equals(x.Provider, GoogleProvider, StringComparison.Ordinal) &&
                string.Equals(x.Subject, profile.Subject, StringComparison.Ordinal)))
        {
            return new(AuthResultCode.ProviderConflict);
        }

        if (!await _repository.UpdateProviderLastUsedAsync(
                user.Id, GoogleProvider, profile.Subject, now, cancellationToken))
        {
            var currentUser = await _repository.FindUserByIdAsync(user.Id, cancellationToken);
            return currentUser is null ||
                   !string.Equals(currentUser.Status, AccountStatuses.Active, StringComparison.Ordinal)
                ? new(AuthResultCode.AccountUnavailable)
                : new(AuthResultCode.ProviderConflict);
        }

        user = await _repository.SynchronizeMissingGoogleProfileAsync(
            user.Id,
            Limit(profile.FirstName, 80) ?? "",
            Limit(profile.LastName, 80) ?? "",
            SanitizeGoogleProfileImage(profile.ProfileImageUrl),
            cancellationToken) ?? user;

        return new(AuthResultCode.Success, await CreateSessionAsync(user, now, cancellationToken));
    }

    public async Task<AuthResult> RequestPasswordResetAsync(
        string email,
        string publicBaseUrl,
        CancellationToken cancellationToken = default)
    {
        if (!IsValidEmail(email) || !Uri.TryCreate(publicBaseUrl, UriKind.Absolute, out var baseUri))
        {
            return new(AuthResultCode.InvalidInput);
        }

        var user = await _repository.FindUserByEmailAsync(NormalizeEmail(email), cancellationToken);
        if (user is null || !user.EmailVerified ||
            !string.Equals(user.Status, AccountStatuses.Active, StringComparison.Ordinal) ||
            string.IsNullOrEmpty(user.PasswordHash))
        {
            return new(AuthResultCode.ResetRequested);
        }

        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var resendCutoff = now.AddMinutes(-_options.PasswordResetResendMinutes);
        if (!await _repository.TryClaimPasswordResetRequestAsync(
                user.Id,
                now,
                resendCutoff,
                cancellationToken))
        {
            return new(AuthResultCode.ResetRequested);
        }

        var token = GeneratePasswordResetToken();
        var reset = new PasswordResetToken
        {
            UserId = user.Id,
            TokenHash = HashToken(token),
            ExpiresAtUtc = now.AddHours(_options.PasswordResetHours)
        };
        await _repository.ReplacePasswordResetTokenAsync(reset, cancellationToken);
        var resetUrl = $"{baseUri.AbsoluteUri.TrimEnd('/')}/Identity/Account/ResetPassword" +
                       $"?token={Uri.EscapeDataString(token)}";

        try
        {
            await _emailSender.SendPasswordResetAsync(
                user.Email,
                user.FirstName,
                resetUrl,
                reset.ExpiresAtUtc,
                cancellationToken);
        }
        catch (EmailDeliveryException)
        {
            await _repository.RevokePasswordResetTokenAsync(reset.Id, now, cancellationToken);
            throw;
        }

        return new(AuthResultCode.ResetRequested);
    }

    public async Task<bool> IsPasswordResetTokenValidAsync(
        string token,
        CancellationToken cancellationToken = default)
    {
        if (!IsValidResetToken(token))
        {
            return false;
        }

        var reset = await _repository.FindPasswordResetTokenAsync(HashToken(token), cancellationToken);
        return reset is not null &&
               reset.ConsumedAtUtc is null &&
               reset.ExpiresAtUtc > _timeProvider.GetUtcNow().UtcDateTime;
    }

    public async Task<AuthResult> ResetPasswordAsync(
        string token,
        string newPassword,
        string confirmPassword,
        CancellationToken cancellationToken = default)
    {
        if (!IsValidResetToken(token) ||
            !IsValidPassword(newPassword) ||
            !string.Equals(newPassword, confirmPassword, StringComparison.Ordinal))
        {
            return new(AuthResultCode.InvalidInput);
        }

        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var tokenHash = HashToken(token);
        var reset = await _repository.FindPasswordResetTokenAsync(tokenHash, cancellationToken);
        if (reset is null || reset.ConsumedAtUtc is not null || reset.ExpiresAtUtc <= now)
        {
            return new(AuthResultCode.InvalidResetToken);
        }

        var user = await _repository.FindUserByIdAsync(reset.UserId, cancellationToken);
        if (user is null || !string.Equals(user.Status, AccountStatuses.Active, StringComparison.Ordinal))
        {
            return new(AuthResultCode.InvalidResetToken);
        }

        var newHash = _passwordHasher.HashPassword(user, newPassword);
        var consumed = await _repository.ConsumePasswordResetTokenAsync(
            reset.Id,
            tokenHash,
            newHash,
            now,
            cancellationToken);
        return new(consumed ? AuthResultCode.PasswordReset : AuthResultCode.InvalidResetToken);
    }

    public async Task<SessionValidation?> ValidateSessionAsync(
        string sessionToken,
        CancellationToken cancellationToken = default)
    {
        if (!IsValidSessionToken(sessionToken))
        {
            return null;
        }

        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var session = await _repository.FindSessionAsync(HashToken(sessionToken), cancellationToken);
        if (session is null || session.RevokedAtUtc.HasValue || session.ExpiresAtUtc <= now)
        {
            return null;
        }

        var user = await _repository.FindUserByIdAsync(session.UserId, cancellationToken);
        if (user is null || !user.EmailVerified ||
            !string.Equals(user.Status, AccountStatuses.Active, StringComparison.Ordinal) ||
            user.SecurityVersion != session.SecurityVersion)
        {
            await _repository.RevokeSessionAsync(session.UserId, session.SessionIdHash, now, cancellationToken);
            return null;
        }

        await _repository.TouchSessionAsync(
            session.SessionIdHash,
            now,
            now.AddMinutes(-5),
            cancellationToken);
        return new(user, session.ExpiresAtUtc);
    }

    public async Task<AuthUser?> GetAccountAsync(
        string userId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            return null;
        }

        var user = await _repository.FindUserByIdAsync(userId, cancellationToken);
        return user is not null &&
               user.EmailVerified &&
               string.Equals(user.Status, AccountStatuses.Active, StringComparison.Ordinal)
            ? user
            : null;
    }

    public Task<bool> IsProfileImageReferencedAsync(
        string publicId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(publicId))
        {
            return Task.FromResult(false);
        }

        return _repository.IsProfileImageReferencedAsync(publicId, cancellationToken);
    }

    public async Task<bool> RevokeSessionAsync(
        string userId,
        string sessionToken,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(userId) || !IsValidSessionToken(sessionToken))
        {
            return false;
        }

        return await _repository.RevokeSessionAsync(
            userId,
            HashToken(sessionToken),
            _timeProvider.GetUtcNow().UtcDateTime,
            cancellationToken);
    }

    public async Task<List<AuthSessionSummary>> GetActiveSessionsAsync(
        string userId,
        string currentSessionToken,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(userId) || !IsValidSessionToken(currentSessionToken))
        {
            return [];
        }

        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var currentHash = HashToken(currentSessionToken);
        var sessions = await _repository.GetActiveSessionsAsync(userId, now, cancellationToken);
        return sessions.Select(session => new AuthSessionSummary(
                session.Id,
                session.CreatedAtUtc,
                session.LastActivityAtUtc,
                session.ExpiresAtUtc,
                string.Equals(session.SessionIdHash, currentHash, StringComparison.Ordinal)))
            .ToList();
    }

    public Task<bool> RevokeSessionByIdAsync(
        string userId,
        string sessionId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(userId) || !Guid.TryParseExact(sessionId, "N", out _))
        {
            return Task.FromResult(false);
        }

        return _repository.RevokeSessionByIdAsync(
            userId,
            sessionId,
            _timeProvider.GetUtcNow().UtcDateTime,
            cancellationToken);
    }

    public Task RevokeAllSessionsAsync(string userId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            throw new ArgumentException("A user identifier is required.", nameof(userId));
        }

        return _repository.RevokeAllSessionsAsync(
            userId,
            _timeProvider.GetUtcNow().UtcDateTime,
            cancellationToken);
    }

    public async Task<AuthResult<AuthUser>> UpdateProfileAsync(
        string userId,
        ProfileUpdate profile,
        CancellationToken cancellationToken = default)
    {
        if (!IsValidName(profile.FirstName) || !IsValidName(profile.LastName) ||
            !HasMaximumLength(profile.Affiliation, 160) ||
            !HasMaximumLength(profile.Designation, 120) ||
            !HasMaximumLength(profile.Country, 100) ||
            !HasMaximumLength(profile.ResearchInterests, 300))
        {
            return new(AuthResultCode.InvalidInput);
        }

        var user = await _repository.UpdateProfileAsync(
            userId,
            profile.FirstName.Trim(),
            profile.LastName.Trim(),
            TrimToNull(profile.Affiliation),
            TrimToNull(profile.Designation),
            TrimToNull(profile.Country),
            TrimToNull(profile.ResearchInterests),
            cancellationToken);
        return user is null
            ? new(AuthResultCode.AccountUnavailable)
            : new(AuthResultCode.Success, user);
    }

    public async Task<AuthResult<AuthUser>> UpdateWorkspaceProfileAsync(
        string userId,
        ProfileUpdate profile,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(userId) ||
            !IsValidName(profile.FirstName) ||
            !IsValidName(profile.LastName) ||
            !HasMaximumLength(profile.Affiliation, 160) ||
            !HasMaximumLength(profile.Designation, 120) ||
            !HasMaximumLength(profile.Country, 100) ||
            !HasMaximumLength(profile.ResearchInterests, 300) ||
            !HasMaximumLength(profile.ProfileImageUrl, 500) ||
            !HasMaximumLength(profile.PhoneNumber, 40) ||
            !HasMaximumLength(profile.WebsiteUrl, 300) ||
            !HasMaximumLength(profile.LinkedInUrl, 300) ||
            !HasMaximumLength(profile.Biography, 1500) ||
            !HasMaximumLength(profile.OrcidId, 64) ||
            !HasMaximumLength(profile.PreferredLanguage, 32) ||
            !HasMaximumLength(profile.TimeZone, 100) ||
            !IsOptionalWebUrl(profile.WebsiteUrl) ||
            !IsOptionalWebUrl(profile.LinkedInUrl) ||
            !IsOptionalImageReference(profile.ProfileImageUrl) ||
            profile.UpdateProfileImage &&
            (profile.ProfileImage is null
                ? !string.IsNullOrWhiteSpace(profile.ProfileImageUrl)
                : !IsValidImageAsset(profile.ProfileImage) ||
                  !string.Equals(
                      profile.ProfileImageUrl,
                      profile.ProfileImage.SecureUrl,
                      StringComparison.Ordinal)) ||
            !profile.UpdateProfileImage && profile.ProfileImage is not null)
        {
            return new(AuthResultCode.InvalidInput);
        }

        var user = await _repository.UpdateWorkspaceProfileAsync(
            userId,
            new AuthProfileUpdate
            {
                FirstName = profile.FirstName.Trim(),
                LastName = profile.LastName.Trim(),
                Affiliation = TrimToNull(profile.Affiliation),
                Designation = TrimToNull(profile.Designation),
                Country = TrimToNull(profile.Country),
                ResearchInterests = TrimToNull(profile.ResearchInterests),
                ProfileImageUrl = TrimToNull(profile.ProfileImageUrl),
                ProfileImage = profile.ProfileImage,
                UpdateProfileImage = profile.UpdateProfileImage,
                PhoneNumber = TrimToNull(profile.PhoneNumber),
                WebsiteUrl = TrimToNull(profile.WebsiteUrl),
                LinkedInUrl = TrimToNull(profile.LinkedInUrl),
                Biography = TrimToNull(profile.Biography),
                OrcidId = TrimToNull(profile.OrcidId),
                PreferredLanguage = TrimToNull(profile.PreferredLanguage),
                TimeZone = TrimToNull(profile.TimeZone)
            },
            cancellationToken);
        return user is null
            ? new(AuthResultCode.AccountUnavailable)
            : new(AuthResultCode.Success, user);
    }

    public async Task<AuthResult<AuthUser>> UpdatePreferencesAsync(
        string userId,
        AccountPreferences preferences,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        if (string.IsNullOrWhiteSpace(userId))
        {
            return new(AuthResultCode.InvalidInput);
        }

        var user = await _repository.UpdatePreferencesAsync(userId, preferences, cancellationToken);
        return user is null
            ? new(AuthResultCode.AccountUnavailable)
            : new(AuthResultCode.Success, user);
    }

    public async Task<AuthResult> ChangePasswordAsync(
        string userId,
        PasswordChange change,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(userId) ||
            string.IsNullOrEmpty(change.CurrentPassword) ||
            !IsValidPassword(change.NewPassword) ||
            !string.Equals(change.NewPassword, change.ConfirmPassword, StringComparison.Ordinal))
        {
            return new(AuthResultCode.InvalidInput);
        }

        var user = await _repository.FindUserByIdAsync(userId, cancellationToken);
        if (user is null || !string.Equals(user.Status, AccountStatuses.Active, StringComparison.Ordinal))
        {
            return new(AuthResultCode.AccountUnavailable);
        }
        if (string.IsNullOrEmpty(user.PasswordHash))
        {
            return new(AuthResultCode.GoogleOnlyAccount);
        }
        if (_passwordHasher.VerifyHashedPassword(user, user.PasswordHash, change.CurrentPassword) ==
            PasswordVerificationResult.Failed)
        {
            return new(AuthResultCode.InvalidCredentials);
        }

        if (string.Equals(change.CurrentPassword, change.NewPassword, StringComparison.Ordinal))
        {
            return new(AuthResultCode.InvalidInput);
        }

        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var changed = await _repository.ChangePasswordAsync(
            user.Id,
            _passwordHasher.HashPassword(user, change.NewPassword),
            now,
            cancellationToken);
        return new(changed ? AuthResultCode.PasswordChanged : AuthResultCode.AccountUnavailable);
    }

    private async Task<AuthenticatedSession> CreateSessionAsync(
        AuthUser user,
        DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        var sessionToken = GenerateSessionToken();
        var expiresAt = nowUtc.AddDays(_options.SessionDays);
        await _repository.CreateSessionAsync(new AuthSession
        {
            UserId = user.Id,
            SessionIdHash = HashToken(sessionToken),
            SecurityVersion = user.SecurityVersion,
            ExpiresAtUtc = expiresAt,
            LastActivityAtUtc = nowUtc
        }, cancellationToken);
        return new(user, sessionToken, expiresAt);
    }

    private bool IsValidRegistration(RegistrationInput input)
    {
        return IsValidName(input.FirstName) &&
               IsValidName(input.LastName) &&
               IsValidEmail(input.Email) &&
               IsValidPassword(input.Password) &&
               string.Equals(input.Password, input.ConfirmPassword, StringComparison.Ordinal) &&
               HasMaximumLength(input.Affiliation, 160) &&
               HasMaximumLength(input.Designation, 120) &&
               HasMaximumLength(input.Country, 100) &&
               HasMaximumLength(input.ResearchInterests, 300);
    }

    private bool IsValidPassword(string? password)
    {
        return !string.IsNullOrEmpty(password) &&
               password.Length >= _options.MinimumPasswordLength &&
               password.Length <= _options.MaximumPasswordLength &&
               password.Any(char.IsLower) &&
               password.Any(char.IsUpper) &&
               password.Any(char.IsDigit) &&
               password.Any(c => !char.IsLetterOrDigit(c));
    }

    private static bool IsValidName(string? value) =>
        !string.IsNullOrWhiteSpace(value) &&
        value.Trim().Length <= 80 &&
        !value.Any(char.IsControl);

    private static bool IsValidEmail(string? value) =>
        !string.IsNullOrWhiteSpace(value) &&
        value.Length <= 254 &&
        new EmailAddressAttribute().IsValid(value.Trim());

    private static bool HasMaximumLength(string? value, int maximumLength) =>
        value is null || value.Trim().Length <= maximumLength;

    private static bool IsOptionalWebUrl(string? value) =>
        string.IsNullOrWhiteSpace(value) ||
        Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri) &&
        (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);

    private static bool IsOptionalImageReference(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        if (value.StartsWith("/", StringComparison.Ordinal))
        {
            return !value.StartsWith("//", StringComparison.Ordinal) &&
                !value.Contains("..", StringComparison.Ordinal);
        }

        return IsOptionalWebUrl(value);
    }

    private static bool IsValidImageAsset(ImageAsset image) =>
        !string.IsNullOrWhiteSpace(image.PublicId) &&
        !string.IsNullOrWhiteSpace(image.SecureUrl) &&
        Uri.TryCreate(image.SecureUrl, UriKind.Absolute, out var uri) &&
        uri.Scheme == Uri.UriSchemeHttps &&
        string.Equals(uri.Host, "res.cloudinary.com", StringComparison.OrdinalIgnoreCase) &&
        image.ResourceType == "image" &&
        !string.IsNullOrWhiteSpace(image.Format) &&
        image.Width > 0 &&
        image.Height > 0 &&
        image.FileSize > 0 &&
        !string.IsNullOrWhiteSpace(image.Folder);

    private static string NormalizeEmail(string email) => email.Trim().ToUpperInvariant();

    private static string? TrimToNull(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string? Limit(string? value, int maximumLength)
    {
        var trimmed = TrimToNull(value);
        if (trimmed is null)
        {
            return null;
        }

        var safe = new string(trimmed.Where(character => !char.IsControl(character))
            .Take(maximumLength)
            .ToArray()).Trim();
        return string.IsNullOrWhiteSpace(safe) ? null : safe;
    }

    private static string? SanitizeGoogleProfileImage(string? value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var imageUri) ||
            !string.Equals(imageUri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) ||
            !(string.Equals(imageUri.Host, "googleusercontent.com", StringComparison.OrdinalIgnoreCase) ||
              imageUri.Host.EndsWith(".googleusercontent.com", StringComparison.OrdinalIgnoreCase)))
        {
            return null;
        }

        return imageUri.AbsoluteUri;
    }

    private static string GenerateVerificationCode()
    {
        Span<char> code = stackalloc char[8];
        for (var index = 0; index < code.Length; index++)
        {
            code[index] = VerificationAlphabet[RandomNumberGenerator.GetInt32(VerificationAlphabet.Length)];
        }

        return new string(code);
    }

    private static bool IsValidVerificationCode(string? code) =>
        code is not null &&
        code.Length == 8 &&
        code.All(c => VerificationAlphabet.Contains(char.ToUpperInvariant(c)));

    private static string GeneratePasswordResetToken() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(30))
            .Replace('+', '-')
            .Replace('/', '_');

    private static bool IsValidResetToken(string? token) =>
        token is not null &&
        token.Length == 40 && token.All(c =>
            char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    private static string GenerateSessionToken() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');

    private static bool IsValidSessionToken(string? token) =>
        token is not null &&
        token.Length == 43 && token.All(c =>
            char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    private static string HashToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
