using System.ComponentModel.DataAnnotations;
using Journal.Core;
using Journal.Core.Authentication;

namespace Journal.Web.Models;

public sealed class RegisterAccountViewModel
{
    [Required, StringLength(80, MinimumLength = 1)]
    public string FirstName { get; set; } = "";

    [Required, StringLength(80, MinimumLength = 1)]
    public string LastName { get; set; } = "";

    [Required, EmailAddress, StringLength(254)]
    public string Email { get; set; } = "";

    [Required, StringLength(128, MinimumLength = 12)]
    public string Password { get; set; } = "";

    [Required, Compare(nameof(Password))]
    public string ConfirmPassword { get; set; } = "";

    [StringLength(160)]
    public string? Affiliation { get; set; }

    [StringLength(120)]
    public string? Designation { get; set; }

    [StringLength(100)]
    public string? Country { get; set; }

    [StringLength(300)]
    public string? ResearchInterests { get; set; }

    public bool NewsletterConsent { get; set; }
}

public sealed class LoginAccountViewModel
{
    [Required, EmailAddress, StringLength(254)]
    public string Email { get; set; } = "";

    [Required]
    public string Password { get; set; } = "";

    public string? ReturnUrl { get; set; }
}

public sealed class VerificationCodeViewModel
{
    [Required, EmailAddress, StringLength(254)]
    public string Email { get; set; } = "";

    [Required, StringLength(8, MinimumLength = 8)]
    public string Code { get; set; } = "";
}

public sealed class ForgotPasswordViewModel
{
    [Required, EmailAddress, StringLength(254)]
    public string Email { get; set; } = "";
}

public sealed class ResetPasswordViewModel
{
    public string Token { get; set; } = "";
    public bool CanReset { get; set; }

    [Required, StringLength(128, MinimumLength = 12)]
    public string NewPassword { get; set; } = "";

    [Required, Compare(nameof(NewPassword))]
    public string ConfirmPassword { get; set; } = "";
}

public sealed class UpdateAccountProfileViewModel
{
    [Required, StringLength(80, MinimumLength = 1)]
    public string FirstName { get; set; } = "";

    [Required, StringLength(80, MinimumLength = 1)]
    public string LastName { get; set; } = "";

    [StringLength(160)]
    public string? Affiliation { get; set; }

    [StringLength(120)]
    public string? Designation { get; set; }

    [StringLength(100)]
    public string? Country { get; set; }

    [StringLength(300)]
    public string? ResearchInterests { get; set; }
}

public sealed class ChangeAccountPasswordViewModel
{
    [Required]
    public string CurrentPassword { get; set; } = "";

    [Required, StringLength(128, MinimumLength = 12)]
    public string NewPassword { get; set; } = "";

    [Required, Compare(nameof(NewPassword))]
    public string ConfirmPassword { get; set; } = "";
}

public sealed class WorkspaceProfileFormViewModel
{
    [Required, StringLength(80, MinimumLength = 1)]
    public string FirstName { get; set; } = "";

    [Required, StringLength(80, MinimumLength = 1)]
    public string LastName { get; set; } = "";

    [StringLength(160)]
    public string? Affiliation { get; set; }

    [StringLength(120)]
    public string? Designation { get; set; }

    [StringLength(100)]
    public string? Country { get; set; }

    [StringLength(300)]
    public string? ResearchInterests { get; set; }

    [StringLength(500)]
    public string? ProfileImageUrl { get; set; }

    [StringLength(40)]
    public string? PhoneNumber { get; set; }

    [StringLength(300), Url]
    public string? WebsiteUrl { get; set; }

    [StringLength(300), Url]
    public string? LinkedInUrl { get; set; }

    [StringLength(1500)]
    public string? Biography { get; set; }

    [StringLength(64)]
    public string? OrcidId { get; set; }

    [StringLength(32)]
    public string? PreferredLanguage { get; set; }

    [StringLength(100)]
    public string? TimeZone { get; set; }
}

public sealed class WorkspaceProfileItemViewModel
{
    public string Title { get; set; } = "";
    public string Detail { get; set; } = "";
    public DateTime OccurredAtUtc { get; set; }
    public string? Url { get; set; }
}

public sealed class WorkspaceProfileViewModel
{
    public string Workspace { get; set; } = "";
    public string WorkspaceLabel { get; set; } = "";
    public string Email { get; set; } = "";
    public string Roles { get; set; } = "";
    public WorkspaceProfileFormViewModel Profile { get; set; } = new();
    public ImageAsset? CurrentProfileImage { get; set; }
    public int CompletenessPercent { get; set; }
    public string ContributionsUrl { get; set; } = "";
    public string ActivityUrl { get; set; } = "";
    public IReadOnlyList<WorkspaceProfileItemViewModel> RecentContributions { get; set; } = [];
    public IReadOnlyList<WorkspaceProfileItemViewModel> RecentActivity { get; set; } = [];
    public string? ActivityNotice { get; set; }
}

public sealed class ManageAccountViewModel
{
    public UpdateAccountProfileViewModel Profile { get; set; } = new();
    public AccountPreferences Preferences { get; set; } = new();
    public string Section { get; set; } = "general";
    public string Email { get; set; } = "";
    public string Role { get; set; } = "";
    public string? ProfileImageUrl { get; set; }
    public bool IsGoogleOnlyAccount { get; set; }
}
