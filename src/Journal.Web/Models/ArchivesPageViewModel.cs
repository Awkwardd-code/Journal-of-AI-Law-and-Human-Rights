using Journal.Core;

namespace Journal.Web.Models;

public sealed class ArchivesPageViewModel
{
    public IReadOnlyList<JournalIssue> Issues { get; init; } = [];
    public IReadOnlyList<JournalIssue> LatestIssues { get; init; } = [];
    public IReadOnlyList<Article> Articles { get; init; } = [];
    public IReadOnlyList<Article> SelectedDateArticles { get; init; } = [];
    public IReadOnlyList<int> Years { get; init; } = [];
    public IReadOnlyList<string> Volumes { get; init; } = [];
    public IReadOnlyDictionary<string, int> IssueArticleCounts { get; init; } = new Dictionary<string, int>();
    public IReadOnlyDictionary<int, int> CalendarArticleCounts { get; init; } = new Dictionary<int, int>();
    public string Query { get; init; } = "";
    public string Volume { get; init; } = "";
    public string Sort { get; init; } = "newest";
    public int? Year { get; init; }
    public int Page { get; init; } = 1;
    public int TotalPages { get; init; } = 1;
    public int AvailableIssueCount { get; init; }
    public int TotalIssueCount { get; init; }
    public DateTime CalendarMonth { get; init; }
    public DateTime? SelectedDate { get; init; }
    public bool IsDemoData { get; init; }
}

public static class ArchiveDemoData
{
    public static (IReadOnlyList<JournalIssue> Issues, IReadOnlyList<Article> Articles) Create()
    {
        var issues = new[]
        {
            Issue("demo-v4-i1", "volume-4-issue-1", "4", "1", "Foundations of AI Law and Human Rights", new DateTime(2024, 2, 1), "/images/topic-constitutional-law.svg"),
            Issue("demo-v4-i2", "volume-4-issue-2", "4", "2", "Data, Dignity, and Digital Rights", new DateTime(2024, 6, 15), "/images/topic-digital-rights.svg"),
            Issue("demo-v4-i3", "volume-4-issue-3", "4", "3", "Evidence and Accountability in Automated Systems", new DateTime(2024, 11, 30), "/images/topic-evidence-law.svg"),
            Issue("demo-v5-i1", "volume-5-issue-1", "5", "1", "Public Institutions in the Age of AI", new DateTime(2025, 3, 1), "/images/topic-constitutional-law.svg"),
            Issue("demo-v5-i2", "volume-5-issue-2", "5", "2", "Privacy, Power, and Predictive Technologies", new DateTime(2025, 7, 1), "/images/topic-digital-rights.svg"),
            Issue("demo-v5-i3", "volume-5-issue-3", "5", "3", "Climate Justice and Emerging Technology", new DateTime(2025, 11, 1), "/images/topic-environmental-law.svg"),
            Issue("demo-v6-i1", "volume-6-issue-1", "6", "1", "Due Process in Algorithmic Governance", new DateTime(2026, 3, 1), "/images/topic-evidence-law.svg"),
            Issue("demo-v6-i2", "volume-6-issue-2", "6", "2", "Human Rights by Design", new DateTime(2026, 8, 1), "/images/topic-digital-rights.svg"),
            Issue("demo-v6-i3", "volume-6-issue-3", "6", "3", "The Future of AI Accountability", new DateTime(2026, 12, 1), "/images/current-issue-cover.svg"),
            Issue("demo-v1-i1", "volume-1-issue-1", "1", "1", "Early Principles for Rights-Respecting Automation", new DateTime(2021, 2, 15), "/images/topic-constitutional-law.svg"),
            Issue("demo-v1-i2", "volume-1-issue-2", "1", "2", "Digital Identity and the Rule of Law", new DateTime(2021, 6, 15), "/images/topic-digital-rights.svg"),
            Issue("demo-v1-i3", "volume-1-issue-3", "1", "3", "Technology, Evidence, and Fair Hearings", new DateTime(2021, 11, 15), "/images/topic-evidence-law.svg"),
            Issue("demo-v2-i1", "volume-2-issue-1", "2", "1", "Equality and Automated Public Services", new DateTime(2022, 3, 1), "/images/topic-constitutional-law.svg"),
            Issue("demo-v2-i2", "volume-2-issue-2", "2", "2", "Privacy in Connected Societies", new DateTime(2022, 7, 1), "/images/topic-digital-rights.svg"),
            Issue("demo-v2-i3", "volume-2-issue-3", "2", "3", "Environmental Rights and Data Justice", new DateTime(2022, 12, 1), "/images/topic-environmental-law.svg"),
            Issue("demo-v3-i1", "volume-3-issue-1", "3", "1", "Courts, Algorithms, and Public Reason", new DateTime(2023, 3, 1), "/images/topic-evidence-law.svg"),
            Issue("demo-v3-i2", "volume-3-issue-2", "3", "2", "Human Agency in Automated Institutions", new DateTime(2023, 7, 1), "/images/topic-constitutional-law.svg"),
            Issue("demo-v3-i3", "volume-3-issue-3", "3", "3", "Platform Governance and Collective Rights", new DateTime(2023, 11, 1), "/images/topic-digital-rights.svg")
        };

        var articles = new[]
        {
            Article("demo-paper-001", issues[0], "Constitutional Limits on Automated Public Decisions", "Dr. Amara Okafor", "Constitutional Law", new DateTime(2024, 2, 12)),
            Article("demo-paper-002", issues[0], "The Right to Explanation in Administrative AI", "Professor Elias Rahman", "AI Governance", new DateTime(2024, 2, 24)),
            Article("demo-paper-003", issues[1], "Data Protection as a Human Rights Safeguard", "Dr. Lina Haddad", "Digital Rights", new DateTime(2024, 6, 18)),
            Article("demo-paper-004", issues[1], "Cross-Border Data Flows and the Public Interest", "Maya Chen", "Data Protection", new DateTime(2024, 6, 27)),
            Article("demo-paper-005", issues[2], "Digital Evidence and the Duty of Disclosure", "Dr. Jonah Mensah", "Evidence Law", new DateTime(2024, 11, 8)),
            Article("demo-paper-006", issues[2], "Auditing Risk Scores in Criminal Proceedings", "Priya Raman", "Evidence Law", new DateTime(2024, 11, 21)),
            Article("demo-paper-007", issues[3], "Equality Before the Algorithm", "Professor Nadia Ali", "Human Rights", new DateTime(2025, 3, 9)),
            Article("demo-paper-008", issues[3], "Public Procurement Rules for High-Risk AI", "Dr. Samuel Brooks", "AI Governance", new DateTime(2025, 3, 23)),
            Article("demo-paper-009", issues[4], "Biometrics, Consent, and the Right to Privacy", "Aisha Bello", "Digital Rights", new DateTime(2025, 7, 7)),
            Article("demo-paper-010", issues[4], "Regulating Predictive Systems in the Workplace", "Dr. Tomas Silva", "Labour Rights", new DateTime(2025, 7, 22)),
            Article("demo-paper-011", issues[5], "Environmental Monitoring and Indigenous Data Rights", "Professor Elise Laurent", "Environmental Law", new DateTime(2025, 11, 6)),
            Article("demo-paper-012", issues[5], "Climate Models, Public Reasons, and Accountability", "Noah Williams", "Environmental Law", new DateTime(2025, 11, 19)),
            Article("demo-paper-013", issues[6], "Procedural Fairness in Automated Public Services", "Dr. Priya Raman", "Administrative Law", new DateTime(2026, 3, 5)),
            Article("demo-paper-014", issues[6], "Meaningful Review of Algorithmic Evidence", "Dr. Jonah Mensah", "Evidence Law", new DateTime(2026, 3, 22)),
            Article("demo-paper-015", issues[7], "Human Rights Impact Assessments for Generative AI", "Professor Lina Haddad", "Human Rights", new DateTime(2026, 8, 11)),
            Article("demo-paper-016", issues[7], "Designing Accessible AI Complaint Systems", "Maya Chen", "Digital Rights", new DateTime(2026, 8, 26)),
            Article("demo-paper-017", issues[8], "Who Is Accountable for an AI-Assisted Decision?", "Dr. Amara Okafor", "AI Governance", new DateTime(2026, 12, 4)),
            Article("demo-paper-018", issues[8], "Collective Redress for Algorithmic Harms", "Professor Elias Rahman", "Human Rights", new DateTime(2026, 12, 12)),
            Article("demo-paper-037", issues[8], "Reason-Giving Duties in Automated Public Services", "Dr. Priya Raman", "Administrative Law", new DateTime(2026, 12, 3),
                doi: "10.9999/jailhr.2026.03.001", keywords: ["administrative law", "automated decisions", "reasons"]),
            Article("demo-paper-038", issues[8], "Collective Remedies for Algorithmic Harms", "Professor Elias Rahman", "Human Rights", new DateTime(2026, 12, 6),
                doi: "10.9999/jailhr.2026.03.002", keywords: ["collective redress", "algorithmic harms", "human rights"]),
            Article("demo-paper-039", issues[8], "Human Rights Impact Assessments for Foundation Models", "Professor Lina Haddad", "Digital Rights", new DateTime(2026, 12, 8),
                doi: "10.9999/jailhr.2026.03.003", keywords: ["foundation models", "impact assessment", "digital rights"],
                isFeatured: true, isEditorsSelection: true),
            Article("demo-paper-040", issues[8], "Biometric Borders and the Right to Privacy", "Maya Chen", "Digital Rights", new DateTime(2026, 12, 10),
                doi: "10.9999/jailhr.2026.03.004", keywords: ["biometrics", "border systems", "privacy"]),
            Article("demo-paper-041", issues[8], "Auditing Algorithmic Evidence in High-Stakes Proceedings", "Dr. Jonah Mensah", "Evidence Law", new DateTime(2026, 12, 14),
                doi: "10.9999/jailhr.2026.03.005", keywords: ["algorithmic evidence", "auditing", "fair trial"],
                isFeatured: true),
            Article("demo-paper-042", issues[8], "Labour Rights and Automated Workplace Decisions", "Dr. Tomas Silva", "Labour Rights", new DateTime(2026, 12, 17),
                doi: "10.9999/jailhr.2026.03.006", keywords: ["labour rights", "automated decisions", "workplace"]),
            Article("demo-paper-019", issues[9], "Human Dignity as a Limit on Automated Administration", "Dr. Leila Mensah", "Human Rights", new DateTime(2021, 2, 22)),
            Article("demo-paper-020", issues[9], "Public Law Principles for Algorithmic Systems", "Professor David Kim", "Administrative Law", new DateTime(2021, 2, 26)),
            Article("demo-paper-021", issues[10], "Digital Identity, Equality, and Access to Services", "Mariam Yusuf", "Digital Rights", new DateTime(2021, 6, 21)),
            Article("demo-paper-022", issues[10], "Legal Recognition in a Datafied State", "Dr. Peter Novak", "Constitutional Law", new DateTime(2021, 6, 28)),
            Article("demo-paper-023", issues[11], "Admissibility of Machine-Generated Evidence", "Dr. Zoe Clarke", "Evidence Law", new DateTime(2021, 11, 19)),
            Article("demo-paper-024", issues[11], "Procedural Safeguards for Digital Investigations", "Omar Rahman", "Evidence Law", new DateTime(2021, 11, 25)),
            Article("demo-paper-025", issues[12], "Equal Protection in Automated Welfare Decisions", "Professor Nadia Ali", "Human Rights", new DateTime(2022, 3, 8)),
            Article("demo-paper-026", issues[12], "Public Sector AI Procurement and Accountability", "Dr. Samuel Brooks", "AI Governance", new DateTime(2022, 3, 24)),
            Article("demo-paper-027", issues[13], "Consent and Control in the Internet of Things", "Aisha Bello", "Data Protection", new DateTime(2022, 7, 12)),
            Article("demo-paper-028", issues[13], "Children's Rights in Predictive Services", "Dr. Tomas Silva", "Human Rights", new DateTime(2022, 7, 27)),
            Article("demo-paper-029", issues[14], "Environmental Data as a Public Good", "Professor Elise Laurent", "Environmental Law", new DateTime(2022, 12, 9)),
            Article("demo-paper-030", issues[14], "Climate Adaptation Algorithms and Community Rights", "Noah Williams", "Environmental Law", new DateTime(2022, 12, 19)),
            Article("demo-paper-031", issues[15], "Reason-Giving Duties for Algorithmic Decisions", "Dr. Priya Raman", "Administrative Law", new DateTime(2023, 3, 10)),
            Article("demo-paper-032", issues[15], "Judicial Review of Automated Risk Assessments", "Dr. Jonah Mensah", "Evidence Law", new DateTime(2023, 3, 22)),
            Article("demo-paper-033", issues[16], "Human Oversight and Meaningful Intervention", "Maya Chen", "AI Governance", new DateTime(2023, 7, 9)),
            Article("demo-paper-034", issues[16], "Accessible Remedies for Automated Decisions", "Dr. Leila Mensah", "Human Rights", new DateTime(2023, 7, 24)),
            Article("demo-paper-035", issues[17], "Collective Data Rights and Platform Power", "Professor Elias Rahman", "Digital Rights", new DateTime(2023, 11, 7)),
            Article("demo-paper-036", issues[17], "Competition Law as an AI Accountability Tool", "Dr. Peter Novak", "Technology Law", new DateTime(2023, 11, 23))
        };

        return (issues, articles);
    }

    private static JournalIssue Issue(
        string id,
        string slug,
        string volume,
        string issueNumber,
        string title,
        DateTime published,
        string coverImageUrl) =>
        new()
        {
            Id = id,
            Slug = slug,
            Volume = volume,
            IssueNumber = issueNumber,
            Title = title,
            CoverImageUrl = coverImageUrl,
            Description = $"A preview collection exploring {title.ToLowerInvariant()} through legal scholarship and human-rights analysis.",
            PublicationDate = published,
            IsCurrent = id == "demo-v6-i3",
            CreatedAtUtc = published
        };

    private static Article Article(
        string id,
        JournalIssue issue,
        string title,
        string author,
        string category,
        DateTime published,
        string? doi = null,
        string[]? keywords = null,
        bool isFeatured = false,
        bool isEditorsSelection = false) =>
        new()
        {
            Id = id,
            Slug = id,
            Title = title,
            Abstract = $"This preview article examines {title.ToLowerInvariant()} and considers practical safeguards for rights-respecting technology governance.",
            Category = category,
            ArticleType = "Research Article",
            Doi = doi,
            Keywords = keywords ?? [],
            AuthorNames = [author],
            IssueId = issue.Id,
            PublicationDate = published,
            IsPublished = true,
            IsFeatured = isFeatured,
            IsEditorsSelection = isEditorsSelection,
            CreatedAtUtc = published
        };
}
