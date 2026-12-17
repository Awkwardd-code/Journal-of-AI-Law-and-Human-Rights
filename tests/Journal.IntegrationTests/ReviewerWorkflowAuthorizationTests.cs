using System.Security.Claims;
using Journal.Core;
using Journal.Web.Areas.Reviewer.Controllers;
using Journal.Web.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.Logging.Abstractions;

namespace Journal.IntegrationTests;

public sealed class ReviewerWorkflowAuthorizationTests
{
    [Fact]
    public async Task ReviewerCannotReadAssignmentOwnedByAnotherAccount()
    {
        var repository = new TestManuscriptRepository("assigned-reviewer");
        var controller = CreateController(repository, "different-reviewer");

        var result = await controller.Review("submission-id", CancellationToken.None);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task InvitationResponseUsesAuthenticatedReviewerIdentity()
    {
        var repository = new TestManuscriptRepository("current-reviewer");
        var controller = CreateController(repository, "current-reviewer");

        var result = await controller.AcceptInvitation("submission-id", CancellationToken.None);

        Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("current-reviewer", repository.RespondedReviewerId);
        Assert.True(repository.Accepted);
    }

    [Fact]
    public async Task ReviewSubmissionIsScopedToAuthenticatedReviewer()
    {
        var repository = new TestManuscriptRepository("current-reviewer")
        {
            AssignmentStatus = "Accepted"
        };
        var controller = CreateController(repository, "current-reviewer");
        var form = new ReviewerReviewFormModel
        {
            Recommendation = "Major Revision",
            Summary = new string('s', 120),
            AuthorComments = new string('a', 120),
            ConfidentialComments = "Confidential editorial notes.",
            EvaluationCriteria = ReviewerReviewScale.Criteria
                .Select(criterion => new ReviewerCriterionRating { Criterion = criterion, Rating = "Good" })
                .ToList(),
            Issues =
            [
                new ReviewerIssueReport
                {
                    Category = "Inaccurate case citation",
                    Severity = "Major",
                    PageOrSection = "Page 4",
                    Description = "The cited decision does not support the stated proposition."
                }
            ]
        };

        var result = await controller.Review("submission-id", form, CancellationToken.None);

        Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("current-reviewer", repository.SubmittedReviewerId);
        Assert.Equal("Major Revision", repository.SubmittedReview?.Recommendation);
        Assert.Single(repository.SubmittedReview!.Issues);
        Assert.Equal(ReviewerReviewScale.Criteria.Count, repository.SubmittedReview.EvaluationCriteria.Count);
    }

    [Fact]
    public async Task ReviewerCanSaveAnIncompleteDraftWithoutSubmittingIt()
    {
        var repository = new TestManuscriptRepository("current-reviewer")
        {
            AssignmentStatus = "Accepted"
        };
        var controller = CreateController(repository, "current-reviewer");
        var form = new ReviewerReviewFormModel
        {
            Summary = "An unfinished draft."
        };

        var result = await controller.SaveDraft("submission-id", form, CancellationToken.None);

        Assert.IsType<OkObjectResult>(result);
        Assert.Equal("current-reviewer", repository.SavedDraftReviewerId);
        Assert.Equal("An unfinished draft.", repository.SavedDraft?.Summary);
        Assert.Equal("InProgress", repository.AssignmentStatus);
        Assert.Null(repository.SubmittedReview);
    }

    [Fact]
    public async Task ReviewerCannotSaveDraftForAnotherReviewersAssignment()
    {
        var repository = new TestManuscriptRepository("assigned-reviewer");
        var controller = CreateController(repository, "different-reviewer");

        var result = await controller.SaveDraft("submission-id", new ReviewerReviewFormModel(), CancellationToken.None);

        Assert.IsType<NotFoundResult>(result);
        Assert.Null(repository.SavedDraftReviewerId);
    }

    [Fact]
    public async Task ReviewerDashboardMetricsAreCalculatedFromTheirAssignments()
    {
        var now = DateTime.UtcNow;
        var repository = new TestManuscriptRepository("current-reviewer");
        repository.ReviewerAssignments.AddRange(
        [
            new ReviewerAssignmentSummary
            {
                SubmissionId = "invited",
                AssignmentStatus = "Invited",
                AssignedAtUtc = now.AddDays(-1),
                DeadlineUtc = now.AddDays(10)
            },
            new ReviewerAssignmentSummary
            {
                SubmissionId = "overdue",
                AssignmentStatus = "InProgress",
                AssignedAtUtc = now.AddDays(-12),
                DeadlineUtc = now.AddDays(-2)
            },
            new ReviewerAssignmentSummary
            {
                SubmissionId = "completed",
                AssignmentStatus = "Completed",
                AssignedAtUtc = now.AddDays(-8),
                DeadlineUtc = now.AddDays(-3),
                ReviewSubmittedAtUtc = now.AddDays(-3)
            }
        ]);
        var controller = CreateController(repository, "current-reviewer");

        var result = await controller.Index(CancellationToken.None);

        var view = Assert.IsType<ViewResult>(result);
        var model = Assert.IsType<ReviewerDashboardViewModel>(view.Model);
        Assert.Equal(3, model.TotalInvitations);
        Assert.Equal(1, model.PendingInvitations);
        Assert.Equal(2, model.AcceptedInvitations);
        Assert.Equal(1, model.ActiveReviews);
        Assert.Equal(1, model.CompletedReviews);
        Assert.Equal(1, model.OverdueReviews);
        Assert.Equal(5, model.AverageCompletionDays);
    }

    [Fact]
    public async Task ReviewerCannotDownloadManuscriptBeforeAcceptingInvitation()
    {
        var repository = new TestManuscriptRepository("current-reviewer")
        {
            AssignmentStatus = "Invited"
        };
        var storage = new TestPrivateFileStorage();
        var controller = CreateController(repository, "current-reviewer", storage);

        var result = await controller.DownloadManuscript("submission-id", CancellationToken.None);

        Assert.IsType<NotFoundResult>(result);
        Assert.False(storage.OpenReadCalled);
    }

    private static DashboardController CreateController(
        TestManuscriptRepository repository,
        string authenticatedReviewerId,
        TestPrivateFileStorage? storage = null)
    {
        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, authenticatedReviewerId)],
                authenticationType: "test"))
        };
        var controller = new DashboardController(
            repository,
            storage ?? new TestPrivateFileStorage(),
            TimeProvider.System,
            NullLogger<DashboardController>.Instance)
        {
            ControllerContext = new ControllerContext { HttpContext = httpContext }
        };
        controller.TempData = new TempDataDictionary(httpContext, new EmptyTempDataProvider());
        return controller;
    }

    private sealed class TestManuscriptRepository(string assignedReviewerId) : IManuscriptRepository
    {
        public string AssignmentStatus { get; set; } = "Invited";
        public List<ReviewerAssignmentSummary> ReviewerAssignments { get; } = [];
        public string? RespondedReviewerId { get; private set; }
        public string? SubmittedReviewerId { get; private set; }
        public ManuscriptReviewerAssignment? SubmittedReview { get; private set; }
        public string? SavedDraftReviewerId { get; private set; }
        public ReviewerReviewDraft? SavedDraft { get; private set; }
        public bool Accepted { get; private set; }

        public Task CreateAsync(ManuscriptSubmission submission, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<ManuscriptSubmission?> FindByIdAsync(string id, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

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
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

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
            throw new NotSupportedException();

        public Task<ReviewerAssignmentPage> GetForReviewerAsync(
            string reviewerUserId,
            ReviewerAssignmentQuery query,
            CancellationToken cancellationToken = default)
        {
            var matches = reviewerUserId == assignedReviewerId
                ? ReviewerAssignments
                    .Where(item => string.IsNullOrWhiteSpace(query.Status) || item.AssignmentStatus == query.Status)
                    .ToList()
                : [];
            var pageSize = Math.Max(1, query.PageSize);
            return Task.FromResult(new ReviewerAssignmentPage
            {
                Items = matches.Skip((Math.Max(1, query.Page) - 1) * pageSize).Take(pageSize).ToList(),
                TotalCount = matches.Count
            });
        }

        public Task<ReviewerAssignmentDetails?> FindForReviewerAsync(
            string submissionId,
            string reviewerUserId,
            CancellationToken cancellationToken = default)
        {
            if (submissionId != "submission-id" || reviewerUserId != assignedReviewerId)
            {
                return Task.FromResult<ReviewerAssignmentDetails?>(null);
            }

            return Task.FromResult<ReviewerAssignmentDetails?>(new ReviewerAssignmentDetails
            {
                SubmissionId = submissionId,
                ReferenceNumber = "JLHR-TEST-1",
                Title = "A confidential manuscript",
                Abstract = "An anonymized abstract.",
                ResearchArea = "AI and law",
                ManuscriptFileName = "manuscript.pdf",
                ManuscriptFilePath = "private-key",
                AssignmentStatus = AssignmentStatus,
                DeadlineUtc = DateTime.UtcNow.AddDays(14)
            });
        }

        public Task<bool> TryRespondToReviewInvitationAsync(
            string submissionId,
            string reviewerUserId,
            bool accept,
            DateTime respondedAtUtc,
            CancellationToken cancellationToken = default)
        {
            RespondedReviewerId = reviewerUserId;
            Accepted = accept;
            return Task.FromResult(reviewerUserId == assignedReviewerId);
        }

        public Task<bool> TrySaveReviewDraftAsync(
            string submissionId,
            string reviewerUserId,
            ReviewerReviewDraft draft,
            DateTime savedAtUtc,
            CancellationToken cancellationToken = default)
        {
            if (reviewerUserId != assignedReviewerId ||
                AssignmentStatus is not ("Accepted" or "InProgress"))
            {
                return Task.FromResult(false);
            }

            SavedDraftReviewerId = reviewerUserId;
            SavedDraft = draft;
            AssignmentStatus = "InProgress";
            return Task.FromResult(true);
        }

        public Task<bool> TrySubmitReviewAsync(
            string submissionId,
            string reviewerUserId,
            ManuscriptReviewerAssignment review,
            DateTime submittedAtUtc,
            CancellationToken cancellationToken = default)
        {
            SubmittedReviewerId = reviewerUserId;
            SubmittedReview = review;
            return Task.FromResult(reviewerUserId == assignedReviewerId);
        }

        public Task<bool> TryCompleteEditorialDecisionAsync(
            string submissionId,
            string editorUserId,
            EditorialDecisionSubmission decision,
            DateTime decidedAtUtc,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(false);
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
