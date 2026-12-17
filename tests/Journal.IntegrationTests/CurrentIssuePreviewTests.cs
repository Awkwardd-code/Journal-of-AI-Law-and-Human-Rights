using Journal.Core;
using Journal.Web.Controllers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging.Abstractions;

namespace Journal.IntegrationTests;

public sealed class CurrentIssuePreviewTests
{
    [Fact]
    public async Task DevelopmentPreviewUsesLatestArchiveIssueAndSupportsFilters()
    {
        var controller = CreateController(new TestJournalRepository([], []));

        var result = await controller.CurrentIssue(
            q: null,
            category: null,
            author: null,
            articleType: null,
            doi: "10.9999/jailhr.2026.03.003",
            year: null,
            sort: null,
            page: 1,
            CancellationToken.None);

        var view = Assert.IsType<ViewResult>(result);
        var issue = Assert.IsType<JournalIssue>(view.Model);
        var articles = Assert.IsAssignableFrom<IReadOnlyList<Article>>(view.ViewData["IssueArticles"]);

        Assert.True(Assert.IsType<bool>(view.ViewData["IsDemoData"]));
        Assert.Equal("The Future of AI Accountability", issue.Title);
        Assert.Equal(8, view.ViewData["IssueArticleCount"]);
        Assert.Single(articles);
        Assert.Equal("Human Rights Impact Assessments for Foundation Models", articles[0].Title);
        Assert.Equal(1, view.ViewData["TotalArticleCount"]);
    }

    [Fact]
    public async Task RealArchiveRecordsSuppressCurrentIssuePreview()
    {
        var existingIssue = new JournalIssue
        {
            Id = "real-issue",
            Slug = "real-issue",
            Title = "A real archived issue",
            Volume = "5",
            IssueNumber = "1"
        };
        var controller = CreateController(new TestJournalRepository([existingIssue], []));

        var result = await controller.CurrentIssue(
            null, null, null, null, null, null, null, 1, CancellationToken.None);

        var view = Assert.IsType<ViewResult>(result);
        Assert.Null(view.Model);
        Assert.False(Assert.IsType<bool>(view.ViewData["IsDemoData"]));
    }

    [Fact]
    public async Task ProductionNeverShowsCurrentIssuePreview()
    {
        var controller = CreateController(new TestJournalRepository([], []), "Production");

        var result = await controller.CurrentIssue(
            null, null, null, null, null, null, null, 1, CancellationToken.None);

        var view = Assert.IsType<ViewResult>(result);
        Assert.Null(view.Model);
        Assert.False(Assert.IsType<bool>(view.ViewData["IsDemoData"]));
        Assert.Empty(Assert.IsAssignableFrom<IReadOnlyList<Article>>(view.ViewData["IssueArticles"]));
    }

    private static JournalPagesController CreateController(
        IPublicJournalRepository repository,
        string environmentName = "Development")
    {
        var environment = new TestWebHostEnvironment { EnvironmentName = environmentName };
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Archives:EnableDemoData"] = "true",
                ["CurrentIssue:EnableDemoData"] = "true"
            })
            .Build();
        return new JournalPagesController(
            repository,
            new TestPrivateFileStorage(),
            environment,
            configuration,
            NullLogger<JournalPagesController>.Instance);
    }

    private sealed class TestWebHostEnvironment : IWebHostEnvironment
    {
        public string ApplicationName { get; set; } = "Journal.IntegrationTests";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
        public string ContentRootPath { get; set; } = "";
        public string EnvironmentName { get; set; } = "";
        public string WebRootPath { get; set; } = "";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
    }

    private sealed class TestJournalRepository(
        List<JournalIssue> issues,
        List<Article> articles) : IPublicJournalRepository
    {
        public Task<List<JournalIssue>> GetIssuesAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(issues);

        public Task<List<Article>> SearchArticlesAsync(
            string? query,
            string? category,
            int? year,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(articles);

        public Task<JournalIssue?> GetCurrentIssueAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<JournalIssue?>(null);

        public Task<Article?> GetArticleBySlugAsync(string slug, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<List<Article>> GetPublishedArticlesAsync(int limit = 20, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<JournalIssue?> GetIssueBySlugAsync(string slug, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<List<Author>> GetAuthorsAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<Author?> GetAuthorByIdAsync(string id, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<List<CallForPapers>> GetActiveCallsAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<List<EditorialBoardMember>> GetEditorialBoardAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task InsertSubmissionAsync(ManuscriptSubmission submission, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task InsertReviewerApplicationAsync(ReviewerApplication application, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task InsertContactMessageAsync(ContactMessage message, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task InsertNewsletterSubscriptionAsync(NewsletterSubscription subscription, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
