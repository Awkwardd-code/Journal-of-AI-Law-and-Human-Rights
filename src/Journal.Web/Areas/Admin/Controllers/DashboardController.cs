using Microsoft.AspNetCore.Mvc;

namespace Journal.Web.Areas.Admin.Controllers;

[Area("Admin")]
public sealed class DashboardController : Controller
{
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
            ["archives"] = ("Archives", "Browse the journal archive structure and visibility interface."),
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

    public IActionResult Index()
    {
        return View();
    }

    public IActionResult Users()
    {
        return LegacyPage("all-users");
    }

    public IActionResult EditorialBoard()
    {
        return LegacyPage("editorial-board");
    }

    public IActionResult Publications()
    {
        return LegacyPage("articles");
    }

    public IActionResult Content()
    {
        return LegacyPage("navigation");
    }

    public IActionResult Settings()
    {
        return LegacyPage("general-settings");
    }

    public IActionResult Activity()
    {
        return LegacyPage("audit-logs");
    }

    public IActionResult Workspace(string? id)
    {
        if (string.IsNullOrWhiteSpace(id) || !WorkspacePages.TryGetValue(id, out var page))
        {
            return NotFound();
        }

        ViewData["AdminPageId"] = id.ToLowerInvariant();
        ViewData["Title"] = page.Title;
        ViewData["Description"] = page.Description;
        return View("Workspace");
    }

    private IActionResult LegacyPage(string id) => Workspace(id);
}
