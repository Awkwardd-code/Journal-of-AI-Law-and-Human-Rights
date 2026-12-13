using Microsoft.AspNetCore.Mvc;

namespace Journal.Web.Controllers;

public sealed class JournalPagesController : Controller
{
    [HttpGet("/archive")]
    public IActionResult Archive()
    {
        SetPage("Archive", "Archive");
        return View("~/Views/Archive/Index.cshtml");
    }

    [HttpGet("/current-issue")]
    public IActionResult CurrentIssue()
    {
        SetPage("Current Issue", "Current");
        return View("~/Views/CurrentIssue/Index.cshtml");
    }

    [HttpGet("/guidelines")]
    public IActionResult Guidelines()
    {
        SetPage("Author Guidelines", "Guideline");
        return View("~/Views/Guidelines/Index.cshtml");
    }

    [HttpGet("/call-for-papers")]
    public IActionResult CallForPapers()
    {
        SetPage("Call for Papers", "Call for Papers");
        return View("~/Views/CallForPapers/Index.cshtml");
    }

    [HttpGet("/about")]
    public IActionResult About()
    {
        SetPage("About the Journal", "About");
        return View("~/Views/About/Index.cshtml");
    }

    private void SetPage(string title, string activeNavigation)
    {
        ViewData["Title"] = title;
        ViewData["ActiveNavigation"] = activeNavigation;
    }
}
