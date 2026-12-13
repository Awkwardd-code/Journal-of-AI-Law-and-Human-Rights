using Microsoft.AspNetCore.Mvc;

namespace Journal.Web.Areas.Author.Controllers;

[Area("Author")]
public sealed class DashboardController : Controller
{
    public IActionResult Index()
    {
        return Page("Dashboard", "Dashboard", "Index");
    }

    public IActionResult Manuscripts()
    {
        return Page("My Manuscripts", "My Manuscripts", "Manuscripts");
    }

    public IActionResult SubmitManuscript()
    {
        return Page("Submit Manuscript", "Submit Manuscript", "SubmitManuscript");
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
        return Page("My Profile", "My Profile", "Profile");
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

    private IActionResult Page(string title, string activeItem, string viewName)
    {
        ViewData["Title"] = title;
        ViewData["ActiveDashboardItem"] = activeItem;
        return View(viewName);
    }
}
