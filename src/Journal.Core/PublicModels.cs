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
    public string[] Themes { get; set; } = [];
}

public sealed class EditorialBoardMember : JournalDocument
{
    public string Name { get; set; } = "";
    public string Role { get; set; } = "";
    public string? Affiliation { get; set; }
    public string? Biography { get; set; }
}

public sealed class ManuscriptSubmission : JournalDocument
{
    public string ReferenceNumber { get; set; } = "";
    public string Title { get; set; } = "";
    public string Abstract { get; set; } = "";
    public string[] Keywords { get; set; } = [];
    public string ArticleType { get; set; } = "";
    public string CorrespondingAuthorName { get; set; } = "";
    public string CorrespondingAuthorEmail { get; set; } = "";
    public string? CoAuthors { get; set; }
    public string? Affiliation { get; set; }
    public string ManuscriptFileName { get; set; } = "";
    public string ManuscriptFilePath { get; set; } = "";
    public string[] SupportingFileNames { get; set; } = [];
    public string Status { get; set; } = "Submitted";
}

public sealed class ReviewerApplication : JournalDocument
{
    public string FullName { get; set; } = "";
    public string Email { get; set; } = "";
    public string? Affiliation { get; set; }
    public string? AcademicPosition { get; set; }
    public string[] AreasOfExpertise { get; set; } = [];
    public string? Qualifications { get; set; }
    public string? Biography { get; set; }
    public string? ProfileUrl { get; set; }
    public string? CvFileName { get; set; }
    public string? CvFilePath { get; set; }
    public string Status { get; set; } = "Pending";
}

public sealed class ContactMessage : JournalDocument
{
    public string Name { set; get; } = "";
    public string Email { set; get; } = "";
    public string Subject { set; get; } = "";
    public string Message { set; get; } = "";
}

public sealed class NewsletterSubscription : JournalDocument
{
    public string Email { get; set; } = "";
}
