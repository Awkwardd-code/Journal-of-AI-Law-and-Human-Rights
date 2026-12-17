using Journal.Core;

namespace Journal.Core.Authentication;

public static class JournalRoles
{
    public const string Reader = "Reader";
    public const string Author = "Author";
    public const string Reviewer = "Reviewer";
    public const string Editor = "Editor";
    public const string Administrator = "Administrator";

    private static readonly string[] RoleOrder =
    [
        Administrator,
        Editor,
        Reviewer,
        Author,
        Reader
    ];

    public static IReadOnlyList<string> GetAssignedRoles(AuthUser user)
    {
        ArgumentNullException.ThrowIfNull(user);
        return RoleOrder
            .Where(role =>
                string.Equals(user.Role, role, StringComparison.Ordinal) ||
                user.Roles.Contains(role, StringComparer.Ordinal))
            .ToArray();
    }

    public static string GetLandingRole(AuthUser user) =>
        GetAssignedRoles(user).FirstOrDefault() ?? Reader;
}

public static class AccountStatuses
{
    public const string Active = "Active";
    public const string Suspended = "Suspended";
    public const string Disabled = "Disabled";
}

public sealed class AuthUser : JournalDocument
{
    public string FirstName { get; set; } = "";
    public string LastName { get; set; } = "";
    public string Email { get; set; } = "";
    public string NormalizedEmail { get; set; } = "";
    public bool EmailVerified { get; set; }
    public string Role { get; set; } = JournalRoles.Reader;
    public List<string> Roles { get; set; } = [];
    public string Status { get; set; } = AccountStatuses.Active;
    public string? PasswordHash { get; set; }
    public string? Affiliation { get; set; }
    public string? Designation { get; set; }
    public string? Country { get; set; }
    public string? ResearchInterests { get; set; }
    public string? ProfileImageUrl { get; set; }
    public ImageAsset? ProfileImage { get; set; }
    public string? PhoneNumber { get; set; }
    public string? WebsiteUrl { get; set; }
    public string? LinkedInUrl { get; set; }
    public string? Biography { get; set; }
    public string? OrcidId { get; set; }
    public string? PreferredLanguage { get; set; }
    public string? TimeZone { get; set; }
    public bool NewsletterConsent { get; set; }
    public AccountPreferences Preferences { get; set; } = new();
    public List<AuthProviderIdentity> Providers { get; set; } = [];
    public int SecurityVersion { get; set; } = 1;
    public int FailedLoginCount { get; set; }
    public DateTime? LockoutUntilUtc { get; set; }
    public DateTime? LastPasswordResetRequestedAtUtc { get; set; }
}

public sealed class AuthProfileUpdate
{
    public string FirstName { get; init; } = "";
    public string LastName { get; init; } = "";
    public string? Affiliation { get; init; }
    public string? Designation { get; init; }
    public string? Country { get; init; }
    public string? ResearchInterests { get; init; }
    public string? ProfileImageUrl { get; init; }
    public ImageAsset? ProfileImage { get; init; }
    public bool UpdateProfileImage { get; init; }
    public string? PhoneNumber { get; init; }
    public string? WebsiteUrl { get; init; }
    public string? LinkedInUrl { get; init; }
    public string? Biography { get; init; }
    public string? OrcidId { get; init; }
    public string? PreferredLanguage { get; init; }
    public string? TimeZone { get; init; }
}

public sealed class AccountPreferences
{
    public bool ShowProfileInDirectory { get; set; }
    public bool ShowResearchInterests { get; set; }
    public bool ShowSavedCollections { get; set; }
    public bool EmailAnnouncements { get; set; }
    public bool EmailCallsForPapers { get; set; }
    public bool EmailNewIssues { get; set; }
    public bool EmailAccountActivity { get; set; } = true;
    public bool ShareReadingHistory { get; set; }
    public bool ShowActivityToMembers { get; set; }
    public bool AllowSearchEngines { get; set; }
}

public sealed class AuthProviderIdentity
{
    public string Provider { get; set; } = "";
    public string Subject { get; set; } = "";
    public string? ProviderEmail { get; set; }
    public bool ProviderEmailVerified { get; set; }
    public DateTime LinkedAtUtc { get; set; }
    public DateTime? LastUsedAtUtc { get; set; }
}

public sealed class PendingRegistration : JournalDocument
{
    public string FirstName { get; set; } = "";
    public string LastName { get; set; } = "";
    public string Email { get; set; } = "";
    public string NormalizedEmail { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public string VerificationCodeHash { get; set; } = "";
    public string? Affiliation { get; set; }
    public string? Designation { get; set; }
    public string? Country { get; set; }
    public string? ResearchInterests { get; set; }
    public bool NewsletterConsent { get; set; }
    public string Status { get; set; } = "Pending";
    public int VerificationAttempts { get; set; }
    public DateTime VerificationExpiresAtUtc { get; set; }
    public DateTime LastVerificationSentAtUtc { get; set; }
}

public sealed class PasswordResetToken : JournalDocument
{
    public string UserId { get; set; } = "";
    public string TokenHash { get; set; } = "";
    public DateTime ExpiresAtUtc { get; set; }
    public DateTime? ConsumedAtUtc { get; set; }
}

public sealed class AuthSession : JournalDocument
{
    public string UserId { get; set; } = "";
    public string SessionIdHash { get; set; } = "";
    public int SecurityVersion { get; set; }
    public DateTime ExpiresAtUtc { get; set; }
    public DateTime? RevokedAtUtc { get; set; }
    public DateTime LastActivityAtUtc { get; set; }
}

public enum RegistrationCompletionStatus
{
    Completed,
    AlreadyCompleted,
    EmailAlreadyRegistered
}
