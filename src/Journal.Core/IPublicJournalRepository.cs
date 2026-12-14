namespace Journal.Core;

public interface IPublicJournalRepository
{
    Task<List<Article>> GetPublishedArticlesAsync(int limit = 20, CancellationToken cancellationToken = default);
    Task<Article?> GetArticleBySlugAsync(string slug, CancellationToken cancellationToken = default);
    Task<List<Article>> SearchArticlesAsync(string? query, string? category, int? year, CancellationToken cancellationToken = default);
    Task<List<Author>> GetAuthorsAsync(CancellationToken cancellationToken = default);
    Task<Author?> GetAuthorByIdAsync(string id, CancellationToken cancellationToken = default);
    Task<List<JournalIssue>> GetIssuesAsync(CancellationToken cancellationToken = default);
    Task<JournalIssue?> GetIssueBySlugAsync(string slug, CancellationToken cancellationToken = default);
    Task<JournalIssue?> GetCurrentIssueAsync(CancellationToken cancellationToken = default);
    Task<List<CallForPapers>> GetActiveCallsAsync(CancellationToken cancellationToken = default);
    Task<List<EditorialBoardMember>> GetEditorialBoardAsync(CancellationToken cancellationToken = default);
    Task InsertSubmissionAsync(ManuscriptSubmission submission, CancellationToken cancellationToken = default);
    Task InsertReviewerApplicationAsync(ReviewerApplication application, CancellationToken cancellationToken = default);
    Task InsertContactMessageAsync(ContactMessage message, CancellationToken cancellationToken = default);
    Task InsertNewsletterSubscriptionAsync(NewsletterSubscription subscription, CancellationToken cancellationToken = default);
}
