namespace Journal.Infrastructure.MongoDB;

public sealed class MongoIndexConfiguration
{
    public Task ConfigureAsync(MongoDbContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        return Task.CompletedTask;
    }
}
