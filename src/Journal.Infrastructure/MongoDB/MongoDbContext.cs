using Microsoft.Extensions.Options;
using MongoDB.Driver;

namespace Journal.Infrastructure.MongoDB;

public sealed class MongoDbContext
{
    public MongoDbContext(IOptions<MongoDbSettings> options)
    {
        Settings = options.Value;
        var clientSettings = MongoClientSettings.FromConnectionString(Settings.ConnectionString);
        clientSettings.ServerSelectionTimeout = TimeSpan.FromSeconds(Settings.ServerSelectionTimeoutSeconds);
        clientSettings.ConnectTimeout = TimeSpan.FromSeconds(Settings.ConnectTimeoutSeconds);
        Client = new MongoClient(clientSettings);
        Database = Client.GetDatabase(Settings.DatabaseName);
    }

    public MongoDbSettings Settings { get; }

    public MongoClient Client { get; }

    public IMongoDatabase Database { get; }

    public IMongoCollection<TDocument> GetCollection<TDocument>(string collectionName)
    {
        return Database.GetCollection<TDocument>(collectionName);
    }
}
