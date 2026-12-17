using System.Security.Claims;
using Journal.Core;
using Journal.Core.Authentication;
using Journal.Web.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Journal.Web.Models;

namespace Journal.Web.Areas.Author.Controllers;

[Area("Author")]
[Authorize(Roles = JournalRoles.Author)]
public sealed class DashboardController : Controller
{
    private const long MaximumManuscriptBytes = 20 * 1024 * 1024;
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

    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        SetPage("Dashboard", "Dashboard");
        var authorId = CurrentUserId();
        try
        {
            var counts = await _manuscripts.GetCountsAsync(authorId, cancellationToken);
            var recent = await _manuscripts.GetForAuthorAsync(
                authorId, new ManuscriptSubmissionQuery { Page = 1, PageSize = 5 }, cancellationToken);
            return View("Index", new AuthorDashboardViewModel
            {
                Counts = counts,
                RecentSubmissions = recent.Items
            });
        }
        catch (InvalidOperationException exception)
        {
            _logger.LogError("Author dashboard data load failed ({ExceptionType}).", exception.GetType().Name);
            ViewData["DataError"] = "Your manuscript data is temporarily unavailable. Please try again later.";
            return View("Index", new AuthorDashboardViewModel());
        }
    }

    public async Task<IActionResult> Manuscripts(
        string? search,
        string? status,
        string? articleType,
        int page = 1,
        CancellationToken cancellationToken = default)
    {
        SetPage("My Manuscripts", "My Manuscripts");
        var authorId = CurrentUserId();
        page = Math.Clamp(page, 1, 1_000_000);
        var query = new ManuscriptSubmissionQuery
        {
            Search = search,
            Status = status,
            ArticleType = articleType,
            Page = page,
            PageSize = 10
        };
        try
        {
            var records = await _manuscripts.GetForAuthorAsync(authorId, query, cancellationToken);
            var counts = await _manuscripts.GetCountsAsync(authorId, cancellationToken);
            return View("Manuscripts", new AuthorManuscriptsViewModel
            {
                Page = records,
                Counts = counts,
                Search = search,
                Status = status,
                ArticleType = articleType,
                PageNumber = page
            });
        }
        catch (InvalidOperationException exception)
        {
            _logger.LogError("Author manuscript list load failed ({ExceptionType}).", exception.GetType().Name);
            ViewData["DataError"] = "Your manuscript records could not be loaded. Please try again later.";
            return View("Manuscripts", new AuthorManuscriptsViewModel
            {
                Search = search,
                Status = status,
                ArticleType = articleType,
                PageNumber = page
            });
        }
    }

    [HttpGet]
    public IActionResult SubmitManuscript()
    {
        SetPage("Submit Manuscript", "Submit Manuscript");
        ViewData["AccountName"] = User.Identity?.Name ?? "";
        ViewData["AccountEmail"] = User.FindFirstValue(ClaimTypes.Email) ?? "";
        return View("SubmitManuscript", new ManuscriptSubmissionFormModel());
    }

    [HttpPost]
    [RequestSizeLimit(MaximumManuscriptBytes + 1024 * 1024)]
    public async Task<IActionResult> SubmitManuscript(
        ManuscriptSubmissionFormModel model,
        CancellationToken cancellationToken)
    {
        SetPage("Submit Manuscript", "Submit Manuscript");
        ViewData["AccountName"] = User.Identity?.Name ?? "";
        ViewData["AccountEmail"] = User.FindFirstValue(ClaimTypes.Email) ?? "";
        if (!ModelState.IsValid)
        {
            return View("SubmitManuscript", model);
        }

        var file = model.ManuscriptFile!;
        if (file.Length is <= 0 or > MaximumManuscriptBytes)
        {
            ModelState.AddModelError(nameof(model.ManuscriptFile), "The manuscript file must be smaller than 20 MB.");
            return View("SubmitManuscript", model);
        }

        var extension = Path.GetExtension(Path.GetFileName(file.FileName)).ToLowerInvariant();
        if (extension is not (".pdf" or ".doc" or ".docx") ||
            !await DocumentFileSignatureValidator.IsSupportedDocumentAsync(file, cancellationToken))
        {
            ModelState.AddModelError(nameof(model.ManuscriptFile), "Upload a valid PDF, DOC, or DOCX manuscript.");
            return View("SubmitManuscript", model);
        }

        string? storageKey = null;
        try
        {
            await using (var stream = file.OpenReadStream())
            {
                storageKey = await _fileStorage.SaveAsync(stream, extension, cancellationToken);
            }

            var now = _timeProvider.GetUtcNow().UtcDateTime;
            var authorId = CurrentUserId();
            var email = User.FindFirstValue(ClaimTypes.Email) ?? "";
            var authorName = User.Identity?.Name ?? "";
            var submission = new ManuscriptSubmission
            {
                ReferenceNumber = $"JLHR-{now:yyyy}-{Guid.NewGuid():N}"[..18].ToUpperInvariant(),
                OwnerUserId = authorId,
                Title = model.Title.Trim(),
                Abstract = model.Abstract.Trim(),
                Keywords = model.Keywords.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Take(20)
                    .ToArray(),
                ArticleType = model.ArticleType.Trim(),
                ResearchArea = model.ResearchArea.Trim(),
                CorrespondingAuthorName = authorName,
                CorrespondingAuthorEmail = email,
                CoAuthors = model.CoAuthors?.Trim(),
                FundingInformation = model.FundingInformation?.Trim(),
                ManuscriptFileName = Path.GetFileName(file.FileName),
                ManuscriptFilePath = storageKey,
                Status = "Submitted",
                SubmittedAtUtc = now,
                LastUpdatedAtUtc = now,
                IsDemo = false,
                WorkflowHistory =
                [
                    new ManuscriptWorkflowEvent
                    {
                        ActorUserId = authorId,
                        ActorRole = JournalRoles.Author,
                        Action = "Submitted",
                        CreatedAtUtc = now
                    }
                ]
            };
            await _manuscripts.CreateAsync(submission, cancellationToken);
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            if (storageKey is not null)
            {
                await _fileStorage.DeleteAsync(storageKey, cancellationToken);
            }

            _logger.LogError("Manuscript submission failed ({ExceptionType}).", exception.GetType().Name);
            ModelState.AddModelError(string.Empty, "We couldn't save your manuscript. Please try again later.");
            return View("SubmitManuscript", model);
        }

        TempData["Success"] = "Your manuscript was submitted successfully.";
        return RedirectToAction(nameof(Manuscripts));
    }

    [HttpGet]
    public async Task<IActionResult> DownloadManuscript(string id, CancellationToken cancellationToken)
    {
        try
        {
            var submission = await _manuscripts.FindByIdAsync(id, cancellationToken);
            if (submission is null || submission.OwnerUserId != CurrentUserId())
            {
                return NotFound();
            }

            var stream = await _fileStorage.OpenReadAsync(submission.ManuscriptFilePath, cancellationToken);
            if (stream is null)
            {
                return NotFound();
            }

            return File(stream, ContentTypeFor(submission.ManuscriptFileName), submission.ManuscriptFileName);
        }
        catch (InvalidOperationException exception)
        {
            _logger.LogError("Author manuscript download failed ({ExceptionType}).", exception.GetType().Name);
            return Problem("The manuscript file is temporarily unavailable.", statusCode: StatusCodes.Status503ServiceUnavailable);
        }
        catch (IOException exception)
        {
            _logger.LogError("Author manuscript download failed ({ExceptionType}).", exception.GetType().Name);
            return Problem("The manuscript file is temporarily unavailable.", statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }

    public IActionResult SavedArticles()
    {
        return Page("Saved Articles", "Saved Articles", "SavedArticles");
    }

    public IActionResult ReadingHistory()
    {
        return Page("Reading History", "Reading History", "ReadingHistory");
    }

    public IActionResult ReviewInvitations()
    {
        return Page("Review Invitations", "Review Invitations", "ReviewInvitations");
    }

    public IActionResult ReviewInvitation()
    {
        return Page("Review Invitation", "Review Invitations", "ReviewInvitation");
    }

    public IActionResult MyReviews()
    {
        return Page("My Reviews", "My Reviews", "MyReviews");
    }

    public IActionResult ReviewDetails()
    {
        return Page("Review Manuscript", "My Reviews", "ReviewDetails");
    }

    public IActionResult Notifications()
    {
        return Page("Notifications", "Notifications", "Notifications");
    }

    public IActionResult Messages()
    {
        return Page("Messages", "Messages", "Messages");
    }

    public IActionResult Profile()
    {
        return RedirectToAction(
            "Profile",
            "Account",
            new { area = "Identity", workspace = JournalRoles.Author });
    }

    public IActionResult AcademicInformation()
    {
        return Page("Academic Information", "Academic Information", "AcademicInformation");
    }

    public IActionResult Settings()
    {
        return Page("Settings", "Settings", "Settings");
    }

    public IActionResult Help()
    {
        return Page("Help & Support", "Help & Support", "Help");
    }

    private string CurrentUserId() =>
        User.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? throw new InvalidOperationException("The authenticated author identity is missing.");

    private void SetPage(string title, string activeItem)
    {
        ViewData["Title"] = title;
        ViewData["ActiveDashboardItem"] = activeItem;
    }

    private IActionResult Page(string title, string activeItem, string viewName)
    {
        SetPage(title, activeItem);
        return View(viewName);
    }

    private static string ContentTypeFor(string fileName) =>
        Path.GetExtension(fileName).ToLowerInvariant() switch
        {
            ".pdf" => "application/pdf",
            ".doc" => "application/msword",
            ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            _ => "application/octet-stream"
        };
}
