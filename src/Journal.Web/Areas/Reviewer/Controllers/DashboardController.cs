using System.Security.Claims;
using Journal.Core;
using Journal.Core.Authentication;
using Journal.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Journal.Web.Areas.Reviewer.Controllers;

[Area("Reviewer")]
[Authorize(Roles = JournalRoles.Reviewer)]
public sealed class DashboardController : Controller
{
    private readonly IManuscriptRepository _manuscripts;
    private readonly IPrivateFileStorage _fileStorage;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<DashboardController> _logger;

    public DashboardController(
        IManuscriptRepository manuscripts,
        IPrivateFileStorage fileStorage,
        TimeProvider timeProvider,
        ILogger<DashboardController> logger)
    {
        _manuscripts = manuscripts;
        _fileStorage = fileStorage;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        ViewData["Title"] = "Reviewer Overview";
        ViewData["Description"] = "Your invitations, active reviews, and upcoming deadlines.";
        var reviewerId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(reviewerId))
        {
            return Forbid();
        }

        try
        {
            var assignments = await LoadAllReviewerAssignmentsAsync(reviewerId, cancellationToken);
            var nowUtc = _timeProvider.GetUtcNow().UtcDateTime;
            var activeReviews = assignments
                .Where(item => item.AssignmentStatus is "Accepted" or "InProgress")
                .ToList();
            var completedReviews = assignments
                .Where(item => item.AssignmentStatus == "Completed" && item.ReviewSubmittedAtUtc.HasValue)
                .ToList();
            var completionDays = completedReviews
                .Select(item => (item.ReviewSubmittedAtUtc!.Value - item.AssignedAtUtc).TotalDays)
                .Where(days => days >= 0)
                .ToList();

            return View("Index", new ReviewerDashboardViewModel
            {
                AsOfUtc = nowUtc,
                TotalInvitations = assignments.Count,
                PendingInvitations = assignments.Count(item => item.AssignmentStatus == "Invited"),
                AcceptedInvitations = assignments.Count(item =>
                    item.AssignmentStatus is "Accepted" or "InProgress" or "Completed"),
                ActiveReviews = activeReviews.Count,
                CompletedReviews = assignments.Count(item => item.AssignmentStatus == "Completed"),
                RevisionReviews = assignments.Count(item => item.AssignmentStatus == "RevisionReviewInProgress"),
                OverdueReviews = activeReviews.Count(item => item.DeadlineUtc < nowUtc),
                AverageCompletionDays = completionDays.Count == 0 ? null : completionDays.Average(),
                UpcomingDeadlines = activeReviews
                    .OrderBy(item => item.DeadlineUtc)
                    .Take(5)
                    .ToList(),
                RecentActivity = assignments
                    .OrderByDescending(item => item.ReviewSubmittedAtUtc ?? item.AssignedAtUtc)
                    .Take(5)
                    .ToList()
            });
        }
        catch (InvalidOperationException exception)
        {
            _logger.LogError("Reviewer dashboard data could not be loaded ({ExceptionType}).", exception.GetType().Name);
            ViewData["DataError"] = "Reviewer dashboard data is temporarily unavailable. Please try again later.";
            return View("Index", new ReviewerDashboardViewModel());
        }
    }

    [HttpGet]
    public async Task<IActionResult> History(int page = 1, CancellationToken cancellationToken = default)
    {
        ViewData["Title"] = "Review History";
        ViewData["Description"] = "Submitted review reports associated with your reviewer account.";
        var reviewerId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(reviewerId))
        {
            return Forbid();
        }

        page = Math.Clamp(page, 1, 1_000_000);
        try
        {
            var records = await _manuscripts.GetForReviewerAsync(reviewerId, new ReviewerAssignmentQuery
            {
                Status = "Completed",
                Page = page,
                PageSize = 20
            }, cancellationToken);
            return View("History", new ReviewerAssignmentsViewModel
            {
                Page = records,
                PageNumber = page
            });
        }
        catch (InvalidOperationException exception)
        {
            _logger.LogError("Reviewer history could not be loaded ({ExceptionType}).", exception.GetType().Name);
            ViewData["DataError"] = "Review history is temporarily unavailable. Please try again later.";
            return View("History", new ReviewerAssignmentsViewModel { PageNumber = page });
        }
    }

    [HttpGet]
    public IActionResult Notifications()
    {
        ViewData["Title"] = "Notifications";
        ViewData["Description"] = "Reviewer notifications and deadline updates.";
        return View("Notifications");
    }

    [HttpGet]
    public IActionResult Guidelines()
    {
        ViewData["Title"] = "Reviewer Guidelines";
        ViewData["Description"] = "Confidentiality and review resources for journal reviewers.";
        return View("Guidelines");
    }

    [HttpGet]
    public IActionResult Profile() =>
        RedirectToAction(
            "Profile",
            "Account",
            new { area = "Identity", workspace = JournalRoles.Reviewer });

    [HttpGet]
    public async Task<IActionResult> Assignments(
        string? status,
        int page = 1,
        CancellationToken cancellationToken = default)
    {
        ViewData["Title"] = "Review Assignments";
        ViewData["Description"] = "Invitations and review work assigned to your account.";
        var reviewerId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(reviewerId))
        {
            return Forbid();
        }

        var allowedStatus = status is "Invited" or "Accepted" or "InProgress" or "Declined" or "Completed"
            ? status
            : null;
        page = Math.Clamp(page, 1, 1_000_000);
        try
        {
            var records = await _manuscripts.GetForReviewerAsync(reviewerId, new ReviewerAssignmentQuery
            {
                Status = allowedStatus,
                Page = page,
                PageSize = 20
            }, cancellationToken);
            return View("Assignments", new ReviewerAssignmentsViewModel
            {
                Page = records,
                PageNumber = page
            });
        }
        catch (InvalidOperationException exception)
        {
            _logger.LogError("Reviewer assignments could not be loaded ({ExceptionType}).", exception.GetType().Name);
            ViewData["DataError"] = "Review assignments are temporarily unavailable. Please try again later.";
            return View("Assignments", new ReviewerAssignmentsViewModel { PageNumber = page });
        }
    }

    [HttpPost]
    public Task<IActionResult> AcceptInvitation(string id, CancellationToken cancellationToken) =>
        RespondToInvitation(id, true, cancellationToken);

    [HttpPost]
    public Task<IActionResult> DeclineInvitation(string id, CancellationToken cancellationToken) =>
        RespondToInvitation(id, false, cancellationToken);

    [HttpGet]
    public async Task<IActionResult> Review(string id, CancellationToken cancellationToken)
    {
        var details = await FindAssignmentAsync(id, cancellationToken);
        if (details.Result is not null)
        {
            return details.Result;
        }

        if (details.Assignment is null)
        {
            return NotFound();
        }

        if (details.Assignment.AssignmentStatus is not ("Accepted" or "InProgress" or "Completed"))
        {
            TempData["Error"] = "Accept the review invitation before opening the review form.";
            return RedirectToAction(nameof(Assignments));
        }

        ViewData["Title"] = "Peer Review";
        ViewData["Description"] = "Review the assigned manuscript and submit your confidential assessment.";
        return View("Review", ToReviewViewModel(details.Assignment));
    }

    [HttpPost]
    public async Task<IActionResult> Review(
        string id,
        ReviewerReviewFormModel model,
        CancellationToken cancellationToken)
    {
        var details = await FindAssignmentAsync(id, cancellationToken);
        if (details.Result is not null)
        {
            return details.Result;
        }

        if (details.Assignment is null)
        {
            return NotFound();
        }

        ViewData["Title"] = "Peer Review";
        ViewData["Description"] = "Review the assigned manuscript and submit your confidential assessment.";
        if (details.Assignment.AssignmentStatus is not ("Accepted" or "InProgress"))
        {
            TempData["Error"] = "This review is no longer open for editing.";
            return RedirectToAction(nameof(Assignments));
        }

        if (!ValidateReviewForm(model, submitting: true))
        {
            return View("Review", ToReviewViewModel(details.Assignment, model));
        }

        var reviewerId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(reviewerId))
        {
            return Forbid();
        }

        try
        {
            var saved = await _manuscripts.TrySubmitReviewAsync(
                id,
                reviewerId,
                new ManuscriptReviewerAssignment
                {
                    Recommendation = model.Recommendation,
                    Summary = model.Summary,
                    AuthorComments = model.AuthorComments,
                    ConfidentialComments = model.ConfidentialComments,
                    EvaluationCriteria = model.EvaluationCriteria,
                    Issues = model.Issues
                },
                _timeProvider.GetUtcNow().UtcDateTime,
                cancellationToken);
            if (!saved)
            {
                TempData["Error"] = "The review was not saved because this assignment changed. Refresh your assignments and try again.";
            }
            else
            {
                TempData["Success"] = "Your review has been submitted to the editorial team.";
            }

            return RedirectToAction(nameof(Assignments));
        }
        catch (ArgumentException)
        {
            ModelState.AddModelError(string.Empty, "Complete all required review fields before submitting.");
            return View("Review", ToReviewViewModel(details.Assignment, model));
        }
        catch (InvalidOperationException exception)
        {
            _logger.LogError("Reviewer report save failed ({ExceptionType}).", exception.GetType().Name);
            ModelState.AddModelError(string.Empty, "The review could not be saved. Please try again.");
            return View("Review", ToReviewViewModel(details.Assignment, model));
        }
    }

    [HttpPost]
    public async Task<IActionResult> SaveDraft(
        string id,
        ReviewerReviewFormModel model,
        CancellationToken cancellationToken)
    {
        var details = await FindAssignmentAsync(id, cancellationToken);
        if (details.Result is not null)
        {
            return details.Result;
        }

        if (details.Assignment is null)
        {
            return NotFound();
        }

        if (details.Assignment.AssignmentStatus is not ("Accepted" or "InProgress"))
        {
            return Conflict(new { message = "This review is no longer open for editing." });
        }

        if (!ValidateReviewForm(model, submitting: false))
        {
            return BadRequest(new { message = "Correct the invalid review fields before saving your draft." });
        }

        var reviewerId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(reviewerId))
        {
            return Forbid();
        }

        var savedAtUtc = _timeProvider.GetUtcNow().UtcDateTime;
        try
        {
            var saved = await _manuscripts.TrySaveReviewDraftAsync(
                id,
                reviewerId,
                new ReviewerReviewDraft
                {
                    Recommendation = model.Recommendation,
                    Summary = model.Summary,
                    AuthorComments = model.AuthorComments,
                    ConfidentialComments = model.ConfidentialComments,
                    EvaluationCriteria = model.EvaluationCriteria,
                    Issues = model.Issues
                },
                savedAtUtc,
                cancellationToken);
            return saved
                ? Ok(new { savedAtUtc })
                : Conflict(new { message = "This review changed before the draft could be saved. Refresh and try again." });
        }
        catch (ArgumentException)
        {
            return BadRequest(new { message = "The review draft contains invalid values." });
        }
        catch (InvalidOperationException exception)
        {
            _logger.LogError("Reviewer draft save failed ({ExceptionType}).", exception.GetType().Name);
            return Problem(
                "The review draft could not be saved. Please try again.",
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }

    [HttpGet]
    public async Task<IActionResult> DownloadManuscript(string id, CancellationToken cancellationToken)
    {
        var details = await FindAssignmentAsync(id, cancellationToken);
        if (details.Result is not null)
        {
            return details.Result;
        }

        if (details.Assignment is null ||
            details.Assignment.AssignmentStatus is not ("Accepted" or "InProgress" or "Completed"))
        {
            return NotFound();
        }

        try
        {
            var stream = await _fileStorage.OpenReadAsync(
                details.Assignment.ManuscriptFilePath,
                cancellationToken);
            if (stream is null)
            {
                return NotFound();
            }

            var contentType = Path.GetExtension(details.Assignment.ManuscriptFileName).ToLowerInvariant() switch
            {
                ".pdf" => "application/pdf",
                ".doc" => "application/msword",
                ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
                _ => "application/octet-stream"
            };
            return File(stream, contentType, details.Assignment.ManuscriptFileName);
        }
        catch (InvalidOperationException exception)
        {
            _logger.LogError("Reviewer manuscript download failed ({ExceptionType}).", exception.GetType().Name);
            return Problem("The manuscript file is temporarily unavailable.", statusCode: StatusCodes.Status503ServiceUnavailable);
        }
        catch (IOException exception)
        {
            _logger.LogError("Reviewer manuscript download failed ({ExceptionType}).", exception.GetType().Name);
            return Problem("The manuscript file is temporarily unavailable.", statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }

    private async Task<IActionResult> RespondToInvitation(
        string id,
        bool accept,
        CancellationToken cancellationToken)
    {
        var reviewerId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(reviewerId))
        {
            return Forbid();
        }

        try
        {
            var updated = await _manuscripts.TryRespondToReviewInvitationAsync(
                id,
                reviewerId,
                accept,
                _timeProvider.GetUtcNow().UtcDateTime,
                cancellationToken);
            TempData[updated ? "Success" : "Error"] = updated
                ? accept ? "Review invitation accepted." : "Review invitation declined."
                : "This invitation is no longer available to respond to.";
        }
        catch (InvalidOperationException exception)
        {
            _logger.LogError("Reviewer invitation response failed ({ExceptionType}).", exception.GetType().Name);
            TempData["Error"] = "Your response could not be saved. Please try again.";
        }

        return RedirectToAction(nameof(Assignments));
    }

    private async Task<(ReviewerAssignmentDetails? Assignment, IActionResult? Result)> FindAssignmentAsync(
        string id,
        CancellationToken cancellationToken)
    {
        var reviewerId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(reviewerId))
        {
            return (null, Forbid());
        }

        try
        {
            return (await _manuscripts.FindForReviewerAsync(id, reviewerId, cancellationToken), null);
        }
        catch (InvalidOperationException exception)
        {
            _logger.LogError("Reviewer assignment detail load failed ({ExceptionType}).", exception.GetType().Name);
            return (null, Problem("Review assignment data is temporarily unavailable.", statusCode: StatusCodes.Status503ServiceUnavailable));
        }
    }

    private async Task<IReadOnlyList<ReviewerAssignmentSummary>> LoadAllReviewerAssignmentsAsync(
        string reviewerId,
        CancellationToken cancellationToken)
    {
        const int pageSize = 100;
        var firstPage = await _manuscripts.GetForReviewerAsync(reviewerId, new ReviewerAssignmentQuery
        {
            Page = 1,
            PageSize = pageSize
        }, cancellationToken);
        var assignments = new List<ReviewerAssignmentSummary>(firstPage.Items);
        var totalPages = (int)Math.Ceiling(firstPage.TotalCount / (double)pageSize);
        for (var page = 2; page <= totalPages; page++)
        {
            var nextPage = await _manuscripts.GetForReviewerAsync(reviewerId, new ReviewerAssignmentQuery
            {
                Page = page,
                PageSize = pageSize
            }, cancellationToken);
            if (nextPage.Items.Count == 0)
            {
                break;
            }

            assignments.AddRange(nextPage.Items);
        }

        return assignments;
    }

    private static ReviewerReviewViewModel ToReviewViewModel(
        ReviewerAssignmentDetails assignment,
        ReviewerReviewFormModel? form = null) =>
        new()
        {
            SubmissionId = assignment.SubmissionId,
            ReferenceNumber = assignment.ReferenceNumber,
            Title = assignment.Title,
            Abstract = assignment.Abstract,
            ResearchArea = assignment.ResearchArea,
            ManuscriptFileName = assignment.ManuscriptFileName,
            AssignmentStatus = assignment.AssignmentStatus,
            DeadlineUtc = assignment.DeadlineUtc,
            Recommendation = assignment.Recommendation,
            Summary = assignment.Summary,
            AuthorComments = assignment.AuthorComments,
            ConfidentialComments = assignment.ConfidentialComments,
            ReviewVersions = assignment.ReviewVersions,
            EvaluationCriteria = assignment.EvaluationCriteria,
            Issues = assignment.Issues,
            Form = form ?? new ReviewerReviewFormModel
            {
                Recommendation = assignment.Draft?.Recommendation ?? assignment.Recommendation ?? "",
                Summary = assignment.Draft?.Summary ?? assignment.Summary ?? "",
                AuthorComments = assignment.Draft?.AuthorComments ?? assignment.AuthorComments ?? "",
                ConfidentialComments = assignment.Draft?.ConfidentialComments ?? assignment.ConfidentialComments,
                EvaluationCriteria = assignment.Draft?.EvaluationCriteria ??
                                     (assignment.EvaluationCriteria.Count > 0
                                         ? assignment.EvaluationCriteria.ToList()
                                         : ReviewerReviewScale.Criteria
                                             .Select(criterion => new ReviewerCriterionRating { Criterion = criterion })
                                             .ToList()),
                Issues = assignment.Draft?.Issues.ToList() ?? assignment.Issues.ToList()
            }
        };

    private bool ValidateReviewForm(ReviewerReviewFormModel model, bool submitting)
    {
        if (!string.IsNullOrWhiteSpace(model.Recommendation) &&
            !ReviewerReviewScale.Recommendations.Contains(model.Recommendation, StringComparer.Ordinal))
        {
            ModelState.AddModelError(nameof(model.Recommendation), "Select a valid recommendation.");
        }
        else if (submitting && string.IsNullOrWhiteSpace(model.Recommendation))
        {
            ModelState.AddModelError(nameof(model.Recommendation), "Select a recommendation before submitting.");
        }

        model.EvaluationCriteria ??= [];
        model.Issues ??= [];
        if (model.EvaluationCriteria.Count > ReviewerReviewScale.Criteria.Count)
        {
            ModelState.AddModelError(nameof(model.EvaluationCriteria), "The review contains too many evaluation criteria.");
        }

        var submittedCriteria = new HashSet<string>(StringComparer.Ordinal);
        foreach (var criterion in model.EvaluationCriteria)
        {
            if (!ReviewerReviewScale.Criteria.Contains(criterion.Criterion, StringComparer.Ordinal) ||
                !submittedCriteria.Add(criterion.Criterion))
            {
                ModelState.AddModelError(nameof(model.EvaluationCriteria), "The evaluation criteria are invalid.");
                break;
            }

            if (!string.IsNullOrWhiteSpace(criterion.Rating) &&
                !ReviewerReviewScale.Ratings.Contains(criterion.Rating, StringComparer.Ordinal))
            {
                ModelState.AddModelError(nameof(model.EvaluationCriteria), "Select a valid rating for each criterion.");
                break;
            }
        }

        if (submitting &&
            (model.EvaluationCriteria.Count != ReviewerReviewScale.Criteria.Count ||
             ReviewerReviewScale.Criteria.Any(name =>
                 !model.EvaluationCriteria.Any(item =>
                     item.Criterion == name &&
                     ReviewerReviewScale.Ratings.Contains(item.Rating, StringComparer.Ordinal)))))
        {
            ModelState.AddModelError(nameof(model.EvaluationCriteria), "Rate all evaluation criteria before submitting.");
        }

        if (model.Issues.Count > 20)
        {
            ModelState.AddModelError(nameof(model.Issues), "A review can include no more than 20 issue reports.");
        }

        foreach (var issue in model.Issues)
        {
            if ((!string.IsNullOrWhiteSpace(issue.Category) &&
                 !ReviewerReviewScale.IssueCategories.Contains(issue.Category, StringComparer.Ordinal)) ||
                (!string.IsNullOrWhiteSpace(issue.Severity) &&
                 !ReviewerReviewScale.IssueSeverities.Contains(issue.Severity, StringComparer.Ordinal)) ||
                issue.PageOrSection.Length > 160 ||
                issue.Location.Length > 240 ||
                issue.Description.Length > 2000 ||
                issue.Explanation.Length > 3000 ||
                issue.SuggestedCorrection.Length > 2000)
            {
                ModelState.AddModelError(nameof(model.Issues), "One or more issue reports contain invalid values.");
                break;
            }

            if (submitting &&
                (string.IsNullOrWhiteSpace(issue.Category) ||
                 string.IsNullOrWhiteSpace(issue.Severity) ||
                 string.IsNullOrWhiteSpace(issue.Description)))
            {
                ModelState.AddModelError(nameof(model.Issues), "Complete or remove each issue report before submitting.");
                break;
            }
        }

        if (submitting)
        {
            if (string.IsNullOrWhiteSpace(model.Summary) || model.Summary.Trim().Length < 100)
            {
                ModelState.AddModelError(nameof(model.Summary), "Provide an editorial summary of at least 100 characters.");
            }

            if (string.IsNullOrWhiteSpace(model.AuthorComments) || model.AuthorComments.Trim().Length < 100)
            {
                ModelState.AddModelError(nameof(model.AuthorComments), "Provide constructive comments of at least 100 characters.");
            }
        }

        return ModelState.IsValid;
    }
}
