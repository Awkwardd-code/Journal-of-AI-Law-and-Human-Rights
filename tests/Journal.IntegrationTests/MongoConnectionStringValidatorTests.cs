using Journal.Web.Configuration;

namespace Journal.IntegrationTests;

public sealed class MongoConnectionStringValidatorTests
{
    [Fact]
    public void AcceptsRemoteReplicaSetConnectionString()
    {
        const string connectionString =
            "mongodb://mongo-a.example.com:27017,mongo-b.example.com:27017/?replicaSet=journal";

        Assert.True(MongoConnectionStringValidator.IsValidRemoteConnection(connectionString));
    }

    [Theory]
    [InlineData("mongodb://localhost:27017")]
    [InlineData("mongodb://127.0.0.1:27017")]
    [InlineData("not-a-mongodb-uri")]
    [InlineData("")]
    public void RejectsLocalOrInvalidConnectionStrings(string connectionString)
    {
        Assert.False(MongoConnectionStringValidator.IsValidRemoteConnection(connectionString));
    }
}
