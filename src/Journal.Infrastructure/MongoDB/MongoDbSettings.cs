namespace Journal.Infrastructure.MongoDB;

public sealed class MongoDbSettings
{
    public const string SectionName = "MongoDB";

    public string ConnectionString { get; set; } = "mongodb://localhost:27017";

    public string DatabaseName { get; set; } = "JournalOfAILawAndHumanRights";

    public int ServerSelectionTimeoutSeconds { get; set; } = 30;

    public int ConnectTimeoutSeconds { get; set; } = 10;

    public Dictionary<string, string> Collections { get; set; } = new(StringComparer.Ordinal);
}
