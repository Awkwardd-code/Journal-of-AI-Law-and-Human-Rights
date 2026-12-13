using Microsoft.AspNetCore.Mvc;

namespace Journal.Web.Areas.Editor.Controllers;

[Area("Editor")]
public sealed class DashboardController : Controller
{
    public IActionResult Index() => Page("Editorial Dashboard", "Overview", "Index");
    public IActionResult Analytics() => Page("Editorial Analytics", "Editorial Analytics", "Analytics");
    public IActionResult Manuscripts() => Page("All Manuscripts", "All Manuscripts", "Manuscripts");
    public IActionResult NewSubmissions() => Page("New Submissions", "New Submissions", "NewSubmissions");
    public IActionResult InitialScreening() => Page("Initial Screening", "Initial Screening", "InitialScreening");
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

    public IActionResult ReviewerAssignments() => Page("Reviewer Assignments", "Reviewer Assignments", "ReviewerAssignments");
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
    public IActionResult MyProfile() => Page("My Editorial Profile", "My Editorial Profile", "Profile");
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
}
