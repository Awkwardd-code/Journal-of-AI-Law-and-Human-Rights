using Journal.Application.Authentication;
using Journal.Core.Authentication;
using MongoDB.Bson;
using MongoDB.Driver;
using Microsoft.Extensions.Options;

namespace Journal.Infrastructure.MongoDB;

public sealed class MongoAuthenticationRepository : IAuthenticationRepository
{
    private readonly MongoDbContext _context;
    private readonly MongoIndexConfiguration _indexConfiguration;
    private readonly MongoDbSettings _settings;
    private readonly IMongoCollection<AuthUser> _users;
    private readonly IMongoCollection<PendingRegistration> _pending;
    private readonly IMongoCollection<PasswordResetToken> _resetTokens;
    private readonly IMongoCollection<AuthSession> _sessions;
    private readonly SemaphoreSlim _indexLock = new(1, 1);
    private bool _indexesReady;

    public MongoAuthenticationRepository(
        MongoDbContext context,
        MongoIndexConfiguration indexConfiguration,
        IOptions<MongoDbSettings> settings)
    {
        _context = context;
        _indexConfiguration = indexConfiguration;
        _settings = settings.Value;
        _users = context.GetCollection<AuthUser>(Collection("Users", "users"));
        _pending = context.GetCollection<PendingRegistration>(
            Collection("PendingRegistrations", "pending_registrations"));
        _resetTokens = context.GetCollection<PasswordResetToken>(
            Collection("PasswordResetTokens", "password_reset_tokens"));
        _sessions = context.GetCollection<AuthSession>(Collection("AuthSessions", "auth_sessions"));
    }

    public async Task<AuthUser?> FindUserByEmailAsync(
        string normalizedEmail,
        CancellationToken cancellationToken = default) =>
        await ExecuteAsync(() => _users.Find(x => x.NormalizedEmail == normalizedEmail)
            .FirstOrDefaultAsync(cancellationToken), cancellationToken);

    public async Task<AuthUser?> FindUserByIdAsync(
        string userId,
        CancellationToken cancellationToken = default) =>
        await ExecuteAsync(() => _users.Find(x => x.Id == userId).FirstOrDefaultAsync(cancellationToken), cancellationToken);

    public async Task<AuthUser?> FindUserByProviderAsync(
        string provider,
        string subject,
        CancellationToken cancellationToken = default) =>
        await ExecuteAsync(() => _users.Find(Builders<AuthUser>.Filter.ElemMatch(
                x => x.Providers,
                identity => identity.Provider == provider && identity.Subject == subject))
            .FirstOrDefaultAsync(cancellationToken), cancellationToken);

    public Task<bool> TryCreatePendingRegistrationAsync(
        PendingRegistration registration,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(async () =>
        {
            try
            {
                await _pending.InsertOneAsync(registration, cancellationToken: cancellationToken);
                return true;
            }
            catch (MongoWriteException exception) when (IsDuplicateKey(exception))
            {
                return false;
            }
        }, cancellationToken);

    public async Task<PendingRegistration?> FindPendingRegistrationAsync(
        string normalizedEmail,
        CancellationToken cancellationToken = default) =>
        await ExecuteAsync(() => _pending.Find(x => x.NormalizedEmail == normalizedEmail)
            .FirstOrDefaultAsync(cancellationToken), cancellationToken);

    public Task<bool> TryReplaceVerificationCodeAsync(
        string pendingRegistrationId,
        string verificationCodeHash,
        DateTime sentAtUtc,
        DateTime expiresAtUtc,
        DateTime resendCutoffUtc,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(async () =>
        {
            var filter = Builders<PendingRegistration>.Filter.And(
                Builders<PendingRegistration>.Filter.Eq(x => x.Id, pendingRegistrationId),
                Builders<PendingRegistration>.Filter.In(x => x.Status, ["Pending", "Locked"]),
                Builders<PendingRegistration>.Filter.Lte(x => x.LastVerificationSentAtUtc, resendCutoffUtc));
            var update = Builders<PendingRegistration>.Update
                .Set(x => x.VerificationCodeHash, verificationCodeHash)
                .Set(x => x.VerificationExpiresAtUtc, expiresAtUtc)
                .Set(x => x.LastVerificationSentAtUtc, sentAtUtc)
                .Set(x => x.Status, "Pending")
                .Set(x => x.VerificationAttempts, 0);
            var result = await _pending.UpdateOneAsync(filter, update, cancellationToken: cancellationToken);
            return result.ModifiedCount == 1;
        }, cancellationToken);

    public Task<bool> TryIncrementVerificationAttemptsAsync(
        string pendingRegistrationId,
        int maximumAttempts,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(async () =>
        {
            var filter = Builders<PendingRegistration>.Filter.And(
                Builders<PendingRegistration>.Filter.Eq(x => x.Id, pendingRegistrationId),
                Builders<PendingRegistration>.Filter.Eq(x => x.Status, "Pending"),
                Builders<PendingRegistration>.Filter.Lt(x => x.VerificationAttempts, maximumAttempts));
            var updated = await _pending.FindOneAndUpdateAsync(
                filter,
                Builders<PendingRegistration>.Update.Inc(x => x.VerificationAttempts, 1),
                new FindOneAndUpdateOptions<PendingRegistration>
                {
                    ReturnDocument = ReturnDocument.After
                },
                cancellationToken);
            if (updated is null)
            {
                return false;
            }

            if (updated.VerificationAttempts >= maximumAttempts)
            {
                await _pending.UpdateOneAsync(
                    Builders<PendingRegistration>.Filter.Eq(x => x.Id, pendingRegistrationId),
                    Builders<PendingRegistration>.Update.Set(x => x.Status, "Locked"),
                    cancellationToken: cancellationToken);
                return false;
            }

            return true;
        }, cancellationToken);

    public Task<RegistrationCompletionStatus> CompletePendingRegistrationAsync(
        string pendingRegistrationId,
        string expectedVerificationCodeHash,
        AuthUser user,
        DateTime nowUtc,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(async () =>
        {
            var filter = Builders<PendingRegistration>.Filter.And(
                Builders<PendingRegistration>.Filter.Eq(x => x.Id, pendingRegistrationId),
                Builders<PendingRegistration>.Filter.Eq(x => x.Status, "Pending"),
                Builders<PendingRegistration>.Filter.Eq(x => x.VerificationCodeHash, expectedVerificationCodeHash),
                Builders<PendingRegistration>.Filter.Gt(x => x.VerificationExpiresAtUtc, nowUtc));
            var claimed = await _pending.FindOneAndUpdateAsync(
                filter,
                Builders<PendingRegistration>.Update.Set(x => x.Status, "Processing"),
                new FindOneAndUpdateOptions<PendingRegistration>
                {
                    ReturnDocument = ReturnDocument.After
                },
                cancellationToken);
            if (claimed is null)
            {
                return RegistrationCompletionStatus.AlreadyCompleted;
            }

            try
            {
                await _users.InsertOneAsync(user, cancellationToken: cancellationToken);
            }
            catch (MongoWriteException exception) when (IsDuplicateKey(exception))
            {
                await _pending.UpdateOneAsync(
                    Builders<PendingRegistration>.Filter.Eq(x => x.Id, pendingRegistrationId),
                    Builders<PendingRegistration>.Update.Set(x => x.Status, "Completed"),
                    cancellationToken: cancellationToken);
                return RegistrationCompletionStatus.EmailAlreadyRegistered;
            }
            catch (MongoException)
            {
                await RestorePendingRegistrationAsync(pendingRegistrationId, cancellationToken);
                throw;
            }
            catch (TimeoutException)
            {
                await RestorePendingRegistrationAsync(pendingRegistrationId, cancellationToken);
                throw;
            }

            await _pending.UpdateOneAsync(
                Builders<PendingRegistration>.Filter.Eq(x => x.Id, pendingRegistrationId),
                Builders<PendingRegistration>.Update.Set(x => x.Status, "Completed"),
                cancellationToken: cancellationToken);
            return RegistrationCompletionStatus.Completed;
        }, cancellationToken);

    public Task DeletePendingRegistrationAsync(
        string pendingRegistrationId,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(async () =>
        {
            await _pending.DeleteOneAsync(x => x.Id == pendingRegistrationId, cancellationToken);
        }, cancellationToken);

    public Task<bool> TryCreateUserAsync(AuthUser user, CancellationToken cancellationToken = default) =>
        ExecuteAsync(async () =>
        {
            try
            {
                await _users.InsertOneAsync(user, cancellationToken: cancellationToken);
                return true;
            }
            catch (MongoWriteException exception) when (IsDuplicateKey(exception))
            {
                return false;
            }
        }, cancellationToken);

    public Task<bool> TryLinkProviderAsync(
        string userId,
        AuthProviderIdentity provider,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(async () =>
        {
            var filter = Builders<AuthUser>.Filter.And(
                Builders<AuthUser>.Filter.Eq(x => x.Id, userId),
                Builders<AuthUser>.Filter.Eq(x => x.EmailVerified, true),
                Builders<AuthUser>.Filter.Eq(x => x.Status, AccountStatuses.Active));
            try
            {
                var result = await _users.UpdateOneAsync(
                    filter,
                    Builders<AuthUser>.Update.AddToSet(x => x.Providers, provider),
                    cancellationToken: cancellationToken);
                if (result.ModifiedCount == 1)
                {
                    return true;
                }

                var current = await _users.Find(x => x.Id == userId).FirstOrDefaultAsync(cancellationToken);
                return current is not null && current.Providers.Any(x =>
                    x.Provider == provider.Provider && x.Subject == provider.Subject);
            }
            catch (MongoWriteException exception) when (IsDuplicateKey(exception))
            {
                return false;
            }
        }, cancellationToken);

    public Task<bool> UpdateProviderLastUsedAsync(
        string userId,
        string provider,
        string subject,
        DateTime lastUsedAtUtc,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(async () =>
        {
            var filter = Builders<AuthUser>.Filter.And(
                Builders<AuthUser>.Filter.Eq(x => x.Id, userId),
                Builders<AuthUser>.Filter.Eq(x => x.EmailVerified, true),
                Builders<AuthUser>.Filter.Eq(x => x.Status, AccountStatuses.Active),
                Builders<AuthUser>.Filter.ElemMatch(
                    x => x.Providers,
                    identity => identity.Provider == provider && identity.Subject == subject));
            var update = Builders<AuthUser>.Update.Set("Providers.$.LastUsedAtUtc", lastUsedAtUtc);
            var result = await _users.UpdateOneAsync(filter, update, cancellationToken: cancellationToken);
            return result.MatchedCount == 1;
        }, cancellationToken);

    public async Task<AuthUser?> SynchronizeMissingGoogleProfileAsync(
        string userId,
        string firstName,
        string lastName,
        string? profileImageUrl,
        CancellationToken cancellationToken = default) =>
        await ExecuteAsync(async () =>
        {
            var emptyFirstName = Builders<AuthUser>.Filter.Or(
                Builders<AuthUser>.Filter.Eq(x => x.FirstName, ""),
                Builders<AuthUser>.Filter.Eq(x => x.FirstName, null));
            var emptyLastName = Builders<AuthUser>.Filter.Or(
                Builders<AuthUser>.Filter.Eq(x => x.LastName, ""),
                Builders<AuthUser>.Filter.Eq(x => x.LastName, null));
            if (!string.IsNullOrWhiteSpace(firstName))
            {
                await _users.UpdateOneAsync(
                    Builders<AuthUser>.Filter.And(
                        Builders<AuthUser>.Filter.Eq(x => x.Id, userId),
                        emptyFirstName),
                    Builders<AuthUser>.Update.Set(x => x.FirstName, firstName),
                    cancellationToken: cancellationToken);
            }
            if (!string.IsNullOrWhiteSpace(lastName))
            {
                await _users.UpdateOneAsync(
                    Builders<AuthUser>.Filter.And(
                        Builders<AuthUser>.Filter.Eq(x => x.Id, userId),
                        emptyLastName),
                    Builders<AuthUser>.Update.Set(x => x.LastName, lastName),
                    cancellationToken: cancellationToken);
            }
            if (!string.IsNullOrWhiteSpace(profileImageUrl))
            {
                var emptyProfileImage = Builders<AuthUser>.Filter.Or(
                    Builders<AuthUser>.Filter.Eq(x => x.ProfileImageUrl, ""),
                    Builders<AuthUser>.Filter.Eq(x => x.ProfileImageUrl, null));
                await _users.UpdateOneAsync(
                    Builders<AuthUser>.Filter.And(
                        Builders<AuthUser>.Filter.Eq(x => x.Id, userId),
                        emptyProfileImage,
                        Builders<AuthUser>.Filter.Eq(x => x.ProfileImage, null)),
                    Builders<AuthUser>.Update.Set(x => x.ProfileImageUrl, profileImageUrl),
                    cancellationToken: cancellationToken);
            }
            return await _users.Find(x => x.Id == userId).FirstOrDefaultAsync(cancellationToken);
        }, cancellationToken);

    public Task<int> RecordLoginFailureAsync(
        string userId,
        int maximumFailures,
        DateTime nowUtc,
        DateTime lockoutUntilUtc,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(async () =>
        {
            var expiredLockout = Builders<AuthUser>.Filter.And(
                Builders<AuthUser>.Filter.Eq(x => x.Id, userId),
                Builders<AuthUser>.Filter.Ne(x => x.LockoutUntilUtc, null),
                Builders<AuthUser>.Filter.Lte(x => x.LockoutUntilUtc, nowUtc));
            await _users.UpdateOneAsync(
                expiredLockout,
                Builders<AuthUser>.Update
                    .Set(x => x.FailedLoginCount, 0)
                    .Set(x => x.LockoutUntilUtc, null),
                cancellationToken: cancellationToken);

            var filter = Builders<AuthUser>.Filter.And(
                Builders<AuthUser>.Filter.Eq(x => x.Id, userId),
                Builders<AuthUser>.Filter.Lt(x => x.FailedLoginCount, maximumFailures),
                Builders<AuthUser>.Filter.Or(
                    Builders<AuthUser>.Filter.Eq(x => x.LockoutUntilUtc, null),
                    Builders<AuthUser>.Filter.Lte(x => x.LockoutUntilUtc, nowUtc)));
            var updated = await _users.FindOneAndUpdateAsync(
                filter,
                Builders<AuthUser>.Update.Inc(x => x.FailedLoginCount, 1),
                new FindOneAndUpdateOptions<AuthUser> { ReturnDocument = ReturnDocument.After },
                cancellationToken);
            if (updated is null)
            {
                return (await _users.Find(x => x.Id == userId).FirstOrDefaultAsync(cancellationToken))
                    ?.FailedLoginCount ?? maximumFailures;
            }

            if (updated.FailedLoginCount >= maximumFailures)
            {
                await _users.UpdateOneAsync(
                    Builders<AuthUser>.Filter.And(
                        Builders<AuthUser>.Filter.Eq(x => x.Id, userId),
                        Builders<AuthUser>.Filter.Eq(x => x.FailedLoginCount, updated.FailedLoginCount)),
                    Builders<AuthUser>.Update.Set(x => x.LockoutUntilUtc, lockoutUntilUtc),
                    cancellationToken: cancellationToken);
            }

            return updated.FailedLoginCount;
        }, cancellationToken);

    public Task ClearLoginFailuresAsync(string userId, CancellationToken cancellationToken = default) =>
        ExecuteAsync(async () =>
        {
            await _users.UpdateOneAsync(
                x => x.Id == userId,
                Builders<AuthUser>.Update
                    .Set(x => x.FailedLoginCount, 0)
                    .Set(x => x.LockoutUntilUtc, null),
                cancellationToken: cancellationToken);
        }, cancellationToken);

    public Task UpdatePasswordHashAsync(
        string userId,
        string passwordHash,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(async () =>
        {
            await _users.UpdateOneAsync(
                x => x.Id == userId,
                Builders<AuthUser>.Update.Set(x => x.PasswordHash, passwordHash),
                cancellationToken: cancellationToken);
        }, cancellationToken);

    public Task<bool> ChangePasswordAsync(
        string userId,
        string passwordHash,
        DateTime nowUtc,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(async () =>
        {
            var userUpdate = await _users.UpdateOneAsync(
                Builders<AuthUser>.Filter.And(
                    Builders<AuthUser>.Filter.Eq(x => x.Id, userId),
                    Builders<AuthUser>.Filter.Eq(x => x.Status, AccountStatuses.Active)),
                Builders<AuthUser>.Update
                    .Set(x => x.PasswordHash, passwordHash)
                    .Set(x => x.FailedLoginCount, 0)
                    .Set(x => x.LockoutUntilUtc, null)
                    .Inc(x => x.SecurityVersion, 1),
                cancellationToken: cancellationToken);
            if (userUpdate.ModifiedCount != 1)
            {
                return false;
            }

            await _sessions.UpdateManyAsync(
                Builders<AuthSession>.Filter.And(
                    Builders<AuthSession>.Filter.Eq(x => x.UserId, userId),
                    Builders<AuthSession>.Filter.Eq(x => x.RevokedAtUtc, null)),
                Builders<AuthSession>.Update.Set(x => x.RevokedAtUtc, nowUtc),
                cancellationToken: cancellationToken);
            return true;
        }, cancellationToken);

    public Task<bool> TryClaimPasswordResetRequestAsync(
        string userId,
        DateTime requestedAtUtc,
        DateTime resendCutoffUtc,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(async () =>
        {
            var filter = Builders<AuthUser>.Filter.And(
                Builders<AuthUser>.Filter.Eq(x => x.Id, userId),
                Builders<AuthUser>.Filter.Or(
                    Builders<AuthUser>.Filter.Eq(x => x.LastPasswordResetRequestedAtUtc, null),
                    Builders<AuthUser>.Filter.Lte(x => x.LastPasswordResetRequestedAtUtc, resendCutoffUtc)));
            var result = await _users.UpdateOneAsync(
                filter,
                Builders<AuthUser>.Update.Set(x => x.LastPasswordResetRequestedAtUtc, requestedAtUtc),
                cancellationToken: cancellationToken);
            return result.ModifiedCount == 1;
        }, cancellationToken);

    public Task ReplacePasswordResetTokenAsync(
        PasswordResetToken token,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(async () =>
        {
            await _resetTokens.UpdateManyAsync(
                Builders<PasswordResetToken>.Filter.And(
                    Builders<PasswordResetToken>.Filter.Eq(x => x.UserId, token.UserId),
                    Builders<PasswordResetToken>.Filter.Eq(x => x.ConsumedAtUtc, null)),
                Builders<PasswordResetToken>.Update.Set(x => x.ConsumedAtUtc, token.CreatedAtUtc),
                cancellationToken: cancellationToken);
            await _resetTokens.InsertOneAsync(token, cancellationToken: cancellationToken);
        }, cancellationToken);

    public async Task<PasswordResetToken?> FindPasswordResetTokenAsync(
        string tokenHash,
        CancellationToken cancellationToken = default) =>
        await ExecuteAsync(() => _resetTokens.Find(x => x.TokenHash == tokenHash)
            .FirstOrDefaultAsync(cancellationToken), cancellationToken);

    public Task<bool> ConsumePasswordResetTokenAsync(
        string tokenId,
        string tokenHash,
        string newPasswordHash,
        DateTime nowUtc,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(async () =>
        {
            var tokenFilter = Builders<PasswordResetToken>.Filter.And(
                Builders<PasswordResetToken>.Filter.Eq(x => x.Id, tokenId),
                Builders<PasswordResetToken>.Filter.Eq(x => x.TokenHash, tokenHash),
                Builders<PasswordResetToken>.Filter.Eq(x => x.ConsumedAtUtc, null),
                Builders<PasswordResetToken>.Filter.Gt(x => x.ExpiresAtUtc, nowUtc));
            var consumed = await _resetTokens.UpdateOneAsync(
                tokenFilter,
                Builders<PasswordResetToken>.Update.Set(x => x.ConsumedAtUtc, nowUtc),
                cancellationToken: cancellationToken);
            if (consumed.ModifiedCount != 1)
            {
                return false;
            }

            var reset = await _resetTokens.Find(x => x.Id == tokenId).FirstOrDefaultAsync(cancellationToken);
            if (reset is null)
            {
                return false;
            }

            var userUpdate = await _users.UpdateOneAsync(
                x => x.Id == reset.UserId,
                Builders<AuthUser>.Update
                    .Set(x => x.PasswordHash, newPasswordHash)
                    .Set(x => x.FailedLoginCount, 0)
                    .Set(x => x.LockoutUntilUtc, null)
                    .Inc(x => x.SecurityVersion, 1),
                cancellationToken: cancellationToken);
            if (userUpdate.ModifiedCount != 1)
            {
                return false;
            }

            await _sessions.UpdateManyAsync(
                Builders<AuthSession>.Filter.And(
                    Builders<AuthSession>.Filter.Eq(x => x.UserId, reset.UserId),
                    Builders<AuthSession>.Filter.Eq(x => x.RevokedAtUtc, null)),
                Builders<AuthSession>.Update.Set(x => x.RevokedAtUtc, nowUtc),
                cancellationToken: cancellationToken);
            await _resetTokens.UpdateManyAsync(
                Builders<PasswordResetToken>.Filter.And(
                    Builders<PasswordResetToken>.Filter.Eq(x => x.UserId, reset.UserId),
                    Builders<PasswordResetToken>.Filter.Eq(x => x.ConsumedAtUtc, null)),
                Builders<PasswordResetToken>.Update.Set(x => x.ConsumedAtUtc, nowUtc),
                cancellationToken: cancellationToken);
            return true;
        }, cancellationToken);

    public Task RevokePasswordResetTokenAsync(
        string tokenId,
        DateTime nowUtc,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(async () =>
        {
            await _resetTokens.UpdateOneAsync(
                Builders<PasswordResetToken>.Filter.And(
                    Builders<PasswordResetToken>.Filter.Eq(x => x.Id, tokenId),
                    Builders<PasswordResetToken>.Filter.Eq(x => x.ConsumedAtUtc, null)),
                Builders<PasswordResetToken>.Update.Set(x => x.ConsumedAtUtc, nowUtc),
                cancellationToken: cancellationToken);
        }, cancellationToken);

    public Task CreateSessionAsync(AuthSession session, CancellationToken cancellationToken = default) =>
        ExecuteAsync(async () =>
        {
            await _sessions.InsertOneAsync(session, cancellationToken: cancellationToken);
        }, cancellationToken);

    public async Task<AuthSession?> FindSessionAsync(
        string sessionIdHash,
        CancellationToken cancellationToken = default) =>
        await ExecuteAsync(() => _sessions.Find(x => x.SessionIdHash == sessionIdHash)
            .FirstOrDefaultAsync(cancellationToken), cancellationToken);

    public Task TouchSessionAsync(
        string sessionIdHash,
        DateTime nowUtc,
        DateTime activityCutoffUtc,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(async () =>
        {
            await _sessions.UpdateOneAsync(
                Builders<AuthSession>.Filter.And(
                    Builders<AuthSession>.Filter.Eq(x => x.SessionIdHash, sessionIdHash),
                    Builders<AuthSession>.Filter.Eq(x => x.RevokedAtUtc, null),
                    Builders<AuthSession>.Filter.Gt(x => x.ExpiresAtUtc, nowUtc),
                    Builders<AuthSession>.Filter.Lte(x => x.LastActivityAtUtc, activityCutoffUtc)),
                Builders<AuthSession>.Update.Set(x => x.LastActivityAtUtc, nowUtc),
                cancellationToken: cancellationToken);
        }, cancellationToken);

    public Task<List<AuthSession>> GetActiveSessionsAsync(
        string userId,
        DateTime nowUtc,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(() => _sessions.Find(Builders<AuthSession>.Filter.And(
                Builders<AuthSession>.Filter.Eq(x => x.UserId, userId),
                Builders<AuthSession>.Filter.Eq(x => x.RevokedAtUtc, null),
                Builders<AuthSession>.Filter.Gt(x => x.ExpiresAtUtc, nowUtc)))
            .SortByDescending(x => x.LastActivityAtUtc)
            .ToListAsync(cancellationToken), cancellationToken);

    public Task<bool> RevokeSessionAsync(
        string userId,
        string sessionIdHash,
        DateTime nowUtc,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(async () =>
        {
            var result = await _sessions.UpdateOneAsync(
                Builders<AuthSession>.Filter.And(
                    Builders<AuthSession>.Filter.Eq(x => x.UserId, userId),
                    Builders<AuthSession>.Filter.Eq(x => x.SessionIdHash, sessionIdHash),
                    Builders<AuthSession>.Filter.Eq(x => x.RevokedAtUtc, null)),
                Builders<AuthSession>.Update.Set(x => x.RevokedAtUtc, nowUtc),
                cancellationToken: cancellationToken);
            return result.ModifiedCount == 1;
        }, cancellationToken);

    public Task<bool> RevokeSessionByIdAsync(
        string userId,
        string sessionId,
        DateTime nowUtc,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(async () =>
        {
            var result = await _sessions.UpdateOneAsync(
                Builders<AuthSession>.Filter.And(
                    Builders<AuthSession>.Filter.Eq(x => x.Id, sessionId),
                    Builders<AuthSession>.Filter.Eq(x => x.UserId, userId),
                    Builders<AuthSession>.Filter.Eq(x => x.RevokedAtUtc, null),
                    Builders<AuthSession>.Filter.Gt(x => x.ExpiresAtUtc, nowUtc)),
                Builders<AuthSession>.Update.Set(x => x.RevokedAtUtc, nowUtc),
                cancellationToken: cancellationToken);
            return result.ModifiedCount == 1;
        }, cancellationToken);

    public Task RevokeAllSessionsAsync(
        string userId,
        DateTime nowUtc,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(async () =>
        {
            await _users.UpdateOneAsync(
                x => x.Id == userId,
                Builders<AuthUser>.Update.Inc(x => x.SecurityVersion, 1),
                cancellationToken: cancellationToken);
            await _sessions.UpdateManyAsync(
                Builders<AuthSession>.Filter.And(
                    Builders<AuthSession>.Filter.Eq(x => x.UserId, userId),
                    Builders<AuthSession>.Filter.Eq(x => x.RevokedAtUtc, null)),
                Builders<AuthSession>.Update.Set(x => x.RevokedAtUtc, nowUtc),
                cancellationToken: cancellationToken);
        }, cancellationToken);

    public async Task<AuthUser?> UpdateProfileAsync(
        string userId,
        string firstName,
        string lastName,
        string? affiliation,
        string? designation,
        string? country,
        string? researchInterests,
        CancellationToken cancellationToken = default) =>
        await ExecuteAsync(() => _users.FindOneAndUpdateAsync(
            Builders<AuthUser>.Filter.And(
                Builders<AuthUser>.Filter.Eq(x => x.Id, userId),
                Builders<AuthUser>.Filter.Eq(x => x.Status, AccountStatuses.Active)),
            Builders<AuthUser>.Update
                .Set(x => x.FirstName, firstName)
                .Set(x => x.LastName, lastName)
                .Set(x => x.Affiliation, affiliation)
                .Set(x => x.Designation, designation)
                .Set(x => x.Country, country)
                .Set(x => x.ResearchInterests, researchInterests),
            new FindOneAndUpdateOptions<AuthUser> { ReturnDocument = ReturnDocument.After },
            cancellationToken), cancellationToken);

    public async Task<AuthUser?> UpdateWorkspaceProfileAsync(
        string userId,
        AuthProfileUpdate profile,
        CancellationToken cancellationToken = default)
    {
        var update = Builders<AuthUser>.Update
            .Set(x => x.FirstName, profile.FirstName)
            .Set(x => x.LastName, profile.LastName)
            .Set(x => x.Affiliation, profile.Affiliation)
            .Set(x => x.Designation, profile.Designation)
            .Set(x => x.Country, profile.Country)
            .Set(x => x.ResearchInterests, profile.ResearchInterests)
            .Set(x => x.PhoneNumber, profile.PhoneNumber)
            .Set(x => x.WebsiteUrl, profile.WebsiteUrl)
            .Set(x => x.LinkedInUrl, profile.LinkedInUrl)
            .Set(x => x.Biography, profile.Biography)
            .Set(x => x.OrcidId, profile.OrcidId)
            .Set(x => x.PreferredLanguage, profile.PreferredLanguage)
            .Set(x => x.TimeZone, profile.TimeZone);
        if (profile.UpdateProfileImage)
        {
            update = update
                .Set(x => x.ProfileImageUrl, profile.ProfileImage?.SecureUrl)
                .Set(x => x.ProfileImage, profile.ProfileImage);
        }

        return await ExecuteAsync(async () => (AuthUser?)await _users.FindOneAndUpdateAsync(
            Builders<AuthUser>.Filter.And(
                Builders<AuthUser>.Filter.Eq(x => x.Id, userId),
                Builders<AuthUser>.Filter.Eq(x => x.Status, AccountStatuses.Active)),
            update,
            new FindOneAndUpdateOptions<AuthUser> { ReturnDocument = ReturnDocument.After },
            cancellationToken), cancellationToken);
    }

    public Task<bool> IsProfileImageReferencedAsync(
        string publicId,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(
            () => _users.Find(Builders<AuthUser>.Filter.Eq(
                    user => user.ProfileImage!.PublicId,
                    publicId))
                .AnyAsync(cancellationToken),
            cancellationToken);

    public async Task<AuthUser?> UpdatePreferencesAsync(
        string userId,
        AccountPreferences preferences,
        CancellationToken cancellationToken = default) =>
        await ExecuteAsync(async () => (AuthUser?)await _users.FindOneAndUpdateAsync(
            Builders<AuthUser>.Filter.And(
                Builders<AuthUser>.Filter.Eq(x => x.Id, userId),
                Builders<AuthUser>.Filter.Eq(x => x.Status, AccountStatuses.Active)),
            Builders<AuthUser>.Update.Set(x => x.Preferences, preferences),
            new FindOneAndUpdateOptions<AuthUser> { ReturnDocument = ReturnDocument.After },
            cancellationToken), cancellationToken);

    private async Task EnsureIndexesAsync(CancellationToken cancellationToken)
    {
        if (_indexesReady)
        {
            return;
        }

        await _indexLock.WaitAsync(cancellationToken);
        try
        {
            if (!_indexesReady)
            {
                await _indexConfiguration.ConfigureAuthenticationIndexesAsync(
                    _context,
                    _settings,
                    cancellationToken);
                _indexesReady = true;
            }
        }
        finally
        {
            _indexLock.Release();
        }
    }

    private async Task<T> ExecuteAsync<T>(
        Func<Task<T>> operation,
        CancellationToken cancellationToken)
    {
        try
        {
            await EnsureIndexesAsync(cancellationToken);
            return await operation();
        }
        catch (MongoException exception)
        {
            throw new AuthenticationStoreException("The authentication data store is unavailable.", exception);
        }
        catch (TimeoutException exception)
        {
            throw new AuthenticationStoreException("The authentication data store is unavailable.", exception);
        }
    }

    private async Task ExecuteAsync(
        Func<Task> operation,
        CancellationToken cancellationToken)
    {
        try
        {
            await EnsureIndexesAsync(cancellationToken);
            await operation();
        }
        catch (MongoException exception)
        {
            throw new AuthenticationStoreException("The authentication data store is unavailable.", exception);
        }
        catch (TimeoutException exception)
        {
            throw new AuthenticationStoreException("The authentication data store is unavailable.", exception);
        }
    }

    private async Task RestorePendingRegistrationAsync(
        string pendingRegistrationId,
        CancellationToken cancellationToken)
    {
        await _pending.UpdateOneAsync(
            Builders<PendingRegistration>.Filter.And(
                Builders<PendingRegistration>.Filter.Eq(x => x.Id, pendingRegistrationId),
                Builders<PendingRegistration>.Filter.Eq(x => x.Status, "Processing")),
            Builders<PendingRegistration>.Update.Set(x => x.Status, "Pending"),
            cancellationToken: cancellationToken);
    }

    private string Collection(string key, string fallback) =>
        _settings.Collections.TryGetValue(key, out var configured) && !string.IsNullOrWhiteSpace(configured)
            ? configured
            : fallback;

    private static bool IsDuplicateKey(MongoWriteException exception) =>
        exception.WriteError?.Category == ServerErrorCategory.DuplicateKey;
}
