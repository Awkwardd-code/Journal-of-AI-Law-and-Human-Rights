using Journal.Core;
using Journal.Web.Controllers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging.Abstractions;

namespace Journal.IntegrationTests;

public sealed class CallForPapersPreviewTests
{
    [Fact]
    public async Task DevelopmentPreviewProvidesCallsWhenNoActiveCallsExist()
    {
        var controller = CreateController([]);

        var result = await controller.CallForPapers(CancellationToken.None);

        var view = Assert.IsType<ViewResult>(result);
        var calls = Assert.IsAssignableFrom<IReadOnlyList<CallForPapers>>(view.Model);

        Assert.True(Assert.IsType<bool>(view.ViewData["IsDemoData"]));
        Assert.Equal(3, calls.Count);
        Assert.Equal("AI Accountability and Public Law", calls[0].Title);
        Assert.All(calls, call => Assert.True(call.IsActive));
        Assert.All(calls, call => Assert.NotNull(call.SubmissionDeadline));
    }

    [Fact]
    public async Task RealActiveCallsReplaceDevelopmentPreview()
    {
        var realCall = new CallForPapers
        {
            Id = "real-call",
            Title = "Real published call",
            IsActive = true
        };
        var controller = CreateController([realCall]);

        var result = await controller.CallForPapers(CancellationToken.None);

        var view = Assert.IsType<ViewResult>(result);
        var calls = Assert.IsAssignableFrom<IReadOnlyList<CallForPapers>>(view.Model);

        Assert.False(Assert.IsType<bool>(view.ViewData["IsDemoData"]));
        Assert.Equal("Real published call", Assert.Single(calls).Title);
    }

    [Fact]
    public async Task ProductionNeverShowsCallForPapersPreview()
    {
        var controller = CreateController([], "Production");

        var result = await controller.CallForPapers(CancellationToken.None);

        var view = Assert.IsType<ViewResult>(result);
        Assert.False(Assert.IsType<bool>(view.ViewData["IsDemoData"]));
        Assert.Empty(Assert.IsAssignableFrom<IReadOnlyList<CallForPapers>>(view.Model));
    }

    private static JournalPagesController CreateController(
        List<CallForPapers> activeCalls,
        string environmentName = "Development")
    {
        var environment = new TestWebHostEnvironment { EnvironmentName = environmentName };
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["CallForPapers:EnableDemoData"] = "true"
            })
            .Build();
        return new JournalPagesController(
            new TestJournalRepository(activeCalls),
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

    private sealed class TestJournalRepository(List<CallForPapers> activeCalls) : IPublicJournalRepository
    {
        public Task<List<CallForPapers>> GetActiveCallsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(activeCalls);

        public Task<List<Article>> GetPublishedArticlesAsync(int limit = 20, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<Article?> GetArticleBySlugAsync(string slug, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<List<Article>> SearchArticlesAsync(
            string? query,
            string? category,
            int? year,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<List<Author>> GetAuthorsAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<Author?> GetAuthorByIdAsync(string id, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<List<JournalIssue>> GetIssuesAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<JournalIssue?> GetIssueBySlugAsync(string slug, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<JournalIssue?> GetCurrentIssueAsync(CancellationToken cancellationToken = default) =>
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
