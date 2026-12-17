using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http;

namespace Journal.Web.Controllers;

public static class ReviewerExpertiseOptions
{
    public static IReadOnlyList<string> All { get; } = Array.AsReadOnly(new[]
    {
        "Constitutional Law",
        "Criminal Law",
        "Civil Law",
        "Administrative Law",
        "Corporate & Commercial Law",
        "Human Rights",
        "Intellectual Property",
        "Family Law",
        "International Law",
        "Environmental Law",
        "Cyber Law",
        "Technology & AI Law",
        "Other"
    });
}

public sealed class ContactFormModel
{
    [Required, StringLength(120, MinimumLength = 2)]
    public string Name { get; set; } = "";

    [Required, EmailAddress, StringLength(254)]
    public string Email { get; set; } = "";

    [Required, RegularExpression("^(general|technical|editorial|partnership)$")]
    public string InquiryType { get; set; } = "";

    [Required, StringLength(160, MinimumLength = 3)]
    public string Subject { get; set; } = "";

    [Required, StringLength(1200, MinimumLength = 20)]
    public string Message { get; set; } = "";

    [Range(typeof(bool), "true", "true", ErrorMessage = "Please agree to the information use notice.")]
    public bool ConsentAccepted { get; set; }
}

public sealed class ReviewerApplicationFormModel
{
    [Required, StringLength(160, MinimumLength = 2)]
    public string FullName { get; set; } = "";

    [Required, EmailAddress, StringLength(254)]
    public string Email { get; set; } = "";

    [Required, Phone, StringLength(40)]
    public string PhoneNumber { get; set; } = "";

    [Required, Phone, StringLength(40)]
    public string WhatsAppNumber { get; set; } = "";

    [Required, StringLength(200)]
    public string? Affiliation { get; set; }

    [Required, StringLength(120)]
    public string? AcademicPosition { get; set; }

    [Required, MinLength(1), MaxLength(13)]
    public string[]? AreasOfExpertise { get; set; } = [];

    [StringLength(3000)]
    public string? Qualifications { get; set; }

    [Required]
    public IFormFile? CvFile { get; set; }

    [Range(typeof(bool), "true", "true", ErrorMessage = "Please confirm that you are at least 18 years old.")]
    public bool AgeConfirmed { get; set; }

    [Range(typeof(bool), "true", "true", ErrorMessage = "Please confirm that you will disclose conflicts of interest.")]
    public bool ConflictDisclosureAccepted { get; set; }

    [Range(typeof(bool), "true", "true", ErrorMessage = "Please accept the reviewer responsibilities.")]
    public bool ResponsibilitiesAccepted { get; set; }

    [Range(typeof(bool), "true", "true", ErrorMessage = "Please agree to the Terms & Conditions and Privacy Policy.")]
    public bool TermsAccepted { get; set; }
}

public sealed class SubmissionFormModel
{
    [Required, StringLength(240, MinimumLength = 8)]
    public string Title { get; set; } = "";

    [Required, StringLength(12000, MinimumLength = 100)]
    public string Abstract { get; set; } = "";

    [Required, StringLength(500)]
    public string Keywords { get; set; } = "";

    [Required, StringLength(80)]
    public string ArticleType { get; set; } = "";

    [Required, StringLength(160, MinimumLength = 2)]
    public string AuthorName { get; set; } = "";

    [Required, EmailAddress, StringLength(254)]
    public string AuthorEmail { get; set; } = "";

    [StringLength(200)]
    public string? Affiliation { get; set; }

    [StringLength(2000)]
    public string? CoAuthors { get; set; }

    public IFormFile? ManuscriptFile { get; set; }

    [Range(typeof(bool), "true", "true", ErrorMessage = "Please confirm the declaration.")]
    public bool Declaration { get; set; }
}
