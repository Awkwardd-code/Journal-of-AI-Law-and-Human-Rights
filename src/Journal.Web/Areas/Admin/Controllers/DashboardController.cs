using Journal.Core;
using Journal.Core.Authentication;
using Journal.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Journal.Web.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Roles = JournalRoles.Administrator)]
public sealed class DashboardController : Controller
{
    private readonly IManuscriptRepository _manuscripts;
    private readonly ILogger<DashboardController> _logger;

    public DashboardController(IManuscriptRepository manuscripts, ILogger<DashboardController> logger)
    {
        _manuscripts = manuscripts;
        _logger = logger;
    }

    private static readonly IReadOnlyDictionary<string, (string Title, string Description)> WorkspacePages =
        new Dictionary<string, (string Title, string Description)>(StringComparer.OrdinalIgnoreCase)
        {
            ["analytics"] = ("Analytics", "Illustrative platform trends. User and manuscript analytics are not connected to live records."),
            ["all-users"] = ("All Users", "Search and review account records. User management is a frontend preview."),
            ["administrators"] = ("Administrators", "Review administrator account and access summaries. Live accounts are not connected."),
            ["editors"] = ("Editors", "Review editor account summaries without entering editorial decision workflows."),
            ["reviewers"] = ("Reviewers", "Review public reviewer profile summaries. Confidential review records are not shown."),
            ["authors"] = ("Authors", "Browse author profiles and published contributions."),
            ["user-applications"] = ("User Applications", "Review the application queue interface. Application records are not connected."),
            ["pending-approvals"] = ("Pending Approvals", "Review account items that would require administrative attention."),
            ["suspended-users"] = ("Suspended Users", "Review suspended account records. No suspension actions are connected."),
            ["add-user"] = ("Add New User", "Preview the account form. Saving or creating accounts is not enabled."),
            ["user-details"] = ("User Details", "Preview an administrative account profile and available controls."),
            ["roles-permissions"] = ("Roles & Permissions", "Review the role-permission matrix. Application policies are unchanged."),
            ["all-manuscripts"] = ("All Manuscripts", "Platform-level submission overview only. Confidential peer-review content is not available."),
            ["submission-overview"] = ("Submission Overview", "Illustrative manuscript-stage summary; no submission records are connected."),
            ["editorial-activity"] = ("Editorial Activity", "High-level editorial operations preview, not an editorial decision workspace."),
            ["reviewer-activity"] = ("Reviewer Activity", "High-level review workload preview. Blinded review content is not exposed."),
            ["publication-overview"] = ("Publication Overview", "Publication summaries and issue visibility preview."),
            ["articles"] = ("Articles", "Review journal article listings and visibility controls. Changes are not saved."),
            ["issues-volumes"] = ("Issues & Volumes", "Review issue and volume presentation. Editing remains a preview."),
            ["archives"] = ("Archives", "Browse published journal issues and manage their visibility."),
            ["categories"] = ("Categories & Research Areas", "Review topic taxonomy and display settings."),
            ["announcements"] = ("Announcements", "Draft and preview public announcement content without publishing it."),
            ["navigation"] = ("Navigation Management", "Preview menu order and visibility controls without changing public routes."),
            ["contact-information"] = ("Contact Information", "Review public contact information fields. Updates are not saved."),
            ["general-settings"] = ("General Settings", "Review journal identity and site settings without changing configuration."),
            ["journal-settings"] = ("Journal Settings", "Review verified journal information. Unverified identifiers remain blank."),
            ["appearance-settings"] = ("Appearance Settings", "Preview the journal brand palette and typography."),
            ["notification-settings"] = ("Notification Settings", "Preview administrative notification preferences."),
            ["security-settings"] = ("Security Settings", "View account security interface. Authentication settings are not connected."),
            ["notifications"] = ("Notifications", "Review the notification centre preview."),
            ["audit-logs"] = ("Audit Logs", "Audit log interface preview. No events are being recorded."),
            ["admin-profile"] = ("Admin Profile", "Review administrator profile and account preferences."),
            ["preferences"] = ("Preferences", "Preview personal workspace preferences."),
            ["help"] = ("Help & Support", "Browse guidance placeholders for the Admin workspace."),
            ["editorial-board"] = ("Editorial Board", "Review confirmed public editorial board information.")
        };

    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        try
        {
            return View(await _manuscripts.GetCountsAsync(cancellationToken: cancellationToken));
        }
        catch (InvalidOperationException exception)
        {
            _logger.LogError("Administrator dashboard data load failed ({ExceptionType}).", exception.GetType().Name);
            ViewData["DataError"] = "Manuscript statistics are temporarily unavailable.";
            return View(new ManuscriptSubmissionCounts());
        }
    }

    public Task<IActionResult> Users()
    {
        return LegacyPage("all-users");
    }

    public Task<IActionResult> EditorialBoard()
    {
        return LegacyPage("editorial-board");
    }

    public Task<IActionResult> Publications()
    {
        return LegacyPage("articles");
    }

    public Task<IActionResult> Content()
    {
        return LegacyPage("navigation");
    }

    public Task<IActionResult> Settings()
    {
        return LegacyPage("general-settings");
    }

    public Task<IActionResult> Activity()
    {
        return LegacyPage("audit-logs");
    }

    public async Task<IActionResult> Workspace(
        string? id,
        string? search = null,
        string? status = null,
        int pageNumber = 1,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(id) || !WorkspacePages.TryGetValue(id, out var pageInfo))
        {
            return NotFound();
        }

        if (string.Equals(id, "admin-profile", StringComparison.OrdinalIgnoreCase))
        {
            return RedirectToAction(
                "Profile",
                "Account",
                new { area = "Identity", workspace = JournalRoles.Administrator });
        }

        ViewData["AdminPageId"] = id.ToLowerInvariant();
        ViewData["Title"] = pageInfo.Title;
        ViewData["Description"] = pageInfo.Description;
        if (string.Equals(id, "all-manuscripts", StringComparison.OrdinalIgnoreCase))
        {
            pageNumber = Math.Clamp(pageNumber, 1, 1_000_000);
            try
            {
                var records = await _manuscripts.GetForEditorialAsync(new ManuscriptSubmissionQuery
                {
                    Search = search,
                    Status = status,
                    Page = pageNumber,
                    PageSize = 20
                }, cancellationToken);
                ViewData["Manuscripts"] = new AdminManuscriptsViewModel
                {
                    Page = records,
                    Counts = await _manuscripts.GetCountsAsync(cancellationToken: cancellationToken),
                    Search = search,
                    Status = status,
                    PageNumber = pageNumber
                };
            }
            catch (InvalidOperationException exception)
            {
                _logger.LogError("Administrator manuscript oversight load failed ({ExceptionType}).", exception.GetType().Name);
                ViewData["DataError"] = "Manuscript oversight data is temporarily unavailable.";
            }
        }

        return View("Workspace");
    }

    private Task<IActionResult> LegacyPage(string id) => Workspace(id);
}
