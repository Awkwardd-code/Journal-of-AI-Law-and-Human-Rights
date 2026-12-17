namespace Journal.Core;

public interface IManuscriptRepository
{
    Task CreateAsync(ManuscriptSubmission submission, CancellationToken cancellationToken = default);
    Task<ManuscriptSubmission?> FindByIdAsync(string id, CancellationToken cancellationToken = default);
    Task<ManuscriptSubmissionPage> GetForAuthorAsync(
        string authorId,
        ManuscriptSubmissionQuery query,
        CancellationToken cancellationToken = default);
    Task<ManuscriptSubmissionPage> GetForEditorialAsync(
        ManuscriptSubmissionQuery query,
        CancellationToken cancellationToken = default);
    Task<ManuscriptSubmissionCounts> GetCountsAsync(
        string? authorId = null,
        CancellationToken cancellationToken = default);
    Task<List<ManuscriptSubmission>> GetRecentForEditorialAsync(
        int limit,
        CancellationToken cancellationToken = default);
    Task<bool> TryCompleteScreeningAsync(
        string submissionId,
        string expectedStatus,
        string nextStatus,
        ManuscriptWorkflowEvent workflowEvent,
        CancellationToken cancellationToken = default);
    Task<bool> TryAssignReviewerAsync(
        string submissionId,
        string reviewerUserId,
        string editorUserId,
        string reviewerDisplayName,
        string reviewerEmail,
        bool anonymizationConfirmed,
        DateTime deadlineUtc,
        DateTime assignedAtUtc,
        CancellationToken cancellationToken = default);
    Task<ReviewerAssignmentPage> GetForReviewerAsync(
        string reviewerUserId,
        ReviewerAssignmentQuery query,
        CancellationToken cancellationToken = default);
    Task<ReviewerAssignmentDetails?> FindForReviewerAsync(
        string submissionId,
        string reviewerUserId,
        CancellationToken cancellationToken = default);
    Task<bool> TryRespondToReviewInvitationAsync(
        string submissionId,
        string reviewerUserId,
        bool accept,
        DateTime respondedAtUtc,
        CancellationToken cancellationToken = default);
    Task<bool> TrySaveReviewDraftAsync(
        string submissionId,
        string reviewerUserId,
        ReviewerReviewDraft draft,
        DateTime savedAtUtc,
        CancellationToken cancellationToken = default);
    Task<bool> TrySubmitReviewAsync(
        string submissionId,
        string reviewerUserId,
        ManuscriptReviewerAssignment review,
        DateTime submittedAtUtc,
        CancellationToken cancellationToken = default);
    Task<bool> TryCompleteEditorialDecisionAsync(
        string submissionId,
        string editorUserId,
        EditorialDecisionSubmission decision,
        DateTime decidedAtUtc,
        CancellationToken cancellationToken = default);
}
