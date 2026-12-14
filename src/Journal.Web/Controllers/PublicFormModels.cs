using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http;

namespace Journal.Web.Controllers;

public sealed class ContactFormModel
{
    [Required, StringLength(120, MinimumLength = 2)]
    public string Name { get; set; } = "";

    [Required, EmailAddress, StringLength(254)]
    public string Email { get; set; } = "";

    [Required, StringLength(160, MinimumLength = 3)]
    public string Subject { get; set; } = "";

    [Required, StringLength(5000, MinimumLength = 20)]
    public string Message { get; set; } = "";
}

public sealed class ReviewerApplicationFormModel
{
    [Required, StringLength(160, MinimumLength = 2)]
    public string FullName { get; set; } = "";

    [Required, EmailAddress, StringLength(254)]
    public string Email { get; set; } = "";

    [StringLength(200)]
    public string? Affiliation { get; set; }

    [StringLength(120)]
    public string? AcademicPosition { get; set; }

    [Required, StringLength(500, MinimumLength = 3)]
    public string AreasOfExpertise { get; set; } = "";

    [StringLength(3000)]
    public string? Qualifications { get; set; }

    [StringLength(5000)]
    public string? Biography { get; set; }

    [Url, StringLength(500)]
    public string? ProfileUrl { get; set; }

    public IFormFile? CvFile { get; set; }

    [Range(typeof(bool), "true", "true", ErrorMessage = "Please confirm the declaration.")]
    public bool Declaration { get; set; }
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
