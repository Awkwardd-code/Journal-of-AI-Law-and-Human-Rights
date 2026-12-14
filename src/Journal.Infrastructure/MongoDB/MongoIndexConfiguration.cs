using MongoDB.Driver;

namespace Journal.Infrastructure.MongoDB;

public sealed class MongoIndexConfiguration
{
    public async Task ConfigureAsync(MongoDbContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        var articleKeys = Builders<Journal.Core.Article>.IndexKeys
            .Ascending(x => x.Slug);
        await context.GetCollection<Journal.Core.Article>("articles").Indexes.CreateOneAsync(
            new CreateIndexModel<Journal.Core.Article>(articleKeys,
                new CreateIndexOptions<Journal.Core.Article> { Unique = true, Sparse = true }),
            cancellationToken: cancellationToken);

        var issueKeys = Builders<Journal.Core.JournalIssue>.IndexKeys
            .Ascending(x => x.Slug);
        await context.GetCollection<Journal.Core.JournalIssue>("issues").Indexes.CreateOneAsync(
            new CreateIndexModel<Journal.Core.JournalIssue>(issueKeys,
                new CreateIndexOptions<Journal.Core.JournalIssue> { Unique = true, Sparse = true }),
            cancellationToken: cancellationToken);
    }
}
