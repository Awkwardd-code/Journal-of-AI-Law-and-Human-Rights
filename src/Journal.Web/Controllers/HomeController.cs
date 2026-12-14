using Microsoft.AspNetCore.Mvc;
using Journal.Core;

namespace Journal.Web.Controllers;

public sealed class HomeController : Controller
{
    private readonly IPublicJournalRepository _journal;
    public HomeController(IPublicJournalRepository journal) => _journal = journal;

    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var articles = await _journal.GetPublishedArticlesAsync(12, cancellationToken);
        var issue = await _journal.GetCurrentIssueAsync(cancellationToken);
        var calls = await _journal.GetActiveCallsAsync(cancellationToken);
        var board = await _journal.GetEditorialBoardAsync(cancellationToken);
        var issues = await _journal.GetIssuesAsync(cancellationToken);
        var authors = await _journal.GetAuthorsAsync(cancellationToken);
        ViewData["Issue"] = issue;
        ViewData["Calls"] = calls;
        ViewData["Board"] = board;
        ViewData["Issues"] = issues;
        ViewData["Authors"] = authors;
        return View(articles);
    }
}
