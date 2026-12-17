using Journal.Core;
using Journal.Web.Controllers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging.Abstractions;

namespace Journal.IntegrationTests;

public sealed class ReviewerApplicationTests
{
    [Fact]
    public async Task ValidApplicationStoresPrivateCvAndPersistsPendingApplication()
    {
        var repository = new RecordingJournalRepository();
        var storage = new TestPrivateFileStorage();
        var controller = CreateController(repository, storage);
        var model = CreateValidApplication(PdfFile("%PDF-1.7\nexample"));

        var result = await controller.SubmitReviewerApplication(model, CancellationToken.None);

        Assert.Equal("/reviewers/apply", Assert.IsType<RedirectResult>(result).Url);
        Assert.Equal(
            "Your reviewer application has been received. The editorial team will review it.",
            controller.TempData["ReviewerApplicationSuccess"]);
        var application = Assert.IsType<ReviewerApplication>(repository.SavedApplication);
        Assert.Equal("reviewer@example.org", application.Email);
        Assert.Equal("555-123-4567", application.PhoneNumber);
        Assert.Equal("555-987-6543", application.WhatsAppNumber);
        Assert.Equal(["Constitutional Law", "Technology & AI Law"], application.AreasOfExpertise);
        Assert.Equal("reviewer.pdf", application.CvFileName);
        Assert.Equal("test-private-cv.pdf", application.CvFilePath);
        Assert.Equal("Pending", application.Status);
        Assert.True(application.AgeConfirmed);
        Assert.True(application.ConflictDisclosureAccepted);
        Assert.True(application.ResponsibilitiesAccepted);
        Assert.True(application.TermsAccepted);
        Assert.Equal(".pdf", storage.SavedExtension);
        Assert.Equal("%PDF-1.7\nexample", System.Text.Encoding.ASCII.GetString(storage.SavedContent!));
    }

    [Fact]
    public async Task UnsupportedExpertiseDoesNotSaveCvOrPersistApplication()
    {
        var repository = new RecordingJournalRepository();
        var storage = new TestPrivateFileStorage();
        var controller = CreateController(repository, storage);
        var model = CreateValidApplication(PdfFile("%PDF-1.7\nexample"));
        model.AreasOfExpertise = ["Unapproved field"];

        var result = await controller.SubmitReviewerApplication(model, CancellationToken.None);

        Assert.IsType<ViewResult>(result);
        Assert.Null(repository.SavedApplication);
        Assert.Null(storage.SavedContent);
        Assert.True(controller.ModelState.ContainsKey(nameof(model.AreasOfExpertise)));
    }

    [Fact]
    public async Task InvalidCvSignatureIsRejectedBeforePrivateStorage()
    {
        var repository = new RecordingJournalRepository();
        var storage = new TestPrivateFileStorage();
        var controller = CreateController(repository, storage);
        var model = CreateValidApplication(PdfFile("not a pdf"));

        var result = await controller.SubmitReviewerApplication(model, CancellationToken.None);

        Assert.IsType<ViewResult>(result);
        Assert.Null(repository.SavedApplication);
        Assert.Null(storage.SavedContent);
        Assert.True(controller.ModelState.ContainsKey(nameof(model.CvFile)));
    }

    [Fact]
    public async Task FailedDatabaseInsertRemovesPreviouslySavedCv()
    {
        var repository = new RecordingJournalRepository { ThrowOnInsert = true };
        var storage = new TestPrivateFileStorage();
        var controller = CreateController(repository, storage);

        var result = await controller.SubmitReviewerApplication(
            CreateValidApplication(PdfFile("%PDF-1.7\nexample")),
            CancellationToken.None);

        Assert.IsType<ViewResult>(result);
        Assert.Equal("test-private-cv.pdf", storage.DeletedKey);
        Assert.Null(storage.SavedContent);
        Assert.Null(repository.SavedApplication);
    }

    private static JournalPagesController CreateController(
        RecordingJournalRepository repository,
        TestPrivateFileStorage storage)
    {
        var controller = new JournalPagesController(
            repository,
            storage,
            new TestWebHostEnvironment(),
            new ConfigurationBuilder().Build(),
            NullLogger<JournalPagesController>.Instance);
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext()
        };
        controller.TempData = new TempDataDictionary(
            controller.HttpContext,
            new MemoryTempDataProvider());
        return controller;
    }

    private static ReviewerApplicationFormModel CreateValidApplication(IFormFile cvFile) => new()
    {
        FullName = "Example Reviewer",
        Email = "Reviewer@Example.org",
        PhoneNumber = "555-123-4567",
        WhatsAppNumber = "555-987-6543",
        Affiliation = "Example University",
        AcademicPosition = "Associate Professor",
        AreasOfExpertise = ["Constitutional Law", "Technology & AI Law"],
        Qualifications = "Relevant academic and professional experience.",
        CvFile = cvFile,
        AgeConfirmed = true,
        ConflictDisclosureAccepted = true,
        ResponsibilitiesAccepted = true,
        TermsAccepted = true
    };

    private static IFormFile PdfFile(string contents)
    {
        var bytes = System.Text.Encoding.ASCII.GetBytes(contents);
        return new FormFile(new MemoryStream(bytes), 0, bytes.Length, "CvFile", "reviewer.pdf");
    }

    private sealed class RecordingJournalRepository : IPublicJournalRepository
    {
        public ReviewerApplication? SavedApplication { get; private set; }
        public bool ThrowOnInsert { get; init; }

        public Task<List<CallForPapers>> GetActiveCallsAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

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

        public Task InsertReviewerApplicationAsync(
            ReviewerApplication application,
            CancellationToken cancellationToken = default)
        {
            if (ThrowOnInsert)
            {
                throw new InvalidOperationException("The data service is currently unavailable.");
            }

            SavedApplication = application;
            return Task.CompletedTask;
        }

        public Task InsertContactMessageAsync(ContactMessage message, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task InsertNewsletterSubscriptionAsync(
            NewsletterSubscription subscription,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class TestWebHostEnvironment : IWebHostEnvironment
    {
        public string ApplicationName { get; set; } = "Journal.IntegrationTests";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
        public string ContentRootPath { get; set; } = "";
        public string EnvironmentName { get; set; } = "Development";
        public string WebRootPath { get; set; } = "";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
    }

    private sealed class MemoryTempDataProvider : ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(HttpContext context) => new Dictionary<string, object>();

        public void SaveTempData(HttpContext context, IDictionary<string, object> values)
        {
        }
    }
}
