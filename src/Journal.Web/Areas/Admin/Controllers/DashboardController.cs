using Microsoft.AspNetCore.Mvc;

namespace Journal.Web.Areas.Admin.Controllers;

[Area("Admin")]
public sealed class DashboardController : Controller
{
    public IActionResult Index()
    {
        return View();
    }

    public IActionResult Users()
    {
        return Section("Users & Roles", "Future workspace for user accounts, roles, and permissions.");
    }

    public IActionResult EditorialBoard()
    {
        return Section("Editorial Board", "Future workspace for editorial board members and assignments.");
    }

    public IActionResult Publications()
    {
        return Section("Articles & Issues", "Future workspace for journal articles, volumes, and issues.");
    }

    public IActionResult Content()
    {
        return Section("Website Content", "Future workspace for public journal pages and announcements.");
    }

    public IActionResult Settings()
    {
        return Section("Journal Settings", "Future workspace for journal and system configuration.");
    }

    public IActionResult Activity()
    {
        return Section("Activity Log", "Future workspace for reviewing administrative activity.");
    }

    private IActionResult Section(string title, string description)
    {
        ViewData["Title"] = title;
        ViewData["Description"] = description;
        return View("Section");
    }
}
