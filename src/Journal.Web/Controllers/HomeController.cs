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
        var authors = await _journal.GetAuthorsAsync(cancellationToken);
        var isSampleContent = articles.Count == 0;
        var isSampleAuthor = authors.Count == 0 && isSampleContent;
        if (isSampleContent)
        {
            articles = CreateSampleArticles();
        }

        if (isSampleAuthor)
        {
            authors = CreateSampleAuthors();
        }

        ViewData["IsSampleContent"] = isSampleContent;
        ViewData["IsSampleAuthor"] = isSampleAuthor;
        ViewData["Authors"] = authors;
        return View(articles);
    }

    private static List<Author> CreateSampleAuthors() =>
    [
        new()
        {
            Id = "sample-featured-author",
            Name = "Illustrative Contributor",
            Slug = "illustrative-contributor",
            ResearchInterests =
            [
                "Constitutional Law",
                "Digital Rights",
                "Environmental Law",
                "Evidence Law",
                "Privacy Law"
            ]
        }
    ];

    private static List<Article> CreateSampleArticles() =>
    [
        new()
        {
            Id = "sample-digital-evidence",
            Title = "Digital Evidence Provenance and Chain of Custody",
            Slug = "sample-digital-evidence-provenance",
            Abstract = "A procedural analysis of preserving and challenging digital evidence, including metadata, forensic methods, disclosure, and proportionality in collection.",
            CoverImageUrl = "/images/topic-evidence-law.svg",
            Category = "Evidence Law",
            ArticleType = "Illustrative sample",
            AuthorIds = ["sample-featured-author"],
            AuthorNames = ["Illustrative Contributor"],
            IsFeatured = true,
            IsEditorsSelection = true
        },
        new()
        {
            Id = "sample-content-moderation",
            Title = "Content Moderation, Procedural Fairness, and Digital Rights",
            Slug = "sample-content-moderation",
            Abstract = "How transparent procedures and meaningful appeals can support rights-respecting content moderation.",
            CoverImageUrl = "/images/topic-digital-rights.svg",
            Category = "Digital Rights",
            ArticleType = "Illustrative sample",
            AuthorIds = ["sample-featured-author"],
            AuthorNames = ["Illustrative Contributor"]
        },
        new()
        {
            Id = "sample-climate-due-diligence",
            Title = "Climate Due Diligence and Corporate Accountability",
            Slug = "sample-climate-due-diligence",
            Abstract = "An overview of emerging legal approaches to climate risk, corporate responsibility, and due diligence.",
            CoverImageUrl = "/images/topic-environmental-law.svg",
            Category = "Environmental Law",
            ArticleType = "Illustrative sample",
            AuthorIds = ["sample-featured-author"],
            AuthorNames = ["Illustrative Contributor"]
        },
        new()
        {
            Id = "sample-biometric-governance",
            Title = "Biometric Data Governance and Privacy by Design",
            Slug = "sample-biometric-governance",
            Abstract = "Examining safeguards for biometric systems through necessity, proportionality, and privacy-by-design principles.",
            CoverImageUrl = "/images/topic-digital-rights.svg",
            Category = "Privacy Law",
            ArticleType = "Illustrative sample",
            AuthorIds = ["sample-featured-author"],
            AuthorNames = ["Illustrative Contributor"]
        },
        new()
        {
            Id = "sample-emergency-powers",
            Title = "Emergency Powers and Constitutional Safeguards",
            Slug = "sample-emergency-powers",
            Abstract = "A comparative look at legislative oversight, judicial review, and rights protections during emergencies.",
            CoverImageUrl = "/images/topic-constitutional-law.svg",
            Category = "Constitutional Law",
            ArticleType = "Illustrative sample",
            AuthorIds = ["sample-featured-author"],
            AuthorNames = ["Illustrative Contributor"]
        }
    ];
}
