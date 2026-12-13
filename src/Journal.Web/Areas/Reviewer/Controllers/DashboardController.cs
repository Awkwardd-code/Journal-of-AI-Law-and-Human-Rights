using Microsoft.AspNetCore.Mvc;

namespace Journal.Web.Areas.Reviewer.Controllers;

[Area("Reviewer")]
public sealed class DashboardController : Controller
{
    public IActionResult Index()
    {
        return View();
    }

    public IActionResult Assignments()
    {
        return Section("Assigned Manuscripts", "Future workspace for manuscripts assigned for peer review.");
    }

    public IActionResult History()
    {
        return Section("Review History", "Future workspace for completed and past reviews.");
    }

    public IActionResult Profile()
    {
        return Section("Reviewer Profile", "Future workspace for reviewer expertise and profile details.");
    }

    public IActionResult Notifications()
    {
        return Section("Notifications", "Future workspace for review requests and journal updates.");
    }

    private IActionResult Section(string title, string description)
    {
        ViewData["Title"] = title;
        ViewData["Description"] = description;
        return View("Section");
    }
}
