using Microsoft.AspNetCore.Mvc;
using Journal.Core;
using Journal.Web.Security;
using Journal.Web.Models;
using Microsoft.AspNetCore.RateLimiting;

namespace Journal.Web.Controllers;

public sealed class JournalPagesController : Controller
{
    private const long MaximumReviewerCvBytes = 10 * 1024 * 1024;
    private const long MaximumReviewerApplicationRequestBytes = MaximumReviewerCvBytes + 1024 * 1024;
    private readonly IPublicJournalRepository _journal;
    private readonly IPrivateFileStorage _fileStorage;
    private readonly IWebHostEnvironment _environment;
    private readonly IConfiguration _configuration;
    private readonly ILogger<JournalPagesController> _logger;

    public JournalPagesController(
        IPublicJournalRepository journal,
        IPrivateFileStorage fileStorage,
        IWebHostEnvironment environment,
        IConfiguration configuration,
        ILogger<JournalPagesController> logger)
    {
        _journal = journal;
        _fileStorage = fileStorage;
        _environment = environment;
        _configuration = configuration;
        _logger = logger;
    }

    [HttpGet("/archives")]
    public async Task<IActionResult> Archives(
        string? q,
        int? year,
        string? volume,
        string? sort,
        int page,
        int? calendarYear,
        int? calendarMonth,
        DateTime? date,
        CancellationToken cancellationToken)
    {
        SetPage("Journal Archives", "Archives");
        ViewData["MetaDescription"] = "Browse verified volumes, issues, and publication records from the Journal of AI Law and Human Rights.";
        var issues = await _journal.GetIssuesAsync(cancellationToken);
        var articles = await _journal.SearchArticlesAsync(null, null, null, cancellationToken);
        var isDemoData = false;
        if (issues.Count == 0 && articles.Count == 0 && IsArchiveDemoDataEnabled)
        {
            var demoData = ArchiveDemoData.Create();
            issues = demoData.Issues.ToList();
            articles = demoData.Articles.ToList();
            isDemoData = true;
        }

        var filtered = issues.AsEnumerable();
        if (!string.IsNullOrWhiteSpace(q))
        {
            var search = q.Trim();
            filtered = filtered.Where(issue =>
                issue.Title.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                issue.Volume.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                issue.IssueNumber.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                (issue.Description?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false));
        }
        if (year.HasValue)
        {
            filtered = filtered.Where(issue => issue.PublicationDate?.Year == year.Value);
        }
        if (!string.IsNullOrWhiteSpace(volume))
        {
            filtered = filtered.Where(issue =>
                string.Equals(issue.Volume, volume, StringComparison.OrdinalIgnoreCase));
        }

        var matchingIssues = filtered.ToList();
        matchingIssues = sort?.ToLowerInvariant() switch
        {
            "oldest" => matchingIssues.OrderBy(issue => issue.PublicationDate).ToList(),
            "title" => matchingIssues.OrderBy(issue => issue.Title, StringComparer.OrdinalIgnoreCase).ToList(),
            _ => matchingIssues.OrderByDescending(issue => issue.PublicationDate).ToList()
        };
        const int pageSize = 9;
        var totalPages = Math.Max(1, (int)Math.Ceiling(matchingIssues.Count / (double)pageSize));
        page = Math.Clamp(page, 1, totalPages);
        var issueArticleCounts = articles
            .Where(article => !string.IsNullOrWhiteSpace(article.IssueId))
            .GroupBy(article => article.IssueId!)
            .ToDictionary(group => group.Key, group => group.Count());
        var years = issues.Where(issue => issue.PublicationDate.HasValue)
            .Select(issue => issue.PublicationDate!.Value.Year).Distinct().OrderByDescending(value => value).ToList();
        var volumes = issues.Select(issue => issue.Volume)
            .Where(value => !string.IsNullOrWhiteSpace(value)).Distinct().OrderByDescending(value => value).ToList();
        var latestIssues = issues.OrderByDescending(issue => issue.PublicationDate).Take(3).ToList();
        var latestArchiveDate = articles
            .Where(article => article.PublicationDate.HasValue)
            .Select(article => article.PublicationDate!.Value.Date)
            .Concat(issues.Where(issue => issue.PublicationDate.HasValue)
                .Select(issue => issue.PublicationDate!.Value.Date))
            .DefaultIfEmpty(DateTime.Today)
            .Max();
        var requestedMonth = new DateTime(
            calendarYear is >= 1900 and <= 9999 ? calendarYear.Value : latestArchiveDate.Year,
            calendarMonth is >= 1 and <= 12 ? calendarMonth.Value : latestArchiveDate.Month,
            1);
        var selectedDate = date?.Date;
        var calendarCounts = articles
            .Where(article => article.PublicationDate?.Year == requestedMonth.Year &&
                              article.PublicationDate?.Month == requestedMonth.Month)
            .GroupBy(article => article.PublicationDate!.Value.Day)
            .ToDictionary(group => group.Key, group => group.Count());
        var selectedDateArticles = selectedDate.HasValue
            ? articles.Where(article => article.PublicationDate?.Date == selectedDate.Value)
                .OrderBy(article => article.Title, StringComparer.OrdinalIgnoreCase).ToList()
            : [];
        ViewData["IsDemoData"] = isDemoData;
        return View("~/Views/Archives/Index.cshtml", new ArchivesPageViewModel
        {
            Issues = matchingIssues.Skip((page - 1) * pageSize).Take(pageSize).ToList(),
            LatestIssues = latestIssues,
            Articles = articles,
            SelectedDateArticles = selectedDateArticles,
            Years = years,
            Volumes = volumes,
            IssueArticleCounts = issueArticleCounts,
            CalendarArticleCounts = calendarCounts,
            Query = q ?? "",
            Year = year,
            Volume = volume ?? "",
            Sort = sort?.ToLowerInvariant() is "oldest" or "title" ? sort.ToLowerInvariant() : "newest",
            Page = page,
            TotalPages = totalPages,
            AvailableIssueCount = issues.Count,
            TotalIssueCount = matchingIssues.Count,
            CalendarMonth = requestedMonth,
            SelectedDate = selectedDate,
            IsDemoData = isDemoData
        });
    }

    [HttpGet("/archive")]
    public IActionResult LegacyArchive() => RedirectPermanent("/archives");

    [HttpGet("/archives/{slug}")]
    public async Task<IActionResult> ArchiveIssue(string slug, CancellationToken cancellationToken)
    {
        var issue = await _journal.GetIssueBySlugAsync(slug, cancellationToken);
        List<Article> articles;
        var isDemoData = false;
        if (issue is null && IsArchiveDemoDataEnabled)
        {
            var realIssues = await _journal.GetIssuesAsync(cancellationToken);
            var realArticles = await _journal.SearchArticlesAsync(null, null, null, cancellationToken);
            if (realIssues.Count == 0 && realArticles.Count == 0)
            {
                var demoData = ArchiveDemoData.Create();
                issue = demoData.Issues.FirstOrDefault(item => item.Slug == slug);
                articles = demoData.Articles.Where(article => article.IssueId == issue?.Id).ToList();
                isDemoData = issue is not null;
            }
            else
            {
                articles = [];
            }
        }
        else
        {
            articles = [];
        }

        if (issue is null)
        {
            return NotFound();
        }

        SetPage(issue.Title, "Archives");
        ViewData["MetaDescription"] = issue.Description ?? $"Browse articles in {issue.Title}, Journal of AI Law and Human Rights.";
        if (!isDemoData)
        {
            var publishedArticles = await _journal.SearchArticlesAsync(null, null, null, cancellationToken);
            articles = publishedArticles.Where(article => article.IssueId == issue.Id).ToList();
        }

        ViewData["Articles"] = articles;
        ViewData["IsDemoData"] = isDemoData;
        return View("~/Views/Archives/Issue.cshtml", issue);
    }

    private bool IsArchiveDemoDataEnabled =>
        _environment.IsDevelopment() && _configuration.GetValue<bool>("Archives:EnableDemoData");

    private bool IsCurrentIssueDemoDataEnabled =>
        _environment.IsDevelopment() && _configuration.GetValue<bool>("CurrentIssue:EnableDemoData");

    private bool IsCallForPapersDemoDataEnabled =>
        _environment.IsDevelopment() && _configuration.GetValue<bool>("CallForPapers:EnableDemoData");

    [HttpGet("/archive/{slug}")]
    public IActionResult LegacyArchiveIssue(string slug) =>
        RedirectPermanent($"/archives/{Uri.EscapeDataString(slug)}");

    [HttpGet("/articles")]
    public async Task<IActionResult> Articles(
        string? q,
        string? category,
        int? year,
        CancellationToken cancellationToken)
    {
        SetPage("Articles", "Archives");
        var articles = await _journal.SearchArticlesAsync(q, category, year, cancellationToken);
        ViewData["Categories"] = articles.Select(article => article.Category)
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(value => value).ToList();
        ViewData["Query"] = q;
        ViewData["Category"] = category;
        ViewData["Year"] = year;
        ViewData["MetaDescription"] = "Browse published research from the Journal of AI Law and Human Rights.";
        return View("~/Views/Articles/Index.cshtml", articles);
    }

    [HttpGet("/call-for-papers")]
    public async Task<IActionResult> CallForPapers(CancellationToken cancellationToken)
    {
        SetPage("Call for Papers", "Call for Papers");
        ViewData["MetaDescription"] = "Explore current calls and research opportunities from the Journal of AI Law and Human Rights.";
        var calls = await _journal.GetActiveCallsAsync(cancellationToken);
        var isDemoData = false;
        if (calls.Count == 0 && IsCallForPapersDemoDataEnabled)
        {
            calls = CreateCallForPapersPreviewData();
            isDemoData = true;
        }

        ViewData["IsDemoData"] = isDemoData;
        return View("~/Views/CallForPapers/Index.cshtml", calls);
    }

    private static List<CallForPapers> CreateCallForPapersPreviewData() =>
    [
        new()
        {
            Id = "demo-call-ai-accountability",
            Title = "AI Accountability and Public Law",
            Description = "An illustrative theme for research on public decision-making, legal accountability, and rights-respecting AI governance.",
            SubmissionDeadline = new DateTime(2027, 3, 15),
            IsActive = true,
            Themes = ["Artificial Intelligence and Law", "Algorithmic Accountability", "Human Rights and Emerging Technologies"],
            CreatedAtUtc = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc)
        },
        new()
        {
            Id = "demo-call-automated-decisions",
            Title = "Human Rights in Automated Decision-Making",
            Description = "An illustrative theme examining due process, equality, remedies, and oversight in automated systems.",
            SubmissionDeadline = new DateTime(2027, 5, 31),
            IsActive = true,
            Themes = ["Human Rights and Emerging Technologies", "AI Ethics and Regulation", "Digital Evidence and Criminal Justice"],
            CreatedAtUtc = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc)
        },
        new()
        {
            Id = "demo-call-data-governance",
            Title = "Data Governance, Privacy, and Digital Futures",
            Description = "An illustrative theme on privacy, data protection, cybersecurity, and international digital governance.",
            SubmissionDeadline = new DateTime(2027, 7, 30),
            IsActive = true,
            Themes = ["Data Protection and Privacy", "Cybersecurity and Digital Governance", "Technology and International Law"],
            CreatedAtUtc = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc)
        }
    ];

    [HttpGet("/authors")]
    public IActionResult Authors()
    {
        SetPage("Resources for Authors", "Authors");
        ViewData["MetaDescription"] = "Author resources, preparation guidance, publication policies, and submission information.";
        return View("~/Views/Authors/Resources.cshtml");
    }

    [HttpGet("/authors/directory")]
    public async Task<IActionResult> AuthorDirectory(string? q, CancellationToken cancellationToken)
    {
        SetPage("Authors Directory", "Authors");
        ViewData["MetaDescription"] = "Browse verified author profiles and published contributions.";
        var authors = await _journal.GetAuthorsAsync(cancellationToken);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var search = q.Trim();
            authors = authors.Where(author =>
                author.Name.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                (author.Affiliation?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false) ||
                author.ResearchInterests.Any(interest => interest.Contains(search, StringComparison.OrdinalIgnoreCase)))
                .ToList();
        }

        ViewData["Query"] = q;
        return View("~/Views/Authors/Index.cshtml", authors);
    }

    [HttpGet("/authors/{id}")]
    public async Task<IActionResult> AuthorProfile(string id, CancellationToken cancellationToken)
    {
        var author = await _journal.GetAuthorByIdAsync(id, cancellationToken);
        if (author is null)
        {
            return NotFound();
        }

        SetPage(author.Name, "Authors");
        var articles = await _journal.SearchArticlesAsync(null, null, null, cancellationToken);
        ViewData["Articles"] = articles.Where(article => article.AuthorIds.Contains(author.Id)).ToList();
        ViewData["MetaDescription"] = $"Published work and verified profile information for {author.Name}.";
        return View("~/Views/Authors/Detail.cshtml", author);
    }

    [HttpGet("/editorial-board")]
    public async Task<IActionResult> EditorialBoard(CancellationToken cancellationToken)
    {
        SetPage("Editorial Board", "About");
        ViewData["MetaDescription"] = "Meet the confirmed editorial board of the Journal of AI Law and Human Rights.";
        return View("~/Views/Policy/EditorialBoard.cshtml",
            await _journal.GetEditorialBoardAsync(cancellationToken));
    }

    [HttpGet("/current-issue")]
    public async Task<IActionResult> CurrentIssue(
        string? q,
        string? category,
        string? author,
        string? articleType,
        string? doi,
        int? year,
        string? sort,
        int page,
        CancellationToken cancellationToken)
    {
        SetPage("Current Issue", "Current");
        ViewData["MetaDescription"] = "Explore the current issue and published research from the Journal of AI Law and Human Rights.";
        var issue = await _journal.GetCurrentIssueAsync(cancellationToken);
        var publishedArticles = await _journal.SearchArticlesAsync(null, null, null, cancellationToken);
        var isDemoData = false;
        if (issue is null && publishedArticles.Count == 0 && IsCurrentIssueDemoDataEnabled)
        {
            var realIssues = await _journal.GetIssuesAsync(cancellationToken);
            if (realIssues.Count == 0)
            {
                var demoData = ArchiveDemoData.Create();
                issue = demoData.Issues.OrderByDescending(item => item.PublicationDate).FirstOrDefault();
                publishedArticles = demoData.Articles.ToList();
                isDemoData = issue is not null;
            }
        }

        List<Article> issueArticles = issue is null
            ? []
            : publishedArticles.Where(article => article.IssueId == issue.Id).ToList();

        var filteredArticles = issueArticles.AsEnumerable();
        if (!string.IsNullOrWhiteSpace(q))
        {
            var search = q.Trim();
            filteredArticles = filteredArticles.Where(article =>
                article.Title.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                (article.Abstract?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false) ||
                article.Keywords.Any(keyword => keyword.Contains(search, StringComparison.OrdinalIgnoreCase)) ||
                article.AuthorNames.Any(name => name.Contains(search, StringComparison.OrdinalIgnoreCase)));
        }
        if (!string.IsNullOrWhiteSpace(category))
        {
            filteredArticles = filteredArticles.Where(article =>
                string.Equals(article.Category, category, StringComparison.OrdinalIgnoreCase));
        }
        if (!string.IsNullOrWhiteSpace(author))
        {
            filteredArticles = filteredArticles.Where(article =>
                article.AuthorNames.Contains(author, StringComparer.OrdinalIgnoreCase));
        }
        if (!string.IsNullOrWhiteSpace(articleType))
        {
            filteredArticles = filteredArticles.Where(article =>
                string.Equals(article.ArticleType, articleType, StringComparison.OrdinalIgnoreCase));
        }
        if (!string.IsNullOrWhiteSpace(doi))
        {
            filteredArticles = filteredArticles.Where(article =>
                article.Doi?.Contains(doi.Trim(), StringComparison.OrdinalIgnoreCase) ?? false);
        }
        if (year.HasValue)
        {
            filteredArticles = filteredArticles.Where(article => article.PublicationDate?.Year == year.Value);
        }

        var matchingArticles = filteredArticles.ToList();
        matchingArticles = sort?.ToLowerInvariant() switch
        {
            "oldest" => matchingArticles.OrderBy(article => article.PublicationDate).ToList(),
            "title" => matchingArticles.OrderBy(article => article.Title, StringComparer.OrdinalIgnoreCase).ToList(),
            _ => matchingArticles.OrderByDescending(article => article.PublicationDate).ToList()
        };
        const int pageSize = 6;
        var totalPages = Math.Max(1, (int)Math.Ceiling(matchingArticles.Count / (double)pageSize));
        page = Math.Clamp(page, 1, totalPages);
        ViewData["IsDemoData"] = isDemoData;
        ViewData["IssueArticleCount"] = issueArticles.Count;
        ViewData["IssueArticles"] = matchingArticles.Skip((page - 1) * pageSize).Take(pageSize).ToList();
        ViewData["TotalArticleCount"] = matchingArticles.Count;
        ViewData["Page"] = page;
        ViewData["TotalPages"] = totalPages;
        ViewData["LatestArticles"] = publishedArticles
            .OrderByDescending(article => article.PublicationDate)
            .Take(3)
            .ToList();
        ViewData["FeaturedArticles"] = publishedArticles
            .Where(article => article.IsFeatured || article.IsEditorsSelection)
            .OrderByDescending(article => article.PublicationDate)
            .Take(3)
            .ToList();
        ViewData["Topics"] = issueArticles
            .Where(article => !string.IsNullOrWhiteSpace(article.Category))
            .GroupBy(article => article.Category, StringComparer.OrdinalIgnoreCase)
            .Select(group => new
            {
                Name = group.Key,
                Count = group.Count(),
                Image = GetTopicImage(group.Key)
            })
            .OrderBy(topic => topic.Name)
            .ToList();
        ViewData["Categories"] = issueArticles.Select(article => article.Category)
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(value => value)
            .ToList();
        ViewData["Authors"] = issueArticles.SelectMany(article => article.AuthorNames)
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(value => value)
            .ToList();
        ViewData["ArticleTypes"] = issueArticles.Select(article => article.ArticleType)
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(value => value)
            .ToList();
        ViewData["Years"] = issueArticles
            .Where(article => article.PublicationDate.HasValue)
            .Select(article => article.PublicationDate!.Value.Year)
            .Distinct()
            .OrderByDescending(value => value)
            .ToList();
        ViewData["Query"] = q;
        ViewData["Category"] = category;
        ViewData["Author"] = author;
        ViewData["ArticleType"] = articleType;
        ViewData["Doi"] = doi;
        ViewData["Year"] = year;
        ViewData["Sort"] = sort;

        return View("~/Views/CurrentIssue/Index.cshtml", issue);
    }

    [HttpGet("/articles/{slug}")]
    public async Task<IActionResult> Article(string slug, CancellationToken cancellationToken)
    {
        var article = await _journal.GetArticleBySlugAsync(slug, cancellationToken);
        if (article is null)
        {
            return NotFound();
        }

        SetPage(article.Title, "Archives");
        ViewData["MetaDescription"] = article.Abstract ?? $"Read {article.Title}, published by the Journal of AI Law and Human Rights.";
        var relatedArticles = await _journal.SearchArticlesAsync(
            null, article.Category, null, cancellationToken);
        ViewData["Related"] = relatedArticles
            .Where(item => !string.Equals(item.Slug, article.Slug, StringComparison.OrdinalIgnoreCase))
            .Take(3)
            .ToList();
        return View("~/Views/Articles/Detail.cshtml", article);
    }

    private static string GetTopicImage(string category) =>
        category.ToLowerInvariant() switch
        {
            "constitutional law" => "/images/topic-constitutional-law.svg",
            "digital rights" => "/images/topic-digital-rights.svg",
            "environmental law" => "/images/topic-environmental-law.svg",
            "evidence law" => "/images/topic-evidence-law.svg",
            _ => "/images/current-issue-cover.svg"
        };

    [HttpGet("/guidelines")]
    public IActionResult Guidelines()
    {
        SetPage("Author Guidelines", "Guideline");
        ViewData["MetaDescription"] = "Preparation guidance and editorially approved submission requirements for journal authors.";
        return View("~/Views/Guidelines/Index.cshtml");
    }

    [HttpGet("/about")]
    public IActionResult About()
    {
        SetPage("About the Journal", "About");
        ViewData["MetaDescription"] = "Learn about the Journal of AI Law and Human Rights and its focus on law, technology, and human rights.";
        return View("~/Views/About/Index.cshtml");
    }

    [HttpGet("/announcements")]
    public IActionResult Announcements()
    {
        SetPage("Journal Announcements", "Announcements");
        ViewData["MetaDescription"] = "Official calls, journal news, and publication updates from the Journal of AI Law and Human Rights.";
        return View("~/Views/Announcements/Index.cshtml");
    }

    [HttpGet("/faq")]
    [HttpGet("/frequently-asked-questions")]
    public IActionResult FrequentlyAskedQuestions()
    {
        SetPage("Frequently Asked Questions", "FAQ");
        ViewData["MetaDescription"] = "Answers to common questions about journal resources, submissions, policies, and support.";
        return View("~/Views/FAQ/Index.cshtml");
    }

    [HttpGet("/indexing")]
    [HttpGet("/abstracting-and-indexing")]
    public IActionResult Indexing()
    {
        SetPage("Abstracting and Indexing", "About");
        ViewData["MetaDescription"] = "Verified information about abstracting and indexing for the Journal of AI Law and Human Rights.";
        return View("~/Views/Additional/Indexing.cshtml");
    }

    [HttpGet("/sitemap")]
    public IActionResult Sitemap()
    {
        SetPage("Sitemap", "About");
        ViewData["MetaDescription"] = "Find public pages and resources from the Journal of AI Law and Human Rights.";
        return View("~/Views/Additional/Sitemap.cshtml");
    }

    [HttpGet("/submissions")]
    public IActionResult SubmissionPortal()
    {
        SetPage("Submit Your Manuscript", "Authors");
        ViewData["MetaDescription"] = "Submission information and links for authors.";
        return View("~/Views/PublicForms/SubmissionPortal.cshtml");
    }

    [HttpGet("/reviewers/apply")]
    public IActionResult ReviewerInformation()
    {
        return ReviewerApplicationPage(new ReviewerApplicationFormModel());
    }

    [HttpPost("/reviewers/apply")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("reviewer-application")]
    [RequestSizeLimit(MaximumReviewerApplicationRequestBytes)]
    public async Task<IActionResult> SubmitReviewerApplication(
        ReviewerApplicationFormModel model,
        CancellationToken cancellationToken)
    {
        SetReviewerApplicationPage();

        var expertiseAreas = (model.AreasOfExpertise ?? [])
            .Where(area => !string.IsNullOrWhiteSpace(area))
            .Select(area => area.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (expertiseAreas.Length == 0 ||
            expertiseAreas.Any(area => !ReviewerExpertiseOptions.All.Contains(
                area, StringComparer.OrdinalIgnoreCase)))
        {
            ModelState.AddModelError(
                nameof(model.AreasOfExpertise),
                "Choose at least one valid area of expertise.");
        }

        var cvFile = model.CvFile;
        var extension = cvFile is null
            ? ""
            : Path.GetExtension(cvFile.FileName.Replace('\\', '/')).ToLowerInvariant();
        if (cvFile is null)
        {
            ModelState.AddModelError(nameof(model.CvFile), "Attach a CV or resume to continue.");
        }
        else if (cvFile.Length is <= 0 or > MaximumReviewerCvBytes)
        {
            ModelState.AddModelError(nameof(model.CvFile), "Choose a CV file up to 10 MB.");
        }
        else if (cvFile is not null &&
                 (extension is not (".pdf" or ".doc" or ".docx") ||
                  !await DocumentFileSignatureValidator.IsSupportedDocumentAsync(cvFile, cancellationToken)))
        {
            ModelState.AddModelError(nameof(model.CvFile), "Upload a valid PDF, DOC, or DOCX file.");
        }

        if (!ModelState.IsValid)
        {
            return ReviewerApplicationPage(model);
        }

        string? cvStorageKey = null;
        try
        {
            await using (var stream = cvFile!.OpenReadStream())
            {
                cvStorageKey = await _fileStorage.SaveAsync(stream, extension, cancellationToken);
            }

            var application = new ReviewerApplication
            {
                FullName = model.FullName.Trim(),
                Email = model.Email.Trim().ToLowerInvariant(),
                PhoneNumber = model.PhoneNumber.Trim(),
                WhatsAppNumber = model.WhatsAppNumber.Trim(),
                Affiliation = model.Affiliation!.Trim(),
                AcademicPosition = model.AcademicPosition!.Trim(),
                AreasOfExpertise = expertiseAreas,
                Qualifications = string.IsNullOrWhiteSpace(model.Qualifications)
                    ? null
                    : model.Qualifications.Trim(),
                CvFileName = SafeUploadFileName(cvFile.FileName),
                CvFilePath = cvStorageKey,
                AgeConfirmed = model.AgeConfirmed,
                ConflictDisclosureAccepted = model.ConflictDisclosureAccepted,
                ResponsibilitiesAccepted = model.ResponsibilitiesAccepted,
                TermsAccepted = model.TermsAccepted
            };
            await _journal.InsertReviewerApplicationAsync(application, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            if (cvStorageKey is not null)
            {
                await DeleteReviewerCvAsync(cvStorageKey);
            }

            throw;
        }
        catch (Exception exception) when (
            exception is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            if (cvStorageKey is not null)
            {
                await DeleteReviewerCvAsync(cvStorageKey);
            }

            _logger.LogError(
                "Reviewer application submission failed ({ExceptionType}).",
                exception.GetType().Name);
            ModelState.AddModelError(
                string.Empty,
                "We couldn't save your application. Please try again later.");
            return ReviewerApplicationPage(model);
        }

        TempData["ReviewerApplicationSuccess"] =
            "Your reviewer application has been received. The editorial team will review it.";
        return Redirect("/reviewers/apply");
    }

    [HttpGet("/terms")]
    public IActionResult Terms() => RenderPolicy("terms");

    [HttpGet("/privacy")]
    public IActionResult Privacy() => RenderPolicy("privacy");

    [HttpGet("/ethics")]
    [HttpGet("/publication-ethics")]
    public IActionResult PublicationEthics() => RenderPolicy("ethics");

    [HttpGet("/peer-review")]
    public IActionResult PeerReview() => RenderPolicy("peer-review");

    [HttpGet("/open-access")]
    public IActionResult OpenAccess() => RenderPolicy("open-access");

    [HttpGet("/copyright")]
    [HttpGet("/copyright-and-licensing")]
    public IActionResult Copyright() => RenderPolicy("copyright");

    [HttpGet("/plagiarism")]
    [HttpGet("/research-integrity")]
    public IActionResult Plagiarism() => RenderPolicy("plagiarism");

    [HttpGet("/research-ethics")]
    public IActionResult ResearchEthics() => RenderPolicy("research-ethics");

    [HttpGet("/ai-use")]
    [HttpGet("/ai-use-and-disclosure")]
    public IActionResult AiUse() => RenderPolicy("ai-use");

    [HttpGet("/corrections")]
    [HttpGet("/corrections-and-retractions")]
    public IActionResult Corrections() => RenderPolicy("corrections");

    [HttpGet("/disclaimer")]
    public IActionResult Disclaimer() => RenderPolicy("disclaimer");

    [HttpGet("/accessibility")]
    public IActionResult Accessibility() => RenderPolicy("accessibility");

    private IActionResult RenderPolicy(string slug)
    {
        var page = PolicyPageCatalog.Get(slug);
        SetPage(page.Title, "Policies");
        ViewData["MetaDescription"] = page.Intro;
        ViewData["PolicyReviewNotice"] = "Draft outline — editorial and legal approval required before this page can be treated as journal policy.";
        return View("~/Views/Policy/Detail.cshtml", page);
    }

    [HttpGet("/contact")]
    public IActionResult Contact(string? subject)
    {
        SetPage("Contact Us", "About");
        ViewData["MetaDescription"] = "Contact the Journal of AI Law and Human Rights with questions, feedback, or collaboration enquiries.";
        var accountRequest = subject is "Account deactivation" or "Account deletion request";
        return View("~/Views/Contact/Index.cshtml", new ContactFormModel
        {
            Subject = accountRequest ? subject! : "",
            InquiryType = accountRequest ? "technical" : ""
        });
    }

    [HttpPost("/contact")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Contact(ContactFormModel model, CancellationToken cancellationToken)
    {
        SetPage("Contact Us", "About");
        ViewData["MetaDescription"] = "Contact the Journal of AI Law and Human Rights with questions, feedback, or collaboration enquiries.";
        if (!ModelState.IsValid)
        {
            return View("~/Views/Contact/Index.cshtml", model);
        }

        try
        {
            await _journal.InsertContactMessageAsync(new ContactMessage
            {
                Name = model.Name.Trim(),
                Email = model.Email.Trim(),
                InquiryType = model.InquiryType,
                Subject = model.Subject.Trim(),
                Message = model.Message.Trim(),
                ConsentAccepted = model.ConsentAccepted
            }, cancellationToken);
        }
        catch (InvalidOperationException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            return View("~/Views/Contact/Index.cshtml", model);
        }

        TempData["Success"] = "Thank you for taking the time to contact the journal.";
        return Redirect("/contact#send-message");
    }

    private void SetPage(string title, string activeNavigation)
    {
        ViewData["Title"] = title;
        ViewData["ActiveNavigation"] = activeNavigation;
    }

    private IActionResult ReviewerApplicationPage(ReviewerApplicationFormModel model)
    {
        SetReviewerApplicationPage();
        ViewData["ReviewerApplicationSuccess"] = TempData["ReviewerApplicationSuccess"];
        ViewData["ReviewerExpertiseOptions"] = ReviewerExpertiseOptions.All;
        ViewData["MaximumReviewerCvBytes"] = MaximumReviewerCvBytes;
        return View("~/Views/PublicForms/ReviewerApplication.cshtml", model);
    }

    private void SetReviewerApplicationPage()
    {
        SetPage("Apply as Reviewer", "About");
        ViewData["AuthScrollable"] = true;
        ViewData["MetaDescription"] =
            "Apply to join the Journal of AI Law and Human Rights reviewer community.";
    }

    private async Task DeleteReviewerCvAsync(string storageKey)
    {
        try
        {
            await _fileStorage.DeleteAsync(storageKey, CancellationToken.None);
        }
        catch (Exception exception) when (
            exception is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            _logger.LogCritical(
                "Unable to remove a CV after a failed reviewer application ({ExceptionType}).",
                exception.GetType().Name);
        }
    }

    private static string SafeUploadFileName(string fileName)
    {
        var leafName = Path.GetFileName(fileName.Replace('\\', '/'));
        var safeName = new string(leafName.Where(character => !char.IsControl(character)).Take(255).ToArray());
        return string.IsNullOrWhiteSpace(safeName) ? "reviewer-cv" : safeName;
    }
}
