using System.Security.Claims;
using Journal.Core;
using Journal.Core.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Journal.Web.Models;

namespace Journal.Web.Areas.Editor.Controllers;

[Area("Editor")]
[Authorize(Roles = JournalRoles.Editor)]
public sealed class DashboardController : Controller
{
    private readonly IManuscriptRepository _manuscripts;
    private readonly IAuthenticationRepository? _authentication;
    private readonly IPrivateFileStorage _fileStorage;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<DashboardController> _logger;

    public DashboardController(
        IManuscriptRepository manuscripts,
        IPrivateFileStorage fileStorage,
        TimeProvider timeProvider,
        ILogger<DashboardController> logger,
        IAuthenticationRepository? authentication = null)
    {
        _manuscripts = manuscripts;
        _authentication = authentication;
        _fileStorage = fileStorage;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        ViewData["Title"] = "Editorial Dashboard";
        ViewData["ActiveEditorItem"] = "Overview";
        try
        {
            var counts = await _manuscripts.GetCountsAsync(cancellationToken: cancellationToken);
            var recent = await _manuscripts.GetRecentForEditorialAsync(5, cancellationToken);
            return View("Index", new EditorDashboardViewModel
            {
                Counts = counts,
                RecentSubmissions = recent.Select(ToSummary).ToList()
            });
        }
        catch (InvalidOperationException exception)
        {
            _logger.LogError("Editorial dashboard data load failed ({ExceptionType}).", exception.GetType().Name);
            ViewData["DataError"] = "Editorial workflow data is temporarily unavailable. Please try again later.";
            return View("Index", new EditorDashboardViewModel());
        }
    }
    public IActionResult Analytics() => Page("Editorial Analytics", "Editorial Analytics", "Analytics");
    public async Task<IActionResult> Manuscripts(
        string? search,
        string? status,
        string? articleType,
        int page = 1,
        CancellationToken cancellationToken = default)
    {
        ViewData["Title"] = "All Manuscripts";
        ViewData["ActiveEditorItem"] = "All Manuscripts";
        page = Math.Clamp(page, 1, 1_000_000);
        try
        {
            var records = await _manuscripts.GetForEditorialAsync(new ManuscriptSubmissionQuery
            {
                Search = search,
                Status = status,
                ArticleType = articleType,
                Page = page,
                PageSize = 20
            }, cancellationToken);
            return View("Manuscripts", new EditorManuscriptsViewModel
            {
                Page = records,
                Search = search,
                Status = status,
                ArticleType = articleType,
                PageNumber = page
            });
        }
        catch (InvalidOperationException exception)
        {
            _logger.LogError("Editorial manuscript list load failed ({ExceptionType}).", exception.GetType().Name);
            ViewData["DataError"] = "Manuscript records could not be loaded. Please try again later.";
            return View("Manuscripts", new EditorManuscriptsViewModel
            {
                Search = search,
                Status = status,
                ArticleType = articleType,
                PageNumber = page
            });
        }
    }

    public IActionResult NewSubmissions() => RedirectToAction(nameof(Manuscripts), new { status = "Submitted" });

    [HttpGet]
    public async Task<IActionResult> InitialScreening(string? id, CancellationToken cancellationToken)
    {
        ViewData["Title"] = "Initial Screening";
        ViewData["ActiveEditorItem"] = "Initial Screening";
        if (string.IsNullOrWhiteSpace(id))
        {
            return RedirectToAction(nameof(Manuscripts), new { status = "Submitted" });
        }

        try
        {
            var record = await _manuscripts.FindByIdAsync(id, cancellationToken);
            if (record is null || record.IsDemo)
            {
                return NotFound();
            }

            return View("InitialScreening", ToScreeningViewModel(record));
        }
        catch (InvalidOperationException exception)
        {
            _logger.LogError("Initial screening record load failed ({ExceptionType}).", exception.GetType().Name);
            return Problem("The manuscript record is temporarily unavailable.", statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }

    [HttpPost]
    public async Task<IActionResult> ScreeningDecision(
        string id,
        ScreeningDecisionModel model,
        CancellationToken cancellationToken)
    {
        ViewData["Title"] = "Initial Screening";
        ViewData["ActiveEditorItem"] = "Initial Screening";
        ManuscriptSubmission? record;
        try
        {
            record = await _manuscripts.FindByIdAsync(id, cancellationToken);
        }
        catch (InvalidOperationException exception)
        {
            _logger.LogError("Screening decision record load failed ({ExceptionType}).", exception.GetType().Name);
            return Problem("The manuscript record is temporarily unavailable.", statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        if (record is null || record.IsDemo)
        {
            return NotFound();
        }
        if (record.Status is not ("Submitted" or "Initial Screening"))
        {
            TempData["Error"] = "This manuscript is no longer awaiting initial screening.";
            return RedirectToAction(nameof(Manuscripts));
        }

        var transition = model.Decision switch
        {
            "proceed" => ("Under Review", "Screening completed", false),
            "return" => ("Returned to Author", "Returned to author", true),
            "reject" => ("Rejected", "Rejected at screening", true),
            _ => ("", "", false)
        };
        if (string.IsNullOrEmpty(transition.Item1))
        {
            ModelState.AddModelError(nameof(model.Decision), "Choose a valid screening outcome.");
        }

        if (transition.Item3 && string.IsNullOrWhiteSpace(model.AuthorMessage))
        {
            ModelState.AddModelError(nameof(model.AuthorMessage), "Add a clear message for the author for this outcome.");
        }

        if (!ModelState.IsValid)
        {
            return View("InitialScreening", ToScreeningViewModel(record, model));
        }

        try
        {
            var actorId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(actorId))
            {
                return Forbid();
            }

            var now = _timeProvider.GetUtcNow().UtcDateTime;
            var updated = await _manuscripts.TryCompleteScreeningAsync(
                record.Id,
                record.Status,
                transition.Item1,
                new ManuscriptWorkflowEvent
                {
                    ActorUserId = actorId,
                    ActorRole = JournalRoles.Editor,
                    Action = transition.Item2,
                    InternalNote = model.InternalNote?.Trim(),
                    AuthorMessage = model.AuthorMessage?.Trim(),
                    CreatedAtUtc = now
                },
                cancellationToken);
            if (!updated)
            {
                TempData["Error"] = "This manuscript has changed or is no longer awaiting screening. Refresh the list before trying again.";
            }
            else
            {
                TempData["Success"] = "The screening outcome was saved.";
            }

            return RedirectToAction(nameof(Manuscripts));
        }
        catch (InvalidOperationException exception)
        {
            _logger.LogError("Screening decision save failed ({ExceptionType}).", exception.GetType().Name);
            ModelState.AddModelError(string.Empty, "The screening outcome could not be saved. Please try again.");
            return View("InitialScreening", ToScreeningViewModel(record, model));
        }
    }

    [HttpGet]
    public async Task<IActionResult> DownloadManuscript(string id, CancellationToken cancellationToken)
    {
        try
        {
            var submission = await _manuscripts.FindByIdAsync(id, cancellationToken);
            if (submission is null || submission.IsDemo)
            {
                return NotFound();
            }

            var stream = await _fileStorage.OpenReadAsync(submission.ManuscriptFilePath, cancellationToken);
            if (stream is null)
            {
                return NotFound();
            }

            return File(stream, Path.GetExtension(submission.ManuscriptFileName).ToLowerInvariant() switch
            {
                ".pdf" => "application/pdf",
                ".doc" => "application/msword",
                ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
                _ => "application/octet-stream"
            }, submission.ManuscriptFileName);
        }
        catch (InvalidOperationException exception)
        {
            _logger.LogError("Editorial manuscript download failed ({ExceptionType}).", exception.GetType().Name);
            return Problem("The manuscript file is temporarily unavailable.", statusCode: StatusCodes.Status503ServiceUnavailable);
        }
        catch (IOException exception)
        {
            _logger.LogError("Editorial manuscript download failed ({ExceptionType}).", exception.GetType().Name);
            return Problem("The manuscript file is temporarily unavailable.", statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }
    public IActionResult UnderReview() => Page("Manuscripts Under Review", "Manuscripts Under Review", "UnderReview");
    public IActionResult RevisionRequired() => Page("Revision Required", "Revision Required", "Revisions");

    [ActionName("Accepted")]
    public IActionResult AcceptedManuscripts()
    {
        ViewData["OutcomeType"] = "Accepted";
        return Page("Accepted Manuscripts", "Accepted Manuscripts", "Outcomes");
    }

    public IActionResult Rejected()
    {
        ViewData["OutcomeType"] = "Rejected";
        return Page("Rejected Manuscripts", "Rejected Manuscripts", "Outcomes");
    }

    public IActionResult Withdrawn() => Page("Withdrawn Manuscripts", "Withdrawn Manuscripts", "Withdrawn");

    [HttpGet]
    public async Task<IActionResult> ReviewerAssignments(CancellationToken cancellationToken)
    {
        ViewData["Title"] = "Reviewer Assignments";
        ViewData["ActiveEditorItem"] = "Reviewer Assignments";
        try
        {
            var manuscripts = await _manuscripts.GetForEditorialAsync(new ManuscriptSubmissionQuery
            {
                Status = "Under Review",
                Page = 1,
                PageSize = 100
            }, cancellationToken);
            return View("ReviewerAssignments", new EditorReviewerAssignmentsViewModel
            {
                EligibleSubmissions = manuscripts.Items
                    .Where(item => !item.IsDemo)
                    .ToList()
            });
        }
        catch (InvalidOperationException exception)
        {
            _logger.LogError("Reviewer assignment page load failed ({ExceptionType}).", exception.GetType().Name);
            ViewData["DataError"] = "Reviewer assignment data is temporarily unavailable.";
            return View("ReviewerAssignments", new EditorReviewerAssignmentsViewModel());
        }
    }

    [HttpPost]
    public async Task<IActionResult> AssignReviewer(
        AssignReviewerModel model,
        CancellationToken cancellationToken)
    {
        ViewData["Title"] = "Reviewer Assignments";
        ViewData["ActiveEditorItem"] = "Reviewer Assignments";
        if (!ModelState.IsValid)
        {
            return await ReviewerAssignmentsWithModelAsync(model, cancellationToken);
        }

        var editorId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(editorId))
        {
            return Forbid();
        }

        AuthUser? reviewer;
        ManuscriptSubmission? manuscript;
        try
        {
            var normalizedEmail = model.ReviewerEmail.Trim().ToUpperInvariant();
            if (_authentication is null)
            {
                return Problem("Reviewer account lookup is not configured.", statusCode: StatusCodes.Status503ServiceUnavailable);
            }

            reviewer = await _authentication.FindUserByEmailAsync(normalizedEmail, cancellationToken);
            manuscript = await _manuscripts.FindByIdAsync(model.SubmissionId, cancellationToken);
        }
        catch (InvalidOperationException exception)
        {
            _logger.LogError("Reviewer assignment validation failed ({ExceptionType}).", exception.GetType().Name);
            ModelState.AddModelError(string.Empty, "Reviewer assignment could not be validated. Please try again.");
            return await ReviewerAssignmentsWithModelAsync(model, cancellationToken);
        }

        if (reviewer is null ||
            !JournalRoles.GetAssignedRoles(reviewer).Contains(JournalRoles.Reviewer, StringComparer.Ordinal) ||
            reviewer.Status != AccountStatuses.Active ||
            !reviewer.EmailVerified)
        {
            ModelState.AddModelError(nameof(model.ReviewerEmail), "Use an active, verified reviewer account.");
        }

        if (manuscript is null || manuscript.IsDemo || manuscript.Status != "Under Review")
        {
            ModelState.AddModelError(nameof(model.SubmissionId), "Choose a genuine manuscript currently under review.");
        }
        else if (reviewer is not null &&
                 (reviewer.Id == manuscript.OwnerUserId || reviewer.Id == editorId))
        {
            ModelState.AddModelError(nameof(model.ReviewerEmail), "A manuscript author or its handling editor cannot review that submission.");
        }

        var now = _timeProvider.GetUtcNow().UtcDateTime;
        if (model.Deadline!.Value.Date < now.Date)
        {
            ModelState.AddModelError(nameof(model.Deadline), "The review deadline must be today or later.");
        }

        if (!ModelState.IsValid || reviewer is null || manuscript is null)
        {
            return await ReviewerAssignmentsWithModelAsync(model, cancellationToken);
        }

        try
        {
            var deadlineUtc = DateTime.SpecifyKind(
                model.Deadline.Value.Date.AddDays(1).AddTicks(-1),
                DateTimeKind.Utc);
            var assigned = await _manuscripts.TryAssignReviewerAsync(
                manuscript.Id,
                reviewer.Id,
                editorId,
                $"{reviewer.FirstName} {reviewer.LastName}".Trim(),
                reviewer.Email,
                model.AnonymizationConfirmed,
                deadlineUtc,
                now,
                cancellationToken);
            if (!assigned)
            {
                TempData["Error"] = "The assignment was not saved. The manuscript may have changed, already be assigned to this reviewer, or no longer be under review.";
            }
            else
            {
                TempData["Success"] = "Reviewer assignment saved. Notification delivery is not configured; please notify the reviewer through an approved channel.";
            }

            return RedirectToAction(nameof(ReviewerAssignments));
        }
        catch (ArgumentException)
        {
            ModelState.AddModelError(nameof(model.AnonymizationConfirmed), "Confirm that the manuscript is anonymized before assigning a reviewer.");
            return await ReviewerAssignmentsWithModelAsync(model, cancellationToken);
        }
        catch (InvalidOperationException exception)
        {
            _logger.LogError("Reviewer assignment save failed ({ExceptionType}).", exception.GetType().Name);
            ModelState.AddModelError(string.Empty, "The reviewer assignment could not be saved. Please try again.");
            return await ReviewerAssignmentsWithModelAsync(model, cancellationToken);
        }
    }

    [HttpGet]
    public async Task<IActionResult> ReviewReports(string id, CancellationToken cancellationToken)
    {
        ViewData["Title"] = "Review Reports";
        ViewData["ActiveEditorItem"] = "Reviewer Assignments";
        ManuscriptSubmission? manuscript;
        try
        {
            manuscript = await _manuscripts.FindByIdAsync(id, cancellationToken);
        }
        catch (InvalidOperationException exception)
        {
            _logger.LogError("Review report load failed ({ExceptionType}).", exception.GetType().Name);
            return Problem("Review reports are temporarily unavailable.", statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        if (manuscript is null || manuscript.IsDemo)
        {
            return NotFound();
        }

        return View("ReviewReports", ToReviewReportsViewModel(manuscript));
    }

    [HttpPost]
    public async Task<IActionResult> EditorialDecision(
        string id,
        EditorialDecisionFormModel model,
        CancellationToken cancellationToken)
    {
        ViewData["Title"] = "Review Reports";
        ViewData["ActiveEditorItem"] = "Reviewer Assignments";
        ManuscriptSubmission? manuscript;
        try
        {
            manuscript = await _manuscripts.FindByIdAsync(id, cancellationToken);
        }
        catch (InvalidOperationException exception)
        {
            _logger.LogError("Editorial decision record load failed ({ExceptionType}).", exception.GetType().Name);
            return Problem("The manuscript record is temporarily unavailable.", statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        if (manuscript is null || manuscript.IsDemo)
        {
            return NotFound();
        }

        var viewModel = ToReviewReportsViewModel(manuscript, model);
        if (!viewModel.CanDecide)
        {
            TempData["Error"] = "A decision requires at least one completed review and no outstanding reviewer invitations.";
            return RedirectToAction(nameof(ReviewReports), new { id });
        }

        if (model.Decision is not ("minor-revision" or "major-revision" or "accept" or "reject"))
        {
            ModelState.AddModelError(nameof(model.Decision), "Choose a valid editorial decision.");
        }

        if (!ModelState.IsValid)
        {
            return View("ReviewReports", viewModel);
        }

        var editorId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(editorId))
        {
            return Forbid();
        }

        try
        {
            var updated = await _manuscripts.TryCompleteEditorialDecisionAsync(
                manuscript.Id,
                editorId,
                new EditorialDecisionSubmission
                {
                    Decision = model.Decision,
                    InternalNote = model.InternalNote,
                    AuthorMessage = model.AuthorMessage
                },
                _timeProvider.GetUtcNow().UtcDateTime,
                cancellationToken);
            if (!updated)
            {
                TempData["Error"] = "The decision was not saved because the manuscript or its review state has changed.";
            }
            else
            {
                TempData["Success"] = "The editorial decision was saved and the author-facing message is available in the manuscript record.";
            }

            return RedirectToAction(nameof(ReviewReports), new { id });
        }
        catch (ArgumentException)
        {
            ModelState.AddModelError(string.Empty, "Complete the decision and author message before saving.");
            return View("ReviewReports", viewModel);
        }
        catch (InvalidOperationException exception)
        {
            _logger.LogError("Editorial decision save failed ({ExceptionType}).", exception.GetType().Name);
            ModelState.AddModelError(string.Empty, "The editorial decision could not be saved. Please try again.");
            return View("ReviewReports", viewModel);
        }
    }
    public IActionResult ReviewerDatabase() => Page("Reviewer Database", "Reviewer Database", "Reviewers");
    public IActionResult PendingReviews() => Reviews("Pending Reviews");
    public IActionResult CompletedReviews() => Reviews("Completed Reviews");
    public IActionResult OverdueReviews() => Reviews("Overdue Reviews");
    public IActionResult DecisionPending() => Page("Decision Pending", "Decision Pending", "Decisions");
    public IActionResult DecisionHistory() => Page("Decision History", "Decision History", "DecisionHistory");
    public IActionResult RevisionEvaluation() => Page("Revision Evaluation", "Revision Evaluation", "RevisionEvaluation");
    public IActionResult PublicationQueue() => Page("Publication Queue", "Publication Queue", "PublicationQueue");
    public IActionResult ProductionReview() => Page("Production Review", "Production Review", "ProductionReview");
    public IActionResult PublishedArticles() => Page("Published Articles", "Published Articles", "PublishedArticles");
    public IActionResult IssuesAndVolumes() => Page("Issues & Volumes", "Issues & Volumes", "Issues");
    public IActionResult AuthorMessages() => Messages("Author Messages");
    public IActionResult ReviewerMessages() => Messages("Reviewer Messages");
    public IActionResult Announcements() => Page("Editorial Announcements", "Editorial Announcements", "Announcements");
    public IActionResult Notifications() => Page("Notifications", "Notifications", "Notifications");
    public IActionResult EditorialReports() => Page("Editorial Reports", "Editorial Reports", "Reports");
    public IActionResult ReportPreview() => Page("Editorial Report Preview", "Editorial Reports", "ReportPreview");
    public IActionResult MyProfile() =>
        RedirectToAction(
            "Profile",
            "Account",
            new { area = "Identity", workspace = JournalRoles.Editor });
    public IActionResult Preferences() => Page("Editor Preferences", "Preferences", "Preferences");
    public IActionResult Help() => Page("Help & Support", "Help & Support", "Help");

    public IActionResult ManuscriptDetails(string id = "SAMPLE-JLHR-024")
    {
        ViewData["RecordId"] = id;
        return Page("Manuscript Editorial Record", "All Manuscripts", "ManuscriptDetails");
    }

    public IActionResult ReviewerDetails(string id = "REV-042")
    {
        ViewData["RecordId"] = id;
        return Page("Reviewer Profile", "Reviewer Database", "ReviewerDetails");
    }

    public IActionResult DecisionDetails(string id = "SAMPLE-JLHR-021")
    {
        ViewData["RecordId"] = id;
        return Page("Editorial Decision", "Decision Pending", "DecisionDetails");
    }

    public IActionResult IssueDetails(string id = "VOL-04-ISS-01")
    {
        ViewData["RecordId"] = id;
        return Page("Issue Details", "Issues & Volumes", "IssueDetails");
    }

    public IActionResult ArticleDetails(string id = "SAMPLE-JLHR-008")
    {
        ViewData["RecordId"] = id;
        return Page("Published Article", "Published Articles", "ArticleDetails");
    }

    public IActionResult ProductionDetails(string id = "SAMPLE-JLHR-011")
    {
        ViewData["RecordId"] = id;
        return Page("Production Record", "Publication Queue", "ProductionDetails");
    }

    private IActionResult Reviews(string title)
    {
        ViewData["ReviewView"] = title;
        return Page(title, title, "Reviews");
    }

    private IActionResult Messages(string title)
    {
        ViewData["MessageAudience"] = title == "Author Messages" ? "Authors" : "Reviewers";
        return Page(title, title, "Messages");
    }

    private IActionResult Page(string title, string activeItem, string viewName)
    {
        ViewData["Title"] = title;
        ViewData["ActiveEditorItem"] = activeItem;
        return View(viewName);
    }

    private async Task<IActionResult> ReviewerAssignmentsWithModelAsync(
        AssignReviewerModel model,
        CancellationToken cancellationToken)
    {
        try
        {
            var manuscripts = await _manuscripts.GetForEditorialAsync(new ManuscriptSubmissionQuery
            {
                Status = "Under Review",
                Page = 1,
                PageSize = 100
            }, cancellationToken);
            return View("ReviewerAssignments", new EditorReviewerAssignmentsViewModel
            {
                EligibleSubmissions = manuscripts.Items.Where(item => !item.IsDemo).ToList(),
                Form = model
            });
        }
        catch (InvalidOperationException exception)
        {
            _logger.LogError("Reviewer assignment form reload failed ({ExceptionType}).", exception.GetType().Name);
            ViewData["DataError"] = "Reviewer assignment data is temporarily unavailable.";
            return View("ReviewerAssignments", new EditorReviewerAssignmentsViewModel { Form = model });
        }
    }

    private static EditorScreeningViewModel ToScreeningViewModel(
        ManuscriptSubmission submission,
        ScreeningDecisionModel? decision = null) =>
        new()
        {
            Id = submission.Id,
            ReferenceNumber = submission.ReferenceNumber,
            Title = submission.Title,
            Abstract = submission.Abstract,
            ArticleType = submission.ArticleType,
            ResearchArea = submission.ResearchArea,
            CorrespondingAuthorName = submission.CorrespondingAuthorName,
            CorrespondingAuthorEmail = submission.CorrespondingAuthorEmail,
            ManuscriptFileName = submission.ManuscriptFileName,
            Status = submission.Status,
            SubmittedAtUtc = submission.SubmittedAtUtc,
            Decision = decision?.Decision,
            InternalNote = decision?.InternalNote,
            AuthorMessage = decision?.AuthorMessage
        };

    private static ManuscriptSubmissionSummary ToSummary(ManuscriptSubmission submission) =>
        new()
        {
            Id = submission.Id,
            ReferenceNumber = submission.ReferenceNumber,
            Title = submission.Title,
            Abstract = submission.Abstract,
            ArticleType = submission.ArticleType,
            ResearchArea = submission.ResearchArea,
            CorrespondingAuthorName = submission.CorrespondingAuthorName,
            CorrespondingAuthorEmail = submission.CorrespondingAuthorEmail,
            Status = submission.Status,
            ManuscriptFileName = submission.ManuscriptFileName,
            SubmittedAtUtc = submission.SubmittedAtUtc,
            LastUpdatedAtUtc = submission.LastUpdatedAtUtc,
            IsDemo = submission.IsDemo,
            LatestAuthorMessage = submission.LatestAuthorMessage
        };

    private static EditorReviewReportsViewModel ToReviewReportsViewModel(
        ManuscriptSubmission submission,
        EditorialDecisionFormModel? form = null) =>
        new()
        {
            SubmissionId = submission.Id,
            ReferenceNumber = submission.ReferenceNumber,
            Title = submission.Title,
            Status = submission.Status,
            Reports = submission.ReviewerAssignments
                .OrderBy(item => item.AssignedAtUtc)
                .Select(item => new EditorReviewerReportViewModel
                {
                    ReviewerName = item.ReviewerDisplayName,
                    Status = item.Status,
                    DeadlineUtc = item.DeadlineUtc,
                    SubmittedAtUtc = item.ReviewSubmittedAtUtc,
                    Recommendation = item.Recommendation,
                    Summary = item.Summary,
                    AuthorComments = item.AuthorComments,
                    ConfidentialComments = item.ConfidentialComments,
                    EvaluationCriteria = item.EvaluationCriteria,
                    Issues = item.Issues
                })
                .ToList(),
            Form = form ?? new EditorialDecisionFormModel()
        };
}
