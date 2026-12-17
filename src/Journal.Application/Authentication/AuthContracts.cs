using Journal.Core;
using Journal.Core.Authentication;

namespace Journal.Application.Authentication;

public enum AuthResultCode
{
    Success,
    InvalidInput,
    EmailAlreadyRegistered,
    VerificationPending,
    VerificationSent,
    VerificationExpired,
    InvalidVerificationCode,
    TooManyVerificationAttempts,
    InvalidCredentials,
    AccountLocked,
    AccountUnavailable,
    EmailNotVerified,
    GoogleOnlyAccount,
    ProviderEmailUnverified,
    ProviderConflict,
    ResetRequested,
    InvalidResetToken,
    PasswordReset,
    PasswordChanged,
    SessionInvalid,
    EmailUnavailable
}

public sealed record AuthResult<T>(AuthResultCode Code, T? Value = default)
{
    public bool Succeeded => Code == AuthResultCode.Success;
}

public sealed record AuthResult(AuthResultCode Code)
{
    public bool Succeeded => Code == AuthResultCode.Success;
}

public sealed record RegistrationInput(
    string FirstName,
    string LastName,
    string Email,
    string Password,
    string ConfirmPassword,
    string? Affiliation,
    string? Designation,
    string? Country,
    string? ResearchInterests,
    bool NewsletterConsent);

public sealed record VerificationDispatch(DateTime ExpiresAtUtc, DateTime ResendAllowedAfterUtc);

public sealed record AuthenticatedSession(AuthUser User, string SessionToken, DateTime ExpiresAtUtc);

public sealed record GoogleProfile(
    string Subject,
    string Email,
    bool EmailVerified,
    string? FirstName,
    string? LastName,
    string? ProfileImageUrl);

public sealed record ProfileUpdate(
    string FirstName,
    string LastName,
    string? Affiliation,
    string? Designation,
    string? Country,
    string? ResearchInterests,
    string? ProfileImageUrl = null,
    string? PhoneNumber = null,
    string? WebsiteUrl = null,
    string? LinkedInUrl = null,
    string? Biography = null,
    string? OrcidId = null,
    string? PreferredLanguage = null,
    string? TimeZone = null,
    bool UpdateProfileImage = false,
    ImageAsset? ProfileImage = null);

public sealed record PasswordChange(string CurrentPassword, string NewPassword, string ConfirmPassword);

public sealed record SessionValidation(AuthUser User, DateTime ExpiresAtUtc);

public sealed record AuthSessionSummary(
    string SessionId,
    DateTime CreatedAtUtc,
    DateTime LastActivityAtUtc,
    DateTime ExpiresAtUtc,
    bool IsCurrent);

public sealed class AuthenticationServiceOptions
{
    public int SessionDays { get; set; } = 7;
    public int VerificationCodeMinutes { get; set; } = 5;
    public int VerificationResendSeconds { get; set; } = 60;
    public int MaximumVerificationAttempts { get; set; } = 5;
    public int PasswordResetHours { get; set; } = 1;
    public int PasswordResetResendMinutes { get; set; } = 5;
    public int MaximumLoginFailures { get; set; } = 5;
    public int LoginLockoutMinutes { get; set; } = 15;
    public int MinimumPasswordLength { get; set; } = 12;
    public int MaximumPasswordLength { get; set; } = 128;
}

public interface IEmailSender
{
    Task SendVerificationCodeAsync(
        string email,
        string firstName,
        string code,
        DateTime expiresAtUtc,
        CancellationToken cancellationToken = default);

    Task SendPasswordResetAsync(
        string email,
        string firstName,
        string resetUrl,
        DateTime expiresAtUtc,
        CancellationToken cancellationToken = default);
}

public sealed class EmailDeliveryException(string message, Exception? innerException = null)
    : Exception(message, innerException);

public sealed class AuthenticationStoreException(string message, Exception? innerException = null)
    : Exception(message, innerException);

public interface IJournalAuthenticationService
{
    Task<AuthResult<VerificationDispatch>> RegisterAsync(
        RegistrationInput input,
        CancellationToken cancellationToken = default);
    Task<AuthResult<VerificationDispatch>> ResendVerificationCodeAsync(
        string email,
        CancellationToken cancellationToken = default);
    Task<AuthResult<AuthenticatedSession>> VerifyEmailAsync(
        string email,
        string code,
        CancellationToken cancellationToken = default);
    Task<AuthResult<AuthenticatedSession>> LoginAsync(
        string email,
        string password,
        CancellationToken cancellationToken = default);
    Task<AuthResult<AuthenticatedSession>> SignInWithGoogleAsync(
        GoogleProfile profile,
        CancellationToken cancellationToken = default);
    Task<AuthResult> RequestPasswordResetAsync(
        string email,
        string publicBaseUrl,
        CancellationToken cancellationToken = default);
    Task<bool> IsPasswordResetTokenValidAsync(
        string token,
        CancellationToken cancellationToken = default);
    Task<AuthResult> ResetPasswordAsync(
        string token,
        string newPassword,
        string confirmPassword,
        CancellationToken cancellationToken = default);
    Task<SessionValidation?> ValidateSessionAsync(
        string sessionToken,
        CancellationToken cancellationToken = default);
    Task<AuthUser?> GetAccountAsync(
        string userId,
        CancellationToken cancellationToken = default);
    Task<bool> IsProfileImageReferencedAsync(
        string publicId,
        CancellationToken cancellationToken = default);
    Task<bool> RevokeSessionAsync(
        string userId,
        string sessionToken,
        CancellationToken cancellationToken = default);
    Task<List<AuthSessionSummary>> GetActiveSessionsAsync(
        string userId,
        string currentSessionToken,
        CancellationToken cancellationToken = default);
    Task<bool> RevokeSessionByIdAsync(
        string userId,
        string sessionId,
        CancellationToken cancellationToken = default);
    Task RevokeAllSessionsAsync(string userId, CancellationToken cancellationToken = default);
    Task<AuthResult<AuthUser>> UpdateProfileAsync(
        string userId,
        ProfileUpdate profile,
        CancellationToken cancellationToken = default);
    Task<AuthResult<AuthUser>> UpdateWorkspaceProfileAsync(
        string userId,
        ProfileUpdate profile,
        CancellationToken cancellationToken = default);
    Task<AuthResult<AuthUser>> UpdatePreferencesAsync(
        string userId,
        AccountPreferences preferences,
        CancellationToken cancellationToken = default);
    Task<AuthResult> ChangePasswordAsync(
        string userId,
        PasswordChange change,
        CancellationToken cancellationToken = default);
}
