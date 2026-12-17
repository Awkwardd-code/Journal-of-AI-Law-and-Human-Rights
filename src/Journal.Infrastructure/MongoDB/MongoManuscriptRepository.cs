using Journal.Core;
using Microsoft.Extensions.Options;
using MongoDB.Bson;
using MongoDB.Driver;
using System.Text.RegularExpressions;

namespace Journal.Infrastructure.MongoDB;

public sealed class MongoManuscriptRepository : IManuscriptRepository
{
    private readonly IMongoCollection<ManuscriptSubmission> _submissions;
    private readonly MongoIndexConfiguration _indexes;
    private readonly MongoDbContext _context;
    private readonly SemaphoreSlim _indexLock = new(1, 1);
    private bool _indexesReady;

    public MongoManuscriptRepository(
        MongoDbContext context,
        MongoIndexConfiguration indexes,
        IOptions<MongoDbSettings> settings)
    {
        _context = context;
        _indexes = indexes;
        var collectionName = settings.Value.Collections.TryGetValue("Submissions", out var configured)
            && !string.IsNullOrWhiteSpace(configured)
            ? configured
            : "submissions";
        _submissions = context.GetCollection<ManuscriptSubmission>(collectionName);
    }

    public async Task CreateAsync(ManuscriptSubmission submission, CancellationToken cancellationToken = default)
    {
        await EnsureIndexesAsync(cancellationToken);
        try
        {
            await _submissions.InsertOneAsync(submission, cancellationToken: cancellationToken);
        }
        catch (MongoWriteException exception) when (exception.WriteError?.Category == ServerErrorCategory.DuplicateKey)
        {
            throw new InvalidOperationException("A submission with this reference number already exists.", exception);
        }
        catch (MongoException exception)
        {
            throw new InvalidOperationException("Manuscript data is currently unavailable.", exception);
        }
    }

    public async Task<ManuscriptSubmission?> FindByIdAsync(
        string id,
        CancellationToken cancellationToken = default)
    {
        await EnsureIndexesAsync(cancellationToken);
        try
        {
            var submission = await _submissions.Find(item => item.Id == id)
                .FirstOrDefaultAsync(cancellationToken);
            return submission is null ? null : HideReviewerDrafts(submission);
        }
        catch (MongoException exception)
        {
            throw new InvalidOperationException("Manuscript data is currently unavailable.", exception);
        }
    }

    public Task<ManuscriptSubmissionPage> GetForAuthorAsync(
        string authorId,
        ManuscriptSubmissionQuery query,
        CancellationToken cancellationToken = default) =>
        FindPageAsync(Builders<ManuscriptSubmission>.Filter.And(
                Builders<ManuscriptSubmission>.Filter.Eq(item => item.OwnerUserId, authorId),
                Builders<ManuscriptSubmission>.Filter.Ne(item => item.IsDemo, true)),
            query, cancellationToken);

    public Task<ManuscriptSubmissionPage> GetForEditorialAsync(
        ManuscriptSubmissionQuery query,
        CancellationToken cancellationToken = default) =>
        FindPageAsync(Builders<ManuscriptSubmission>.Filter.Ne(item => item.IsDemo, true), query, cancellationToken);

    public async Task<ManuscriptSubmissionCounts> GetCountsAsync(
        string? authorId = null,
        CancellationToken cancellationToken = default)
    {
        await EnsureIndexesAsync(cancellationToken);
        var filters = new List<FilterDefinition<ManuscriptSubmission>>
        {
            Builders<ManuscriptSubmission>.Filter.Ne(item => item.IsDemo, true)
        };
        if (!string.IsNullOrWhiteSpace(authorId))
        {
            filters.Add(Builders<ManuscriptSubmission>.Filter.Eq(item => item.OwnerUserId, authorId));
        }

        var baseFilter = filters.Count == 0
            ? Builders<ManuscriptSubmission>.Filter.Empty
            : Builders<ManuscriptSubmission>.Filter.And(filters);
        try
        {
            var total = await _submissions.CountDocumentsAsync(baseFilter, cancellationToken: cancellationToken);
            var statuses = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var status in new[]
                     {
                         "Submitted", "Initial Screening", "Under Review", "Revision Required",
                         "Returned to Author", "Accepted", "Rejected", "Published"
                     })
            {
                var statusFilter = Builders<ManuscriptSubmission>.Filter.And(
                    baseFilter,
                    Builders<ManuscriptSubmission>.Filter.Eq(item => item.Status, status));
                statuses[status] = checked((int)await _submissions.CountDocumentsAsync(
                    statusFilter, cancellationToken: cancellationToken));
            }

            return new ManuscriptSubmissionCounts
            {
                Total = checked((int)total),
                Submitted = statuses["Submitted"],
                InitialScreening = statuses["Initial Screening"],
                UnderReview = statuses["Under Review"],
                RevisionRequired = statuses["Revision Required"],
                ReturnedToAuthor = statuses["Returned to Author"],
                Accepted = statuses["Accepted"],
                Rejected = statuses["Rejected"],
                Published = statuses["Published"]
            };
        }
        catch (MongoException exception)
        {
            throw new InvalidOperationException("Manuscript data is currently unavailable.", exception);
        }
    }

    public async Task<List<ManuscriptSubmission>> GetRecentForEditorialAsync(
        int limit,
        CancellationToken cancellationToken = default)
    {
        await EnsureIndexesAsync(cancellationToken);
        limit = Math.Clamp(limit, 1, 100);
        try
        {
            var submissions = await _submissions.Find(Builders<ManuscriptSubmission>.Filter.Ne(item => item.IsDemo, true))
                .SortByDescending(item => item.SubmittedAtUtc)
                .Limit(limit)
                .ToListAsync(cancellationToken);
            return submissions.Select(HideReviewerDrafts).ToList();
        }
        catch (MongoException exception)
        {
            throw new InvalidOperationException("Manuscript data is currently unavailable.", exception);
        }
    }

    public async Task<bool> TryCompleteScreeningAsync(
        string submissionId,
        string expectedStatus,
        string nextStatus,
        ManuscriptWorkflowEvent workflowEvent,
        CancellationToken cancellationToken = default)
    {
        if (expectedStatus is not ("Submitted" or "Initial Screening") ||
            nextStatus is not ("Under Review" or "Returned to Author" or "Rejected") ||
            string.IsNullOrWhiteSpace(workflowEvent.ActorUserId) ||
            !string.Equals(workflowEvent.ActorRole, "Editor", StringComparison.Ordinal))
        {
            throw new ArgumentException("The screening transition is not permitted.");
        }

        await EnsureIndexesAsync(cancellationToken);
        var filter = Builders<ManuscriptSubmission>.Filter.And(
            Builders<ManuscriptSubmission>.Filter.Eq(item => item.Id, submissionId),
            Builders<ManuscriptSubmission>.Filter.Eq(item => item.Status, expectedStatus),
            Builders<ManuscriptSubmission>.Filter.Eq(item => item.IsDemo, false));
        var update = Builders<ManuscriptSubmission>.Update
            .Set(item => item.Status, nextStatus)
            .Set(item => item.LastUpdatedAtUtc, workflowEvent.CreatedAtUtc)
            .Push(item => item.WorkflowHistory, workflowEvent);
        if (!string.IsNullOrWhiteSpace(workflowEvent.AuthorMessage))
        {
            update = update.Set(item => item.LatestAuthorMessage, workflowEvent.AuthorMessage);
        }
        try
        {
            var result = await _submissions.UpdateOneAsync(filter, update, cancellationToken: cancellationToken);
            return result.ModifiedCount == 1;
        }
        catch (MongoException exception)
        {
            throw new InvalidOperationException("The screening decision could not be saved.", exception);
        }
    }

    public async Task<bool> TryAssignReviewerAsync(
        string submissionId,
        string reviewerUserId,
        string editorUserId,
        string reviewerDisplayName,
        string reviewerEmail,
        bool anonymizationConfirmed,
        DateTime deadlineUtc,
        DateTime assignedAtUtc,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(submissionId) ||
            string.IsNullOrWhiteSpace(reviewerUserId) ||
            string.IsNullOrWhiteSpace(editorUserId) ||
        reviewerUserId == editorUserId ||
        string.IsNullOrWhiteSpace(reviewerDisplayName) ||
        string.IsNullOrWhiteSpace(reviewerEmail) ||
        !anonymizationConfirmed ||
            deadlineUtc.Kind != DateTimeKind.Utc ||
            assignedAtUtc.Kind != DateTimeKind.Utc ||
            deadlineUtc <= assignedAtUtc)
        {
            throw new ArgumentException("The reviewer assignment details are invalid.");
        }

        await EnsureIndexesAsync(cancellationToken);
        var assignment = new ManuscriptReviewerAssignment
        {
            ReviewerUserId = reviewerUserId,
            ReviewerDisplayName = reviewerDisplayName.Trim(),
            ReviewerEmail = reviewerEmail.Trim(),
            AssignedByUserId = editorUserId,
            AssignedAtUtc = assignedAtUtc,
            DeadlineUtc = deadlineUtc,
            Status = "Invited"
        };
        var workflowEvent = new ManuscriptWorkflowEvent
        {
            ActorUserId = editorUserId,
            ActorRole = "Editor",
            Action = "Reviewer invitation created",
            CreatedAtUtc = assignedAtUtc
        };
        var filter = Builders<ManuscriptSubmission>.Filter.And(
            Builders<ManuscriptSubmission>.Filter.Eq(item => item.Id, submissionId),
            Builders<ManuscriptSubmission>.Filter.Eq(item => item.Status, "Under Review"),
            Builders<ManuscriptSubmission>.Filter.Ne(item => item.OwnerUserId, reviewerUserId),
            Builders<ManuscriptSubmission>.Filter.Ne(item => item.IsDemo, true),
            Builders<ManuscriptSubmission>.Filter.Not(
                Builders<ManuscriptSubmission>.Filter.ElemMatch(
                    item => item.ReviewerAssignments,
                    existing => existing.ReviewerUserId == reviewerUserId)));
        var update = Builders<ManuscriptSubmission>.Update
            .Push(item => item.ReviewerAssignments, assignment)
            .Push(item => item.WorkflowHistory, workflowEvent)
            .Set(item => item.ReviewFileAnonymized, true)
            .Set(item => item.LastUpdatedAtUtc, assignedAtUtc);
        try
        {
            var result = await _submissions.UpdateOneAsync(filter, update, cancellationToken: cancellationToken);
            return result.ModifiedCount == 1;
        }
        catch (MongoException exception)
        {
            throw new InvalidOperationException("The reviewer assignment could not be saved.", exception);
        }
    }

    public async Task<ReviewerAssignmentPage> GetForReviewerAsync(
        string reviewerUserId,
        ReviewerAssignmentQuery query,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(reviewerUserId))
        {
            throw new ArgumentException("A reviewer identity is required.", nameof(reviewerUserId));
        }

        await EnsureIndexesAsync(cancellationToken);
        var assignmentFilter = Builders<ManuscriptReviewerAssignment>.Filter.Eq(
            assignment => assignment.ReviewerUserId, reviewerUserId);
        if (!string.IsNullOrWhiteSpace(query.Status))
        {
            assignmentFilter &= Builders<ManuscriptReviewerAssignment>.Filter.Eq(
                assignment => assignment.Status, query.Status.Trim());
        }

        var filter = Builders<ManuscriptSubmission>.Filter.And(
            Builders<ManuscriptSubmission>.Filter.Ne(item => item.IsDemo, true),
            Builders<ManuscriptSubmission>.Filter.ElemMatch(
                item => item.ReviewerAssignments, assignmentFilter));
        var page = Math.Clamp(query.Page, 1, 1_000_000);
        var pageSize = Math.Clamp(query.PageSize, 1, 100);
        try
        {
            var total = await _submissions.CountDocumentsAsync(filter, cancellationToken: cancellationToken);
            var submissions = await _submissions.Find(filter)
                .SortByDescending(item => item.SubmittedAtUtc)
                .Skip((page - 1) * pageSize)
                .Limit(pageSize)
                .ToListAsync(cancellationToken);
            var items = submissions
                .SelectMany(item => item.ReviewerAssignments
                    .Where(assignment =>
                        assignment.ReviewerUserId == reviewerUserId &&
                        (string.IsNullOrWhiteSpace(query.Status) ||
                         assignment.Status == query.Status.Trim()))
                    .Select(assignment => ToReviewerSummary(item, assignment)))
                .ToList();
            return new ReviewerAssignmentPage
            {
                Items = items,
                TotalCount = checked((int)total)
            };
        }
        catch (MongoException exception)
        {
            throw new InvalidOperationException("Reviewer assignment data is currently unavailable.", exception);
        }
    }

    public async Task<ReviewerAssignmentDetails?> FindForReviewerAsync(
        string submissionId,
        string reviewerUserId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(submissionId) || string.IsNullOrWhiteSpace(reviewerUserId))
        {
            return null;
        }

        await EnsureIndexesAsync(cancellationToken);
        var filter = Builders<ManuscriptSubmission>.Filter.And(
            Builders<ManuscriptSubmission>.Filter.Eq(item => item.Id, submissionId),
            Builders<ManuscriptSubmission>.Filter.Ne(item => item.IsDemo, true),
            Builders<ManuscriptSubmission>.Filter.ElemMatch(
                item => item.ReviewerAssignments,
                assignment => assignment.ReviewerUserId == reviewerUserId));
        try
        {
            var submission = await _submissions.Find(filter).FirstOrDefaultAsync(cancellationToken);
            var assignment = submission?.ReviewerAssignments
                .FirstOrDefault(item => item.ReviewerUserId == reviewerUserId);
            if (submission is null || assignment is null)
            {
                return null;
            }

            var details = ToReviewerSummary(submission, assignment);
            return new ReviewerAssignmentDetails
            {
                SubmissionId = details.SubmissionId,
                ReferenceNumber = details.ReferenceNumber,
                Title = details.Title,
                Abstract = details.Abstract,
                ResearchArea = details.ResearchArea,
                ManuscriptFileName = details.ManuscriptFileName,
                AssignmentStatus = details.AssignmentStatus,
                AssignedAtUtc = details.AssignedAtUtc,
                DeadlineUtc = details.DeadlineUtc,
                ReviewSubmittedAtUtc = details.ReviewSubmittedAtUtc,
                Recommendation = details.Recommendation,
                ManuscriptFilePath = submission.ManuscriptFilePath,
                Summary = assignment.Summary,
                AuthorComments = assignment.AuthorComments,
                ConfidentialComments = assignment.ConfidentialComments,
                Draft = assignment.Draft,
                ReviewVersions = assignment.ReviewVersions,
                EvaluationCriteria = assignment.EvaluationCriteria,
                Issues = assignment.Issues
            };
        }
        catch (MongoException exception)
        {
            throw new InvalidOperationException("Reviewer assignment data is currently unavailable.", exception);
        }
    }

    public async Task<bool> TryRespondToReviewInvitationAsync(
        string submissionId,
        string reviewerUserId,
        bool accept,
        DateTime respondedAtUtc,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(submissionId) ||
            string.IsNullOrWhiteSpace(reviewerUserId) ||
            respondedAtUtc.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("The invitation response is invalid.");
        }

        await EnsureIndexesAsync(cancellationToken);
        var nextStatus = accept ? "Accepted" : "Declined";
        var filter = Builders<ManuscriptSubmission>.Filter.And(
            Builders<ManuscriptSubmission>.Filter.Eq(item => item.Id, submissionId),
            Builders<ManuscriptSubmission>.Filter.Ne(item => item.IsDemo, true),
            Builders<ManuscriptSubmission>.Filter.ElemMatch(
                item => item.ReviewerAssignments,
                assignment => assignment.ReviewerUserId == reviewerUserId && assignment.Status == "Invited"));
        var update = Builders<ManuscriptSubmission>.Update
            .Set("ReviewerAssignments.$[assignment].Status", nextStatus)
            .Set("ReviewerAssignments.$[assignment].RespondedAtUtc", respondedAtUtc)
            .Set(item => item.LastUpdatedAtUtc, respondedAtUtc)
            .Push(item => item.WorkflowHistory, new ManuscriptWorkflowEvent
            {
                ActorUserId = reviewerUserId,
                ActorRole = "Reviewer",
                Action = accept ? "Review invitation accepted" : "Review invitation declined",
                CreatedAtUtc = respondedAtUtc
            });
        var options = new UpdateOptions
        {
            ArrayFilters =
            [
                new BsonDocumentArrayFilterDefinition<BsonDocument>(
                    new BsonDocument("assignment.ReviewerUserId", reviewerUserId)
                        .Add("assignment.Status", "Invited"))
            ]
        };
        try
        {
            var result = await _submissions.UpdateOneAsync(filter, update, options, cancellationToken);
            return result.ModifiedCount == 1;
        }
        catch (MongoException exception)
        {
            throw new InvalidOperationException("The reviewer response could not be saved.", exception);
        }
    }

    public async Task<bool> TrySaveReviewDraftAsync(
        string submissionId,
        string reviewerUserId,
        ReviewerReviewDraft draft,
        DateTime savedAtUtc,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(draft);
        if (string.IsNullOrWhiteSpace(submissionId) ||
            string.IsNullOrWhiteSpace(reviewerUserId) ||
            savedAtUtc.Kind != DateTimeKind.Utc ||
            !IsValidReviewDraft(draft))
        {
            throw new ArgumentException("The review draft is invalid.");
        }

        draft = NormalizeReviewDraft(draft, savedAtUtc);
        await EnsureIndexesAsync(cancellationToken);
        var filter = Builders<ManuscriptSubmission>.Filter.And(
            Builders<ManuscriptSubmission>.Filter.Eq(item => item.Id, submissionId),
            Builders<ManuscriptSubmission>.Filter.Ne(item => item.IsDemo, true),
            Builders<ManuscriptSubmission>.Filter.ElemMatch(
                item => item.ReviewerAssignments,
                assignment => assignment.ReviewerUserId == reviewerUserId &&
                              (assignment.Status == "Accepted" || assignment.Status == "InProgress")));
        var update = Builders<ManuscriptSubmission>.Update
            .Set("ReviewerAssignments.$[assignment].Status", "InProgress")
            .Set("ReviewerAssignments.$[assignment].Draft", draft)
            .Set(item => item.LastUpdatedAtUtc, savedAtUtc);
        var options = new UpdateOptions
        {
            ArrayFilters =
            [
                new BsonDocumentArrayFilterDefinition<BsonDocument>(
                    new BsonDocument("assignment.ReviewerUserId", reviewerUserId)
                        .Add("assignment.Status", new BsonDocument("$in", new BsonArray { "Accepted", "InProgress" })))
            ]
        };
        try
        {
            var result = await _submissions.UpdateOneAsync(filter, update, options, cancellationToken);
            return result.ModifiedCount == 1;
        }
        catch (MongoException exception)
        {
            throw new InvalidOperationException("The review draft could not be saved.", exception);
        }
    }

    public async Task<bool> TrySubmitReviewAsync(
        string submissionId,
        string reviewerUserId,
        ManuscriptReviewerAssignment review,
        DateTime submittedAtUtc,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(review);
        if (string.IsNullOrWhiteSpace(submissionId) ||
            string.IsNullOrWhiteSpace(reviewerUserId) ||
            submittedAtUtc.Kind != DateTimeKind.Utc ||
            string.IsNullOrWhiteSpace(review.Recommendation) ||
            !ReviewerReviewScale.Recommendations.Contains(review.Recommendation, StringComparer.Ordinal) ||
            string.IsNullOrWhiteSpace(review.Summary) ||
            string.IsNullOrWhiteSpace(review.AuthorComments) ||
            review.EvaluationCriteria is null ||
            review.Issues is null ||
            !HasCompleteEvaluationCriteria(review.EvaluationCriteria) ||
            !HasValidIssues(review.Issues))
        {
            throw new ArgumentException("The review is incomplete or invalid.");
        }

        await EnsureIndexesAsync(cancellationToken);
        var filter = Builders<ManuscriptSubmission>.Filter.And(
            Builders<ManuscriptSubmission>.Filter.Eq(item => item.Id, submissionId),
            Builders<ManuscriptSubmission>.Filter.Ne(item => item.IsDemo, true),
            Builders<ManuscriptSubmission>.Filter.ElemMatch(
                item => item.ReviewerAssignments,
                assignment => assignment.ReviewerUserId == reviewerUserId &&
                              (assignment.Status == "Accepted" || assignment.Status == "InProgress")));
        var reviewVersion = new ReviewerReviewVersion
        {
            Version = 1,
            SubmittedAtUtc = submittedAtUtc,
            Recommendation = review.Recommendation.Trim(),
            Summary = review.Summary.Trim(),
            AuthorComments = review.AuthorComments.Trim(),
            ConfidentialComments = review.ConfidentialComments?.Trim() ?? "",
            EvaluationCriteria = review.EvaluationCriteria,
            Issues = review.Issues
        };
        var update = Builders<ManuscriptSubmission>.Update
            .Set("ReviewerAssignments.$[assignment].Status", "Completed")
            .Set("ReviewerAssignments.$[assignment].ReviewSubmittedAtUtc", submittedAtUtc)
            .Set("ReviewerAssignments.$[assignment].Recommendation", review.Recommendation)
            .Set("ReviewerAssignments.$[assignment].Summary", review.Summary.Trim())
            .Set("ReviewerAssignments.$[assignment].AuthorComments", review.AuthorComments.Trim())
            .Set("ReviewerAssignments.$[assignment].ConfidentialComments", review.ConfidentialComments?.Trim() ?? "")
            .Set("ReviewerAssignments.$[assignment].EvaluationCriteria", review.EvaluationCriteria)
            .Set("ReviewerAssignments.$[assignment].Issues", review.Issues)
            .Unset("ReviewerAssignments.$[assignment].Draft")
            .Push("ReviewerAssignments.$[assignment].ReviewVersions", reviewVersion)
            .Set(item => item.LastUpdatedAtUtc, submittedAtUtc)
            .Push(item => item.WorkflowHistory, new ManuscriptWorkflowEvent
            {
                ActorUserId = reviewerUserId,
                ActorRole = "Reviewer",
                Action = "Peer review submitted",
                CreatedAtUtc = submittedAtUtc
            });
        var options = new UpdateOptions
        {
            ArrayFilters =
            [
                new BsonDocumentArrayFilterDefinition<BsonDocument>(
                    new BsonDocument("assignment.ReviewerUserId", reviewerUserId)
                        .Add("assignment.Status", new BsonDocument("$in", new BsonArray { "Accepted", "InProgress" })))
            ]
        };
        try
        {
            var result = await _submissions.UpdateOneAsync(filter, update, options, cancellationToken);
            return result.ModifiedCount == 1;
        }
        catch (MongoException exception)
        {
            throw new InvalidOperationException("The reviewer report could not be saved.", exception);
        }
    }

    private static bool IsValidReviewDraft(ReviewerReviewDraft draft) =>
        (string.IsNullOrWhiteSpace(draft.Recommendation) ||
         ReviewerReviewScale.Recommendations.Contains(draft.Recommendation, StringComparer.Ordinal)) &&
        (draft.Summary?.Length ?? 0) <= 5000 &&
        (draft.AuthorComments?.Length ?? 0) <= 5000 &&
        (draft.ConfidentialComments?.Length ?? 0) <= 5000 &&
        draft.EvaluationCriteria.Count <= ReviewerReviewScale.Criteria.Count &&
        draft.EvaluationCriteria.All(item =>
            ReviewerReviewScale.Criteria.Contains(item.Criterion, StringComparer.Ordinal) &&
            (string.IsNullOrWhiteSpace(item.Rating) ||
             ReviewerReviewScale.Ratings.Contains(item.Rating, StringComparer.Ordinal))) &&
        draft.EvaluationCriteria.Select(item => item.Criterion).Distinct(StringComparer.Ordinal).Count() ==
        draft.EvaluationCriteria.Count &&
        draft.Issues.Count <= 20 &&
        draft.Issues.All(IsValidIssueDraft);

    private static bool HasCompleteEvaluationCriteria(IReadOnlyCollection<ReviewerCriterionRating> ratings) =>
        ratings.Count == ReviewerReviewScale.Criteria.Count &&
        ReviewerReviewScale.Criteria.All(criterion =>
            ratings.Count(item => item.Criterion == criterion &&
                                  ReviewerReviewScale.Ratings.Contains(item.Rating, StringComparer.Ordinal)) == 1);

    private static bool HasValidIssues(IReadOnlyCollection<ReviewerIssueReport> issues) =>
        issues.Count <= 20 && issues.All(issue =>
            ReviewerReviewScale.IssueCategories.Contains(issue.Category, StringComparer.Ordinal) &&
            ReviewerReviewScale.IssueSeverities.Contains(issue.Severity, StringComparer.Ordinal) &&
            !string.IsNullOrWhiteSpace(issue.Description) &&
            issue.Description.Length <= 2000 &&
            issue.PageOrSection.Length <= 160 &&
            issue.Location.Length <= 240 &&
            issue.Explanation.Length <= 3000 &&
            issue.SuggestedCorrection.Length <= 2000);

    private static bool IsValidIssueDraft(ReviewerIssueReport issue) =>
        issue.Category.Length <= 80 &&
        issue.PageOrSection.Length <= 160 &&
        issue.Location.Length <= 240 &&
        issue.Description.Length <= 2000 &&
        issue.Explanation.Length <= 3000 &&
        issue.SuggestedCorrection.Length <= 2000 &&
        issue.Severity.Length <= 20 &&
        (string.IsNullOrWhiteSpace(issue.Category) ||
         ReviewerReviewScale.IssueCategories.Contains(issue.Category, StringComparer.Ordinal)) &&
        (string.IsNullOrWhiteSpace(issue.Severity) ||
         ReviewerReviewScale.IssueSeverities.Contains(issue.Severity, StringComparer.Ordinal));

    private static ReviewerReviewDraft NormalizeReviewDraft(ReviewerReviewDraft draft, DateTime savedAtUtc) =>
        new()
        {
            Recommendation = draft.Recommendation?.Trim(),
            Summary = draft.Summary?.Trim(),
            AuthorComments = draft.AuthorComments?.Trim(),
            ConfidentialComments = draft.ConfidentialComments?.Trim(),
            EvaluationCriteria = draft.EvaluationCriteria
                .Select(item => new ReviewerCriterionRating
                {
                    Criterion = item.Criterion.Trim(),
                    Rating = item.Rating.Trim()
                })
                .ToList(),
            Issues = draft.Issues
                .Select(issue => new ReviewerIssueReport
                {
                    Category = issue.Category.Trim(),
                    PageOrSection = issue.PageOrSection.Trim(),
                    Location = issue.Location.Trim(),
                    Description = issue.Description.Trim(),
                    Explanation = issue.Explanation.Trim(),
                    SuggestedCorrection = issue.SuggestedCorrection.Trim(),
                    Severity = issue.Severity.Trim()
                })
                .ToList(),
            UpdatedAtUtc = savedAtUtc
        };

    public async Task<bool> TryCompleteEditorialDecisionAsync(
        string submissionId,
        string editorUserId,
        EditorialDecisionSubmission decision,
        DateTime decidedAtUtc,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(decision);
        var transition = decision.Decision switch
        {
            "minor-revision" => ("Revision Required", "Minor revision requested"),
            "major-revision" => ("Revision Required", "Major revision requested"),
            "accept" => ("Accepted", "Manuscript accepted"),
            "reject" => ("Rejected", "Manuscript rejected"),
            _ => ("", "")
        };
        if (string.IsNullOrWhiteSpace(submissionId) ||
            string.IsNullOrWhiteSpace(editorUserId) ||
            decidedAtUtc.Kind != DateTimeKind.Utc ||
            string.IsNullOrEmpty(transition.Item1) ||
            string.IsNullOrWhiteSpace(decision.AuthorMessage))
        {
            throw new ArgumentException("The editorial decision is incomplete or invalid.");
        }

        await EnsureIndexesAsync(cancellationToken);
        var filter = Builders<ManuscriptSubmission>.Filter.And(
            Builders<ManuscriptSubmission>.Filter.Eq(item => item.Id, submissionId),
            Builders<ManuscriptSubmission>.Filter.Eq(item => item.Status, "Under Review"),
            Builders<ManuscriptSubmission>.Filter.Ne(item => item.IsDemo, true),
            Builders<ManuscriptSubmission>.Filter.ElemMatch(
                item => item.ReviewerAssignments,
                assignment => assignment.Status == "Completed"),
            Builders<ManuscriptSubmission>.Filter.Not(
                Builders<ManuscriptSubmission>.Filter.ElemMatch(
                    item => item.ReviewerAssignments,
                    assignment => assignment.Status == "Invited" ||
                                  assignment.Status == "Accepted" ||
                                  assignment.Status == "InProgress")));
        var update = Builders<ManuscriptSubmission>.Update
            .Set(item => item.Status, transition.Item1)
            .Set(item => item.LatestAuthorMessage, decision.AuthorMessage.Trim())
            .Set(item => item.LastUpdatedAtUtc, decidedAtUtc)
            .Push(item => item.WorkflowHistory, new ManuscriptWorkflowEvent
            {
                ActorUserId = editorUserId,
                ActorRole = "Editor",
                Action = transition.Item2,
                InternalNote = decision.InternalNote?.Trim(),
                AuthorMessage = decision.AuthorMessage.Trim(),
                CreatedAtUtc = decidedAtUtc
            });
        try
        {
            var result = await _submissions.UpdateOneAsync(filter, update, cancellationToken: cancellationToken);
            return result.ModifiedCount == 1;
        }
        catch (MongoException exception)
        {
            throw new InvalidOperationException("The editorial decision could not be saved.", exception);
        }
    }

    private async Task<ManuscriptSubmissionPage> FindPageAsync(
        FilterDefinition<ManuscriptSubmission> baseFilter,
        ManuscriptSubmissionQuery query,
        CancellationToken cancellationToken)
    {
        await EnsureIndexesAsync(cancellationToken);
        var filters = new List<FilterDefinition<ManuscriptSubmission>> { baseFilter };
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = new BsonRegularExpression(Regex.Escape(query.Search.Trim()), "i");
            filters.Add(Builders<ManuscriptSubmission>.Filter.Or(
                Builders<ManuscriptSubmission>.Filter.Regex(item => item.Title, search),
                Builders<ManuscriptSubmission>.Filter.Regex(item => item.ReferenceNumber, search),
                Builders<ManuscriptSubmission>.Filter.Regex(item => item.CorrespondingAuthorName, search)));
        }

        if (!string.IsNullOrWhiteSpace(query.Status))
        {
            filters.Add(Builders<ManuscriptSubmission>.Filter.Eq(item => item.Status, query.Status.Trim()));
        }

        if (!string.IsNullOrWhiteSpace(query.ArticleType))
        {
            filters.Add(Builders<ManuscriptSubmission>.Filter.Eq(item => item.ArticleType, query.ArticleType.Trim()));
        }

        var filter = Builders<ManuscriptSubmission>.Filter.And(filters);
        var page = Math.Clamp(query.Page, 1, 1_000_000);
        var pageSize = Math.Clamp(query.PageSize, 1, 100);
        try
        {
            var total = await _submissions.CountDocumentsAsync(filter, cancellationToken: cancellationToken);
            var records = await _submissions.Find(filter)
                .SortByDescending(item => item.SubmittedAtUtc)
                .Skip((page - 1) * pageSize)
                .Limit(pageSize)
                .ToListAsync(cancellationToken);
            return new ManuscriptSubmissionPage
            {
                Items = records.Select(item => new ManuscriptSubmissionSummary
                {
                    Id = item.Id,
                    ReferenceNumber = item.ReferenceNumber,
                    Title = item.Title,
                    Abstract = item.Abstract,
                    ArticleType = item.ArticleType,
                    ResearchArea = item.ResearchArea,
                    CorrespondingAuthorName = item.CorrespondingAuthorName,
                    CorrespondingAuthorEmail = item.CorrespondingAuthorEmail,
                    Status = item.Status,
                    ManuscriptFileName = item.ManuscriptFileName,
                    SubmittedAtUtc = item.SubmittedAtUtc,
                    LastUpdatedAtUtc = item.LastUpdatedAtUtc,
                    IsDemo = item.IsDemo,
                    LatestAuthorMessage = item.LatestAuthorMessage
                }).ToList(),
                TotalCount = checked((int)total)
            };
        }
        catch (MongoException exception)
        {
            throw new InvalidOperationException("Manuscript data is currently unavailable.", exception);
        }
    }

    private static ReviewerAssignmentSummary ToReviewerSummary(
        ManuscriptSubmission submission,
        ManuscriptReviewerAssignment assignment) =>
        new()
        {
            SubmissionId = submission.Id,
            ReferenceNumber = submission.ReferenceNumber,
            Title = submission.Title,
            Abstract = submission.Abstract,
            ResearchArea = submission.ResearchArea,
            ManuscriptFileName = submission.ManuscriptFileName,
            AssignmentStatus = assignment.Status,
            AssignedAtUtc = assignment.AssignedAtUtc,
            DeadlineUtc = assignment.DeadlineUtc,
            ReviewSubmittedAtUtc = assignment.ReviewSubmittedAtUtc,
            Recommendation = assignment.Recommendation
        };

    private static ManuscriptSubmission HideReviewerDrafts(ManuscriptSubmission submission)
    {
        foreach (var assignment in submission.ReviewerAssignments)
        {
            assignment.Draft = null;
        }

        return submission;
    }

    private async Task EnsureIndexesAsync(CancellationToken cancellationToken)
    {
        if (_indexesReady)
        {
            return;
        }

        await _indexLock.WaitAsync(cancellationToken);
        try
        {
            if (_indexesReady)
            {
                return;
            }

            try
            {
                await _indexes.ConfigureManuscriptIndexesAsync(
                    _context, _submissions.CollectionNamespace.CollectionName, cancellationToken);
            }
            catch (MongoException exception)
            {
                throw new InvalidOperationException("Manuscript data is currently unavailable.", exception);
            }

            _indexesReady = true;
        }
        finally
        {
            _indexLock.Release();
        }
    }
}
