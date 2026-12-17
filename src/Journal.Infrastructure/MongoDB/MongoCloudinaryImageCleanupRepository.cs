using Journal.Core;
using Microsoft.Extensions.Options;
using MongoDB.Driver;

namespace Journal.Infrastructure.MongoDB;

public sealed class MongoCloudinaryImageCleanupRepository : ICloudinaryImageCleanupRepository
{
    private readonly IMongoCollection<CloudinaryImageCleanupRequest> _requests;

    public MongoCloudinaryImageCleanupRepository(
        MongoDbContext context,
        IOptions<MongoDbSettings> options)
    {
        var settings = options.Value;
        var collectionName = settings.Collections.TryGetValue("CloudinaryImageCleanup", out var configured) &&
                             !string.IsNullOrWhiteSpace(configured)
            ? configured
            : "cloudinary_image_cleanup";
        _requests = context.GetCollection<CloudinaryImageCleanupRequest>(collectionName);
    }

    public async Task EnqueueAsync(
        string publicId,
        CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        var filter = Builders<CloudinaryImageCleanupRequest>.Filter.Eq(request => request.PublicId, publicId);
        var update = Builders<CloudinaryImageCleanupRequest>.Update
            .SetOnInsert(request => request.Id, Guid.NewGuid().ToString("N"))
            .SetOnInsert(request => request.PublicId, publicId)
            .SetOnInsert(request => request.CreatedAtUtc, now)
            .SetOnInsert(request => request.NextAttemptAtUtc, now)
            .SetOnInsert(request => request.Attempts, 0);
        await _requests.UpdateOneAsync(
            filter,
            update,
            new UpdateOptions { IsUpsert = true },
            cancellationToken);
    }

    public Task<List<CloudinaryImageCleanupRequest>> GetReadyAsync(
        DateTime nowUtc,
        int limit,
        CancellationToken cancellationToken = default) =>
        _requests.Find(Builders<CloudinaryImageCleanupRequest>.Filter.Lte(
                request => request.NextAttemptAtUtc,
                nowUtc))
            .SortBy(request => request.NextAttemptAtUtc)
            .Limit(Math.Clamp(limit, 1, 100))
            .ToListAsync(cancellationToken);

    public async Task RecordFailureAsync(
        string requestId,
        DateTime nextAttemptAtUtc,
        string errorType,
        CancellationToken cancellationToken = default)
    {
        var filter = Builders<CloudinaryImageCleanupRequest>.Filter.Eq(request => request.Id, requestId);
        var update = Builders<CloudinaryImageCleanupRequest>.Update
            .Inc(request => request.Attempts, 1)
            .Set(request => request.NextAttemptAtUtc, nextAttemptAtUtc)
            .Set(request => request.LastErrorType, errorType);
        await _requests.UpdateOneAsync(filter, update, cancellationToken: cancellationToken);
    }

    public async Task CompleteAsync(
        string requestId,
        CancellationToken cancellationToken = default)
    {
        await _requests.DeleteOneAsync(
            Builders<CloudinaryImageCleanupRequest>.Filter.Eq(request => request.Id, requestId),
            cancellationToken);
    }
}
