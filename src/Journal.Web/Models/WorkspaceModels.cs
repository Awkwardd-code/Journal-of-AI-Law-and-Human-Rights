using System.ComponentModel.DataAnnotations;
using Journal.Core;
using Microsoft.AspNetCore.Http;

namespace Journal.Web.Models;

public sealed class ManuscriptSubmissionFormModel
{
    [Required, StringLength(240, MinimumLength = 8)]
    public string Title { get; set; } = "";

    [Required, StringLength(12000, MinimumLength = 100)]
    public string Abstract { get; set; } = "";

    [Required, StringLength(500)]
    public string Keywords { get; set; } = "";

    [Required, StringLength(80)]
    public string ArticleType { get; set; } = "";

    [Required, StringLength(120)]
    public string ResearchArea { get; set; } = "";

    [StringLength(500)]
    public string? FundingInformation { get; set; }

    [StringLength(2000)]
    public string? CoAuthors { get; set; }

    [Required]
    public IFormFile? ManuscriptFile { get; set; }

    [Range(typeof(bool), "true", "true", ErrorMessage = "Please confirm the declarations before submitting.")]
    public bool OriginalityConfirmed { get; set; }

    [Range(typeof(bool), "true", "true", ErrorMessage = "Please confirm that all authors approved this submission.")]
    public bool AllAuthorsConfirmed { get; set; }

    [Range(typeof(bool), "true", "true", ErrorMessage = "Please confirm that funding and conflicts are disclosed.")]
    public bool DisclosuresConfirmed { get; set; }

    [Range(typeof(bool), "true", "true", ErrorMessage = "Please confirm the journal's submission requirements.")]
    public bool RequirementsConfirmed { get; set; }
}

public sealed class AuthorManuscriptsViewModel
{
    public ManuscriptSubmissionPage Page { get; init; } = new();
    public ManuscriptSubmissionCounts Counts { get; init; } = new();
    public string? Search { get; init; }
    public string? Status { get; init; }
    public string? ArticleType { get; init; }
    public int PageNumber { get; init; } = 1;
    public int PageSize { get; init; } = 10;
    public int TotalPages => Math.Max(1, (int)Math.Ceiling(Page.TotalCount / (double)PageSize));
}

public sealed class AuthorDashboardViewModel
{
    public ManuscriptSubmissionCounts Counts { get; init; } = new();
    public IReadOnlyList<ManuscriptSubmissionSummary> RecentSubmissions { get; init; } = [];
}

public sealed class EditorDashboardViewModel
{
    public ManuscriptSubmissionCounts Counts { get; init; } = new();
    public IReadOnlyList<ManuscriptSubmissionSummary> RecentSubmissions { get; init; } = [];
}

public sealed class EditorManuscriptsViewModel
{
    public ManuscriptSubmissionPage Page { get; init; } = new();
    public string? Search { get; init; }
    public string? Status { get; init; }
    public string? ArticleType { get; init; }
    public int PageNumber { get; init; } = 1;
    public int PageSize { get; init; } = 20;
    public int TotalPages => Math.Max(1, (int)Math.Ceiling(Page.TotalCount / (double)PageSize));
}

public sealed class ScreeningDecisionModel
{
    [Required]
    public string Decision { get; set; } = "";

    [StringLength(2000)]
    public string? InternalNote { get; set; }

    [StringLength(2000)]
    public string? AuthorMessage { get; set; }
}

public sealed class AssignReviewerModel
{
    [Required]
    public string SubmissionId { get; set; } = "";

    [Required, EmailAddress, StringLength(320)]
    public string ReviewerEmail { get; set; } = "";

    [Required, DataType(DataType.Date)]
    public DateTime? Deadline { get; set; }

    [Range(typeof(bool), "true", "true", ErrorMessage = "Confirm the manuscript file is anonymized before assigning a reviewer.")]
    public bool AnonymizationConfirmed { get; set; }
}

public sealed class EditorReviewerAssignmentsViewModel
{
    public IReadOnlyList<ManuscriptSubmissionSummary> EligibleSubmissions { get; init; } = [];
    public AssignReviewerModel Form { get; init; } = new();
}

public sealed class EditorialDecisionFormModel
{
    [Required]
    public string Decision { get; set; } = "";

    [StringLength(2000)]
    public string? InternalNote { get; set; }

    [Required, StringLength(2000, MinimumLength = 20)]
    public string AuthorMessage { get; set; } = "";
}

public sealed class EditorReviewerReportViewModel
{
    public string ReviewerName { get; init; } = "";
    public string Status { get; init; } = "";
    public DateTime DeadlineUtc { get; init; }
    public DateTime? SubmittedAtUtc { get; init; }
    public string? Recommendation { get; init; }
    public string? Summary { get; init; }
    public string? AuthorComments { get; init; }
    public string? ConfidentialComments { get; init; }
    public IReadOnlyList<ReviewerCriterionRating> EvaluationCriteria { get; init; } = [];
    public IReadOnlyList<ReviewerIssueReport> Issues { get; init; } = [];
}

public sealed class EditorReviewReportsViewModel
{
    public string SubmissionId { get; init; } = "";
    public string ReferenceNumber { get; init; } = "";
    public string Title { get; init; } = "";
    public string Status { get; init; } = "";
    public IReadOnlyList<EditorReviewerReportViewModel> Reports { get; init; } = [];
    public EditorialDecisionFormModel Form { get; init; } = new();
    public bool CanDecide =>
        Status == "Under Review" &&
        Reports.Any(report => report.Status == "Completed") &&
        Reports.All(report => report.Status is "Completed" or "Declined");
}

public sealed class ReviewerAssignmentsViewModel
{
    public ReviewerAssignmentPage Page { get; init; } = new();
    public int PageNumber { get; init; } = 1;
    public int PageSize { get; init; } = 20;
    public int TotalPages => Math.Max(1, (int)Math.Ceiling(Page.TotalCount / (double)PageSize));
}

public sealed class ReviewerDashboardViewModel
{
    public DateTime AsOfUtc { get; init; }
    public int TotalInvitations { get; init; }
    public int PendingInvitations { get; init; }
    public int AcceptedInvitations { get; init; }
    public int ActiveReviews { get; init; }
    public int CompletedReviews { get; init; }
    public int RevisionReviews { get; init; }
    public int OverdueReviews { get; init; }
    public double? AverageCompletionDays { get; init; }
    public IReadOnlyList<ReviewerAssignmentSummary> UpcomingDeadlines { get; init; } = [];
    public IReadOnlyList<ReviewerAssignmentSummary> RecentActivity { get; init; } = [];
}

public sealed class ReviewerReviewFormModel
{
    [StringLength(40)]
    public string Recommendation { get; set; } = "";

    [StringLength(5000)]
    public string Summary { get; set; } = "";

    [StringLength(5000)]
    public string AuthorComments { get; set; } = "";

    [StringLength(5000)]
    public string? ConfidentialComments { get; set; }

    public List<ReviewerCriterionRating> EvaluationCriteria { get; set; } =
        ReviewerReviewScale.Criteria
            .Select(criterion => new ReviewerCriterionRating { Criterion = criterion })
            .ToList();

    public List<ReviewerIssueReport> Issues { get; set; } = [];
}

public sealed class ReviewerReviewViewModel
{
    public string SubmissionId { get; init; } = "";
    public string ReferenceNumber { get; init; } = "";
    public string Title { get; init; } = "";
    public string Abstract { get; init; } = "";
    public string ResearchArea { get; init; } = "";
    public string ManuscriptFileName { get; init; } = "";
    public string AssignmentStatus { get; init; } = "";
    public DateTime DeadlineUtc { get; init; }
    public string? Recommendation { get; init; }
    public string? Summary { get; init; }
    public string? AuthorComments { get; init; }
    public string? ConfidentialComments { get; init; }
    public IReadOnlyList<ReviewerReviewVersion> ReviewVersions { get; init; } = [];
    public IReadOnlyList<ReviewerCriterionRating> EvaluationCriteria { get; init; } = [];
    public IReadOnlyList<ReviewerIssueReport> Issues { get; init; } = [];
    public ReviewerReviewFormModel Form { get; init; } = new();
}

public sealed class EditorScreeningViewModel
{
    public string Id { get; init; } = "";
    public string ReferenceNumber { get; init; } = "";
    public string Title { get; init; } = "";
    public string Abstract { get; init; } = "";
    public string ArticleType { get; init; } = "";
    public string ResearchArea { get; init; } = "";
    public string CorrespondingAuthorName { get; init; } = "";
    public string CorrespondingAuthorEmail { get; init; } = "";
    public string ManuscriptFileName { get; init; } = "";
    public string Status { get; init; } = "";
    public DateTime SubmittedAtUtc { get; init; }
    public bool CanScreen => Status is "Submitted" or "Initial Screening";
    public string? Decision { get; init; }
    public string? InternalNote { get; init; }
    public string? AuthorMessage { get; init; }
}

public sealed class AdminManuscriptsViewModel
{
    public ManuscriptSubmissionPage Page { get; init; } = new();
    public ManuscriptSubmissionCounts Counts { get; init; } = new();
    public string? Search { get; init; }
    public string? Status { get; init; }
    public int PageNumber { get; init; } = 1;
    public int PageSize { get; init; } = 20;
    public int TotalPages => Math.Max(1, (int)Math.Ceiling(Page.TotalCount / (double)PageSize));
}
