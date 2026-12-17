namespace Journal.Core;

public sealed class CloudinaryImageCleanupRequest : JournalDocument
{
    public string PublicId { get; set; } = "";
    public int Attempts { get; set; }
    public DateTime NextAttemptAtUtc { get; set; }
    public string? LastErrorType { get; set; }
}

public interface ICloudinaryImageCleanupRepository
{
    Task EnqueueAsync(string publicId, CancellationToken cancellationToken = default);
    Task<List<CloudinaryImageCleanupRequest>> GetReadyAsync(
        DateTime nowUtc,
        int limit,
        CancellationToken cancellationToken = default);
    Task RecordFailureAsync(
        string requestId,
        DateTime nextAttemptAtUtc,
        string errorType,
        CancellationToken cancellationToken = default);
    Task CompleteAsync(string requestId, CancellationToken cancellationToken = default);
}
