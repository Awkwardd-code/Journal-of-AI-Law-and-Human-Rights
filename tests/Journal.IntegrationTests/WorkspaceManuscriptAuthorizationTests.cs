using System.Security.Claims;
using Journal.Core;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.Logging.Abstractions;
using AuthorDashboardController = Journal.Web.Areas.Author.Controllers.DashboardController;
using EditorDashboardController = Journal.Web.Areas.Editor.Controllers.DashboardController;

namespace Journal.IntegrationTests;

public sealed class WorkspaceManuscriptAuthorizationTests
{
    [Fact]
    public async Task AuthorCannotDownloadAnotherAuthorsManuscript()
    {
        var repository = new TestManuscriptRepository(new ManuscriptSubmission
        {
            Id = "submission-id",
            OwnerUserId = "different-author",
            ManuscriptFilePath = "private-file.pdf",
            ManuscriptFileName = "manuscript.pdf"
        });
        var storage = new TestPrivateFileStorage();
        var controller = new AuthorDashboardController(
            repository,
            storage,
            TimeProvider.System,
            NullLogger<AuthorDashboardController>.Instance)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(
                        [new Claim(ClaimTypes.NameIdentifier, "current-author")],
                        authenticationType: "test"))
                }
            }
        };

        var result = await controller.DownloadManuscript("submission-id", CancellationToken.None);

        Assert.IsType<NotFoundResult>(result);
        Assert.False(storage.OpenReadCalled);
    }

    [Fact]
    public async Task EditorCannotTransitionAManuscriptThatIsNotAwaitingScreening()
    {
        var repository = new TestManuscriptRepository(new ManuscriptSubmission
        {
            Id = "submission-id",
            OwnerUserId = "author-id",
            Status = "Under Review"
        });
        var controller = new EditorDashboardController(
            repository,
            new TestPrivateFileStorage(),
            TimeProvider.System,
            NullLogger<EditorDashboardController>.Instance)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(
                        [new Claim(ClaimTypes.NameIdentifier, "editor-id")],
                        authenticationType: "test"))
                }
            }
        };
        controller.TempData = new TempDataDictionary(
            controller.ControllerContext.HttpContext,
            new EmptyTempDataProvider());

        var result = await controller.ScreeningDecision(
            "submission-id",
            new Journal.Web.Models.ScreeningDecisionModel { Decision = "proceed" },
            CancellationToken.None);

        Assert.IsType<RedirectToActionResult>(result);
        Assert.False(repository.ScreeningTransitionCalled);
    }

    [Fact]
    public async Task EditorCannotDecideUntilAllReviewInvitationsAreResolved()
    {
        var repository = new TestManuscriptRepository(new ManuscriptSubmission
        {
            Id = "submission-id",
            OwnerUserId = "author-id",
            Status = "Under Review",
            ReviewerAssignments =
            [
                new ManuscriptReviewerAssignment { ReviewerUserId = "reviewer-1", Status = "Completed" },
                new ManuscriptReviewerAssignment { ReviewerUserId = "reviewer-2", Status = "Accepted" }
            ]
        });
        var controller = CreateEditorController(repository);

        var result = await controller.EditorialDecision(
            "submission-id",
            new Journal.Web.Models.EditorialDecisionFormModel
            {
                Decision = "accept",
                AuthorMessage = "The manuscript has been accepted."
            },
            CancellationToken.None);

        Assert.IsType<RedirectToActionResult>(result);
        Assert.False(repository.EditorialDecisionCalled);
    }

    [Fact]
    public async Task EditorCanDecideAfterReviewIsCompleteAndOtherInvitationsAreDeclined()
    {
        var repository = new TestManuscriptRepository(new ManuscriptSubmission
        {
            Id = "submission-id",
            OwnerUserId = "author-id",
            Status = "Under Review",
            ReviewerAssignments =
            [
                new ManuscriptReviewerAssignment { ReviewerUserId = "reviewer-1", Status = "Completed" },
                new ManuscriptReviewerAssignment { ReviewerUserId = "reviewer-2", Status = "Declined" }
            ]
        });
        var controller = CreateEditorController(repository);

        var result = await controller.EditorialDecision(
            "submission-id",
            new Journal.Web.Models.EditorialDecisionFormModel
            {
                Decision = "major-revision",
                AuthorMessage = "Please submit a revised manuscript addressing the reports."
            },
            CancellationToken.None);

        Assert.IsType<RedirectToActionResult>(result);
        Assert.True(repository.EditorialDecisionCalled);
        Assert.Equal("editor-id", repository.DecisionEditorId);
        Assert.Equal("major-revision", repository.Decision?.Decision);
    }

    private static EditorDashboardController CreateEditorController(TestManuscriptRepository repository)
    {
        var context = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, "editor-id")],
                authenticationType: "test"))
        };
        var controller = new EditorDashboardController(
            repository,
            new TestPrivateFileStorage(),
            TimeProvider.System,
            NullLogger<EditorDashboardController>.Instance)
        {
            ControllerContext = new ControllerContext { HttpContext = context },
            TempData = new TempDataDictionary(context, new EmptyTempDataProvider())
        };
        return controller;
    }

    private sealed class TestManuscriptRepository(ManuscriptSubmission record) : IManuscriptRepository
    {
        public bool ScreeningTransitionCalled { get; private set; }
        public bool EditorialDecisionCalled { get; private set; }
        public string? DecisionEditorId { get; private set; }
        public EditorialDecisionSubmission? Decision { get; private set; }

        public Task CreateAsync(ManuscriptSubmission submission, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<ManuscriptSubmission?> FindByIdAsync(string id, CancellationToken cancellationToken = default) =>
            Task.FromResult<ManuscriptSubmission?>(record.Id == id ? record : null);

        public Task<ManuscriptSubmissionPage> GetForAuthorAsync(
            string authorId,
            ManuscriptSubmissionQuery query,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<ManuscriptSubmissionPage> GetForEditorialAsync(
            ManuscriptSubmissionQuery query,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<ManuscriptSubmissionCounts> GetCountsAsync(
            string? authorId = null,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<List<ManuscriptSubmission>> GetRecentForEditorialAsync(
            int limit,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<bool> TryCompleteScreeningAsync(
            string submissionId,
            string expectedStatus,
            string nextStatus,
            ManuscriptWorkflowEvent workflowEvent,
            CancellationToken cancellationToken = default)
        {
            ScreeningTransitionCalled = true;
            return Task.FromResult(false);
        }

        public Task<bool> TryAssignReviewerAsync(
            string submissionId,
            string reviewerUserId,
            string editorUserId,
            string reviewerDisplayName,
            string reviewerEmail,
            bool anonymizationConfirmed,
            DateTime deadlineUtc,
            DateTime assignedAtUtc,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(false);

        public Task<ReviewerAssignmentPage> GetForReviewerAsync(
            string reviewerUserId,
            ReviewerAssignmentQuery query,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new ReviewerAssignmentPage());

        public Task<ReviewerAssignmentDetails?> FindForReviewerAsync(
            string submissionId,
            string reviewerUserId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<ReviewerAssignmentDetails?>(null);

        public Task<bool> TryRespondToReviewInvitationAsync(
            string submissionId,
            string reviewerUserId,
            bool accept,
            DateTime respondedAtUtc,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(false);

        public Task<bool> TrySaveReviewDraftAsync(
            string submissionId,
            string reviewerUserId,
            ReviewerReviewDraft draft,
            DateTime savedAtUtc,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(false);

        public Task<bool> TrySubmitReviewAsync(
            string submissionId,
            string reviewerUserId,
            ManuscriptReviewerAssignment review,
            DateTime submittedAtUtc,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(false);

        public Task<bool> TryCompleteEditorialDecisionAsync(
            string submissionId,
            string editorUserId,
            EditorialDecisionSubmission decision,
            DateTime decidedAtUtc,
            CancellationToken cancellationToken = default)
        {
            EditorialDecisionCalled = true;
            DecisionEditorId = editorUserId;
            Decision = decision;
            return Task.FromResult(true);
        }
    }

    private sealed class TestPrivateFileStorage : IPrivateFileStorage
    {
        public bool OpenReadCalled { get; private set; }

        public Task<string> SaveAsync(
            Stream content,
            string extension,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<Stream?> OpenReadAsync(string storageKey, CancellationToken cancellationToken = default)
        {
            OpenReadCalled = true;
            return Task.FromResult<Stream?>(new MemoryStream());
        }

        public Task DeleteAsync(string storageKey, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class EmptyTempDataProvider : ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(HttpContext context) => new Dictionary<string, object>();

        public void SaveTempData(HttpContext context, IDictionary<string, object> values) { }
    }
}
