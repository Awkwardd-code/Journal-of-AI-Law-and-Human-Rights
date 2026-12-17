namespace Journal.Core.Authentication;

public interface IAuthenticationRepository
{
    Task<AuthUser?> FindUserByEmailAsync(string normalizedEmail, CancellationToken cancellationToken = default);
    Task<AuthUser?> FindUserByIdAsync(string userId, CancellationToken cancellationToken = default);
    Task<AuthUser?> FindUserByProviderAsync(string provider, string subject, CancellationToken cancellationToken = default);

    Task<bool> TryCreatePendingRegistrationAsync(PendingRegistration registration, CancellationToken cancellationToken = default);
    Task<PendingRegistration?> FindPendingRegistrationAsync(string normalizedEmail, CancellationToken cancellationToken = default);
    Task<bool> TryReplaceVerificationCodeAsync(
        string pendingRegistrationId,
        string verificationCodeHash,
        DateTime sentAtUtc,
        DateTime expiresAtUtc,
        DateTime resendCutoffUtc,
        CancellationToken cancellationToken = default);
    Task<bool> TryIncrementVerificationAttemptsAsync(
        string pendingRegistrationId,
        int maximumAttempts,
        CancellationToken cancellationToken = default);
    Task<RegistrationCompletionStatus> CompletePendingRegistrationAsync(
        string pendingRegistrationId,
        string expectedVerificationCodeHash,
        AuthUser user,
        DateTime nowUtc,
        CancellationToken cancellationToken = default);
    Task DeletePendingRegistrationAsync(string pendingRegistrationId, CancellationToken cancellationToken = default);

    Task<bool> TryCreateUserAsync(AuthUser user, CancellationToken cancellationToken = default);
    Task<bool> TryLinkProviderAsync(
        string userId,
        AuthProviderIdentity provider,
        CancellationToken cancellationToken = default);
    Task<bool> UpdateProviderLastUsedAsync(
        string userId,
        string provider,
        string subject,
        DateTime lastUsedAtUtc,
        CancellationToken cancellationToken = default);
    Task<AuthUser?> SynchronizeMissingGoogleProfileAsync(
        string userId,
        string firstName,
        string lastName,
        string? profileImageUrl,
        CancellationToken cancellationToken = default);
    Task<int> RecordLoginFailureAsync(
        string userId,
        int maximumFailures,
        DateTime nowUtc,
        DateTime lockoutUntilUtc,
        CancellationToken cancellationToken = default);
    Task ClearLoginFailuresAsync(string userId, CancellationToken cancellationToken = default);
    Task UpdatePasswordHashAsync(
        string userId,
        string passwordHash,
        CancellationToken cancellationToken = default);
    Task<bool> ChangePasswordAsync(
        string userId,
        string passwordHash,
        DateTime nowUtc,
        CancellationToken cancellationToken = default);

    Task<bool> TryClaimPasswordResetRequestAsync(
        string userId,
        DateTime requestedAtUtc,
        DateTime resendCutoffUtc,
        CancellationToken cancellationToken = default);
    Task ReplacePasswordResetTokenAsync(PasswordResetToken token, CancellationToken cancellationToken = default);
    Task<PasswordResetToken?> FindPasswordResetTokenAsync(string tokenHash, CancellationToken cancellationToken = default);
    Task<bool> ConsumePasswordResetTokenAsync(
        string tokenId,
        string tokenHash,
        string newPasswordHash,
        DateTime nowUtc,
        CancellationToken cancellationToken = default);
    Task RevokePasswordResetTokenAsync(string tokenId, DateTime nowUtc, CancellationToken cancellationToken = default);

    Task CreateSessionAsync(AuthSession session, CancellationToken cancellationToken = default);
    Task<AuthSession?> FindSessionAsync(string sessionIdHash, CancellationToken cancellationToken = default);
    Task TouchSessionAsync(
        string sessionIdHash,
        DateTime nowUtc,
        DateTime activityCutoffUtc,
        CancellationToken cancellationToken = default);
    Task<List<AuthSession>> GetActiveSessionsAsync(
        string userId,
        DateTime nowUtc,
        CancellationToken cancellationToken = default);
    Task<bool> RevokeSessionAsync(
        string userId,
        string sessionIdHash,
        DateTime nowUtc,
        CancellationToken cancellationToken = default);
    Task<bool> RevokeSessionByIdAsync(
        string userId,
        string sessionId,
        DateTime nowUtc,
        CancellationToken cancellationToken = default);
    Task RevokeAllSessionsAsync(string userId, DateTime nowUtc, CancellationToken cancellationToken = default);
    Task<AuthUser?> UpdateProfileAsync(
        string userId,
        string firstName,
        string lastName,
        string? affiliation,
        string? designation,
        string? country,
        string? researchInterests,
        CancellationToken cancellationToken = default);
    Task<AuthUser?> UpdateWorkspaceProfileAsync(
        string userId,
        AuthProfileUpdate profile,
        CancellationToken cancellationToken = default);
    Task<bool> IsProfileImageReferencedAsync(
        string publicId,
        CancellationToken cancellationToken = default);
    Task<AuthUser?> UpdatePreferencesAsync(
        string userId,
        AccountPreferences preferences,
        CancellationToken cancellationToken = default);
}
