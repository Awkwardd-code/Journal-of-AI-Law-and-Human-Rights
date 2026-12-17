using Journal.Core;
using Journal.Web.Controllers;
using Journal.Web.Models;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;

namespace Journal.IntegrationTests;

public sealed class ArchivesCalendarTests
{
    [Fact]
    public async Task DevelopmentPreviewFillsEmptyArchiveAndCalendarSelectsPapersByDate()
    {
        var controller = CreateController(new TestJournalRepository([], []));

        var result = await controller.Archives(
            q: null,
            year: null,
            volume: null,
            sort: null,
            page: 1,
            calendarYear: 2026,
            calendarMonth: 12,
            date: new DateTime(2026, 12, 4),
            CancellationToken.None);

        var model = Assert.IsType<ArchivesPageViewModel>(Assert.IsType<ViewResult>(result).Model);
        Assert.True(model.IsDemoData);
        Assert.Equal(18, model.TotalIssueCount);
        Assert.Equal(1, model.CalendarArticleCounts[4]);
        Assert.Single(model.SelectedDateArticles);
        Assert.Equal("Who Is Accountable for an AI-Assisted Decision?", model.SelectedDateArticles[0].Title);
    }

    [Fact]
    public async Task RealArchiveRecordsReplaceDevelopmentPreviewData()
    {
        var realIssue = new JournalIssue
        {
            Id = "real-issue",
            Slug = "real-issue",
            Volume = "4",
            IssueNumber = "1",
            Title = "Real published issue",
            PublicationDate = new DateTime(2026, 11, 1)
        };
        var controller = CreateController(new TestJournalRepository([realIssue], []));

        var result = await controller.Archives(
            q: null,
            year: null,
            volume: null,
            sort: null,
            page: 1,
            calendarYear: null,
            calendarMonth: null,
            date: null,
            CancellationToken.None);

        var model = Assert.IsType<ArchivesPageViewModel>(Assert.IsType<ViewResult>(result).Model);
        Assert.False(model.IsDemoData);
        Assert.Equal("Real published issue", Assert.Single(model.Issues).Title);
    }

    [Fact]
    public async Task ProductionNeverShowsDevelopmentPreviewData()
    {
        var controller = CreateController(new TestJournalRepository([], []), "Production");

        var result = await controller.Archives(
            q: null,
            year: null,
            volume: null,
            sort: null,
            page: 1,
            calendarYear: null,
            calendarMonth: null,
            date: null,
            cancellationToken: CancellationToken.None);

        var model = Assert.IsType<ArchivesPageViewModel>(Assert.IsType<ViewResult>(result).Model);
        Assert.False(model.IsDemoData);
        Assert.Empty(model.Issues);
    }

    private static JournalPagesController CreateController(
        IPublicJournalRepository repository,
        string environmentName = "Development")
    {
        var environment = new TestWebHostEnvironment { EnvironmentName = environmentName };
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Archives:EnableDemoData"] = "true" })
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

        public Task<Article?> GetArticleBySlugAsync(string slug, CancellationToken cancellationToken = default) =>
            Task.FromResult<Article?>(null);

        public Task<List<Article>> GetPublishedArticlesAsync(int limit = 20, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<JournalIssue?> GetIssueBySlugAsync(string slug, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<List<Author>> GetAuthorsAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<Author?> GetAuthorByIdAsync(string id, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<JournalIssue?> GetCurrentIssueAsync(CancellationToken cancellationToken = default) =>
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
