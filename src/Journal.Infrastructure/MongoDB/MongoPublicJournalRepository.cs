using Journal.Core;
using Microsoft.Extensions.Options;
using MongoDB.Bson;
using MongoDB.Driver;

namespace Journal.Infrastructure.MongoDB;

public sealed class MongoPublicJournalRepository : IPublicJournalRepository
{
    private readonly MongoDbContext _context;
    private readonly MongoDbSettings _settings;

    public MongoPublicJournalRepository(MongoDbContext context, IOptions<MongoDbSettings> options)
    {
        _context = context;
        _settings = options.Value;
    }

    private string Collection(string name, string fallback) =>
        _settings.Collections.TryGetValue(name, out var configured) && !string.IsNullOrWhiteSpace(configured)
            ? configured
            : fallback;

    private async Task<List<T>> SafeFindAsync<T>(FilterDefinition<T> filter, CancellationToken cancellationToken)
    {
        try
        {
            var collectionName = typeof(T) switch
            {
                var t when t == typeof(Article) => Collection("Articles", "articles"),
                var t when t == typeof(Author) => "authors",
                var t when t == typeof(JournalIssue) => Collection("Issues", "issues"),
                var t when t == typeof(CallForPapers) => "calls_for_papers",
                var t when t == typeof(EditorialBoardMember) => "editorial_board",
                _ => typeof(T).Name.ToLowerInvariant()
            };
            return await _context.GetCollection<T>(collectionName)
                .Find(filter)
                .ToListAsync(cancellationToken);
        }
        catch (MongoException)
        {
            return [];
        }
        catch (TimeoutException)
        {
            return [];
        }
    }

    public async Task<List<Article>> GetPublishedArticlesAsync(int limit = 20, CancellationToken cancellationToken = default)
    {
        var articles = await SafeFindAsync(
            Builders<Article>.Filter.Eq(x => x.IsPublished, true),
            cancellationToken);
        return articles
            .OrderByDescending(x => x.PublicationDate)
            .Take(limit)
            .ToList();
    }

    public Task<Article?> GetArticleBySlugAsync(string slug, CancellationToken cancellationToken = default) =>
        GetSingleAsync<Article>(Builders<Article>.Filter.And(
            Builders<Article>.Filter.Eq(x => x.IsPublished, true),
            Builders<Article>.Filter.Eq(x => x.Slug, slug)), cancellationToken);

    public async Task<List<Article>> SearchArticlesAsync(string? query, string? category, int? year, CancellationToken cancellationToken = default)
    {
        var builders = Builders<Article>.Filter;
        var filters = new List<FilterDefinition<Article>> { builders.Eq(x => x.IsPublished, true) };
        if (!string.IsNullOrWhiteSpace(query))
        {
            var pattern = System.Text.RegularExpressions.Regex.Escape(query.Trim());
            filters.Add(builders.Or(
                builders.Regex(x => x.Title, new BsonRegularExpression(pattern, "i")),
                builders.Regex(x => x.Abstract, new BsonRegularExpression(pattern, "i"))));
        }
        if (!string.IsNullOrWhiteSpace(category))
            filters.Add(builders.Eq(x => x.Category, category));
        if (year.HasValue)
        {
            var start = new DateTime(year.Value, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            var end = start.AddYears(1);
            filters.Add(builders.Gte(x => x.PublicationDate, start));
            filters.Add(builders.Lt(x => x.PublicationDate, end));
        }
        var articles = await SafeFindAsync(builders.And(filters), cancellationToken);
        return articles.OrderByDescending(x => x.PublicationDate).ToList();
    }

    public Task<List<Author>> GetAuthorsAsync(CancellationToken cancellationToken = default) =>
        SafeFindAsync(Builders<Author>.Filter.Empty, cancellationToken);

    public Task<Author?> GetAuthorByIdAsync(string id, CancellationToken cancellationToken = default) =>
        GetSingleAsync<Author>(Builders<Author>.Filter.Eq(x => x.Id, id), cancellationToken);

    public async Task<List<JournalIssue>> GetIssuesAsync(CancellationToken cancellationToken = default)
    {
        var issues = await SafeFindAsync(Builders<JournalIssue>.Filter.Empty, cancellationToken);
        return issues.OrderByDescending(x => x.PublicationDate).ToList();
    }

    public Task<JournalIssue?> GetIssueBySlugAsync(string slug, CancellationToken cancellationToken = default) =>
        GetSingleAsync<JournalIssue>(Builders<JournalIssue>.Filter.Eq(x => x.Slug, slug), cancellationToken);

    public Task<JournalIssue?> GetCurrentIssueAsync(CancellationToken cancellationToken = default) =>
        GetSingleAsync<JournalIssue>(Builders<JournalIssue>.Filter.Eq(x => x.IsCurrent, true), cancellationToken);

    public async Task<List<CallForPapers>> GetActiveCallsAsync(CancellationToken cancellationToken = default)
    {
        var calls = await SafeFindAsync(Builders<CallForPapers>.Filter.Eq(x => x.IsActive, true), cancellationToken);
        return calls.OrderBy(x => x.SubmissionDeadline).ToList();
    }

    public async Task<List<EditorialBoardMember>> GetEditorialBoardAsync(CancellationToken cancellationToken = default)
    {
        var board = await SafeFindAsync(Builders<EditorialBoardMember>.Filter.Empty, cancellationToken);
        return board.ToList();
    }

    private async Task<T?> GetSingleAsync<T>(FilterDefinition<T> filter, CancellationToken cancellationToken)
    {
        var matches = await SafeFindAsync(filter, cancellationToken);
        return matches.FirstOrDefault();
    }

    private async Task InsertAsync<T>(string collectionName, T document, CancellationToken cancellationToken)
    {
        try
        {
            await _context.GetCollection<T>(collectionName).InsertOneAsync(document, cancellationToken: cancellationToken);
        }
        catch (MongoException)
        {
            throw new InvalidOperationException("The data service is currently unavailable.");
        }
        catch (TimeoutException)
        {
            throw new InvalidOperationException("The data service is currently unavailable.");
        }
    }

    public Task InsertSubmissionAsync(ManuscriptSubmission submission, CancellationToken cancellationToken = default) =>
        InsertAsync(Collection("Submissions", "submissions"), submission, cancellationToken);

    public Task InsertReviewerApplicationAsync(ReviewerApplication application, CancellationToken cancellationToken = default) =>
        InsertAsync("reviewer_applications", application, cancellationToken);

    public Task InsertContactMessageAsync(ContactMessage message, CancellationToken cancellationToken = default) =>
        InsertAsync("contact_messages", message, cancellationToken);

    public Task InsertNewsletterSubscriptionAsync(NewsletterSubscription subscription, CancellationToken cancellationToken = default) =>
        InsertAsync("newsletter_subscriptions", subscription, cancellationToken);
}
