using Azure.Data.Tables;
using Azure.Identity;

namespace Newsletter.Functions;

internal static class TableStorageClientFactory
{
    public static TableServiceClient Create()
    {
        var connectionString = Environment.GetEnvironmentVariable("SUBSCRIBER_STORAGE_CONNECTION_STRING");
        var tableEndpoint = Environment.GetEnvironmentVariable("SUBSCRIBER_TABLES_ENDPOINT");

        if (!string.IsNullOrWhiteSpace(connectionString))
        {
            return new TableServiceClient(connectionString);
        }

        if (Uri.TryCreate(tableEndpoint, UriKind.Absolute, out var endpoint))
        {
            return new TableServiceClient(endpoint, new DefaultAzureCredential());
        }

        throw new InvalidOperationException(
            "Configure SUBSCRIBER_STORAGE_CONNECTION_STRING or SUBSCRIBER_TABLES_ENDPOINT.");
    }
}
