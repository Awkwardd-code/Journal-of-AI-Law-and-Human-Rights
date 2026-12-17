using System.Net;
using MongoDB.Driver;

namespace Journal.Web.Configuration;

internal static class MongoConnectionStringValidator
{
    internal static bool IsValidRemoteConnection(string? connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return false;
        }

        try
        {
            var servers = MongoUrl.Create(connectionString).Servers;
            return servers.Any() && servers.All(server => !IsLoopbackHost(server.Host));
        }
        catch (Exception exception) when (
            exception is FormatException or ArgumentException or MongoConfigurationException)
        {
            return false;
        }
    }

    private static bool IsLoopbackHost(string host)
    {
        return string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase) ||
               (IPAddress.TryParse(host, out var address) && IPAddress.IsLoopback(address));
    }
}
