namespace Journal.Core;

public abstract class JournalDocument
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}

public sealed class Author : JournalDocument
{
    public string Name { get; set; } = "";
    public string Slug { get; set; } = "";
    public string? ProfileImageUrl { get; set; }
    public ImageAsset? ProfileImage { get; set; }
    public string? Affiliation { get; set; }
    public string? Biography { get; set; }
    public string? Orcid { get; set; }
    public string[] ResearchInterests { get; set; } = [];
}

public sealed class JournalIssue : JournalDocument
{
    public string Volume { get; set; } = "";
    public string IssueNumber { get; set; } = "";
    public string Title { get; set; } = "";
    public string Slug { get; set; } = "";
    public string? CoverImageUrl { get; set; }
    public ImageAsset? CoverImage { get; set; }
    public string? PdfUrl { get; set; }
    public string? Description { get; set; }
    public DateTime? PublicationDate { get; set; }
    public bool IsCurrent { get; set; }
}

public sealed class Article : JournalDocument
{
    public string Title { get; set; } = "";
    public string Slug { get; set; } = "";
    public string? Abstract { get; set; }
    public string? FullText { get; set; }
    public string? PdfUrl { get; set; }
    public string? CoverImageUrl { get; set; }
    public ImageAsset? CoverImage { get; set; }
    public string Category { get; set; } = "";
    public string[] Keywords { get; set; } = [];
    public string[] AuthorIds { get; set; } = [];
    public string[] AuthorNames { get; set; } = [];
    public string? IssueId { get; set; }
    public string? Doi { get; set; }
    public string? ArticleType { get; set; }
    public DateTime? PublicationDate { get; set; }
    public bool IsPublished { get; set; }
    public bool IsFeatured { get; set; }
    public bool IsEditorsSelection { get; set; }
}

public sealed class CallForPapers : JournalDocument
{
    public string Title { get; set; } = "";
    public string? Description { get; set; }
    public DateTime? SubmissionDeadline { get; set; }
    public bool IsActive { get; set; }
    public string? CoverImageUrl { get; set; }
    public ImageAsset? CoverImage { get; set; }
    public string[] Themes { get; set; } = [];
}

public sealed class JournalAnnouncement : JournalDocument
{
    public string Title { get; set; } = "";
    public string Slug { get; set; } = "";
    public string? Description { get; set; }
    public string? FeaturedImageUrl { get; set; }
    public ImageAsset? FeaturedImage { get; set; }
    public string Category { get; set; } = "";
    public DateTime? PublishedAtUtc { get; set; }
    public DateTime? ExpiresAtUtc { get; set; }
    public string Status { get; set; } = "Draft";
}

public sealed class EditorialBoardMember : JournalDocument
{
    public string Name { get; set; } = "";
    public string Role { get; set; } = "";
    public string? PortraitImageUrl { get; set; }
    public ImageAsset? PortraitImage { get; set; }
    public string? Affiliation { get; set; }
    public string? Biography { get; set; }
}

public sealed class ManuscriptSubmission : JournalDocument
{
    public string ReferenceNumber { get; set; } = "";
    public string OwnerUserId { get; set; } = "";
    public string Title { get; set; } = "";
    public string Abstract { get; set; } = "";
    public string[] Keywords { get; set; } = [];
    public string ArticleType { get; set; } = "";
    public string ResearchArea { get; set; } = "";
    public string CorrespondingAuthorName { get; set; } = "";
    public string CorrespondingAuthorEmail { get; set; } = "";
    public string? CoAuthors { get; set; }
    public string? Affiliation { get; set; }
    public string? FundingInformation { get; set; }
    public string ManuscriptFileName { get; set; } = "";
    public string ManuscriptFilePath { get; set; } = "";
    public string[] SupportingFileNames { get; set; } = [];
    public string Status { get; set; } = "Submitted";
    public DateTime SubmittedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime LastUpdatedAtUtc { get; set; } = DateTime.UtcNow;
    public bool IsDemo { get; set; }
    public string? LatestAuthorMessage { get; set; }
    public bool ReviewFileAnonymized { get; set; }
    public List<ManuscriptWorkflowEvent> WorkflowHistory { get; set; } = [];
    public List<ManuscriptReviewerAssignment> ReviewerAssignments { get; set; } = [];
}

public sealed class ManuscriptReviewerAssignment
{
    public string ReviewerUserId { get; set; } = "";
    public string ReviewerDisplayName { get; set; } = "";
    public string ReviewerEmail { get; set; } = "";
    public string AssignedByUserId { get; set; } = "";
    public DateTime AssignedAtUtc { get; set; }
    public DateTime DeadlineUtc { get; set; }
    public string Status { get; set; } = "Invited";
    public DateTime? RespondedAtUtc { get; set; }
    public DateTime? ReviewSubmittedAtUtc { get; set; }
    public string? Recommendation { get; set; }
    public string? Summary { get; set; }
    public string? AuthorComments { get; set; }
    public string? ConfidentialComments { get; set; }
    public ReviewerReviewDraft? Draft { get; set; }
    public List<ReviewerReviewVersion> ReviewVersions { get; set; } = [];
    public List<ReviewerCriterionRating> EvaluationCriteria { get; set; } = [];
    public List<ReviewerIssueReport> Issues { get; set; } = [];
}

public sealed class ReviewerReviewDraft
{
    public string? Recommendation { get; set; }
    public string? Summary { get; set; }
    public string? AuthorComments { get; set; }
    public string? ConfidentialComments { get; set; }
    public List<ReviewerCriterionRating> EvaluationCriteria { get; set; } = [];
    public List<ReviewerIssueReport> Issues { get; set; } = [];
    public DateTime UpdatedAtUtc { get; set; }
}

public sealed class ReviewerReviewVersion
{
    public int Version { get; set; }
    public DateTime SubmittedAtUtc { get; set; }
    public string Recommendation { get; set; } = "";
    public string Summary { get; set; } = "";
    public string AuthorComments { get; set; } = "";
    public string ConfidentialComments { get; set; } = "";
    public List<ReviewerCriterionRating> EvaluationCriteria { get; set; } = [];
    public List<ReviewerIssueReport> Issues { get; set; } = [];
}

public sealed class ReviewerCriterionRating
{
    public string Criterion { get; set; } = "";
    public string Rating { get; set; } = "";
}

public sealed class ReviewerIssueReport
{
    public string Category { get; set; } = "";
    public string PageOrSection { get; set; } = "";
    public string Location { get; set; } = "";
    public string Description { get; set; } = "";
    public string Explanation { get; set; } = "";
    public string SuggestedCorrection { get; set; } = "";
    public string Severity { get; set; } = "";
}

public static class ReviewerReviewScale
{
    public static IReadOnlyList<string> Criteria { get; } = Array.AsReadOnly(new[]
    {
        "Originality and Contribution",
        "Relevance to AI Law and Human Rights",
        "Research Question and Objectives",
        "Literature Review",
        "Legal Analysis",
        "Research Methodology",
        "Accuracy of Legal References",
        "Factual Accuracy",
        "Argument Quality",
        "Structure and Organization",
        "Citation Quality",
        "Ethical Compliance",
        "Clarity and Academic Writing",
        "Overall Contribution"
    });

    public static IReadOnlyList<string> Ratings { get; } = Array.AsReadOnly(new[]
    {
        "Excellent",
        "Good",
        "Satisfactory",
        "Needs Improvement",
        "Poor",
        "Not Applicable"
    });

    public static IReadOnlyList<string> Recommendations { get; } = Array.AsReadOnly(new[]
    {
        "Accept",
        "Minor Revision",
        "Major Revision",
        "Reject",
        "Resubmit for Review"
    });

    public static IReadOnlyList<string> IssueCategories { get; } = Array.AsReadOnly(new[]
    {
        "Incorrect legal provision",
        "Inaccurate case citation",
        "Misrepresented judicial decision",
        "Unsupported factual claim",
        "Incorrect quotation",
        "Inconsistent argument",
        "Outdated legal reference",
        "Incorrect statistical information",
        "Missing citation",
        "Plagiarism or research-integrity concern",
        "Misleading AI claim",
        "Other academic or factual problem"
    });

    public static IReadOnlyList<string> IssueSeverities { get; } = Array.AsReadOnly(new[]
    {
        "Minor",
        "Moderate",
        "Major",
        "Critical"
    });
}

public sealed class ManuscriptWorkflowEvent
{
    public string ActorUserId { get; set; } = "";
    public string ActorRole { get; set; } = "";
    public string Action { get; set; } = "";
    public string? InternalNote { get; set; }
    public string? AuthorMessage { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}

public sealed class ManuscriptSubmissionQuery
{
    public string? Search { get; init; }
    public string? Status { get; init; }
    public string? ArticleType { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 20;
}

public sealed class ManuscriptSubmissionPage
{
    public IReadOnlyList<ManuscriptSubmissionSummary> Items { get; init; } = [];
    public int TotalCount { get; init; }
}

public sealed class ManuscriptSubmissionSummary
{
    public string Id { get; init; } = "";
    public string ReferenceNumber { get; init; } = "";
    public string Title { get; init; } = "";
    public string Abstract { get; init; } = "";
    public string ArticleType { get; init; } = "";
    public string ResearchArea { get; init; } = "";
    public string CorrespondingAuthorName { get; init; } = "";
    public string CorrespondingAuthorEmail { get; init; } = "";
    public string Status { get; init; } = "";
    public string ManuscriptFileName { get; init; } = "";
    public DateTime SubmittedAtUtc { get; init; }
    public DateTime LastUpdatedAtUtc { get; init; }
    public bool IsDemo { get; init; }
    public string? LatestAuthorMessage { get; init; }
}

public sealed class ManuscriptSubmissionCounts
{
    public int Total { get; init; }
    public int Submitted { get; init; }
    public int InitialScreening { get; init; }
    public int UnderReview { get; init; }
    public int RevisionRequired { get; init; }
    public int ReturnedToAuthor { get; init; }
    public int Accepted { get; init; }
    public int Rejected { get; init; }
    public int Published { get; init; }
}

public sealed class ReviewerAssignmentQuery
{
    public string? Status { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 20;
}

public sealed class ReviewerAssignmentPage
{
    public IReadOnlyList<ReviewerAssignmentSummary> Items { get; init; } = [];
    public int TotalCount { get; init; }
}

public class ReviewerAssignmentSummary
{
    public string SubmissionId { get; init; } = "";
    public string ReferenceNumber { get; init; } = "";
    public string Title { get; init; } = "";
    public string Abstract { get; init; } = "";
    public string ResearchArea { get; init; } = "";
    public string ManuscriptFileName { get; init; } = "";
    public string AssignmentStatus { get; init; } = "";
    public DateTime AssignedAtUtc { get; init; }
    public DateTime DeadlineUtc { get; init; }
    public DateTime? ReviewSubmittedAtUtc { get; init; }
    public string? Recommendation { get; init; }
}

public sealed class ReviewerAssignmentDetails : ReviewerAssignmentSummary
{
    public string ManuscriptFilePath { get; init; } = "";
    public string? Summary { get; init; }
    public string? AuthorComments { get; init; }
    public string? ConfidentialComments { get; init; }
    public ReviewerReviewDraft? Draft { get; init; }
    public IReadOnlyList<ReviewerReviewVersion> ReviewVersions { get; init; } = [];
    public IReadOnlyList<ReviewerCriterionRating> EvaluationCriteria { get; init; } = [];
    public IReadOnlyList<ReviewerIssueReport> Issues { get; init; } = [];
}

public sealed class EditorialDecisionSubmission
{
    public string Decision { get; init; } = "";
    public string? InternalNote { get; init; }
    public string AuthorMessage { get; init; } = "";
}

public sealed class ReviewerApplication : JournalDocument
{
    public string FullName { get; set; } = "";
    public string Email { get; set; } = "";
    public string PhoneNumber { get; set; } = "";
    public string WhatsAppNumber { get; set; } = "";
    public string? Affiliation { get; set; }
    public string? AcademicPosition { get; set; }
    public string[] AreasOfExpertise { get; set; } = [];
    public string? Qualifications { get; set; }
    public string? CvFileName { get; set; }
    public string? CvFilePath { get; set; }
    public bool AgeConfirmed { get; set; }
    public bool ConflictDisclosureAccepted { get; set; }
    public bool ResponsibilitiesAccepted { get; set; }
    public bool TermsAccepted { get; set; }
    public string Status { get; set; } = "Pending";
}

public sealed class ContactMessage : JournalDocument
{
    public string Name { set; get; } = "";
    public string Email { set; get; } = "";
    public string InquiryType { get; set; } = "";
    public string Subject { set; get; } = "";
    public string Message { set; get; } = "";
    public bool ConsentAccepted { get; set; }
}

public sealed class NewsletterSubscription : JournalDocument
{
    public string Email { get; set; } = "";
}
