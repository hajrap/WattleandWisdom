using Azure;
using Azure.Data.Tables;

namespace Newsletter.Functions;

public sealed class SubscriberEntity : ITableEntity
{
    public string PartitionKey { get; set; } = "subscribers";
    public string RowKey { get; set; } = "";
    public string Email { get; set; } = "";
    public string Status { get; set; } = "pending";
    public string ConfirmationTokenHash { get; set; } = "";
    public DateTimeOffset ConfirmationExpiresUtc { get; set; }
    public DateTimeOffset LastConfirmationRequestedUtc { get; set; }
    public DateTimeOffset CreatedUtc { get; set; }
    public DateTimeOffset? ConfirmedUtc { get; set; }
    public DateTimeOffset? Timestamp { get; set; }
    public ETag ETag { get; set; }
}

public sealed class ConfirmationTokenEntity : ITableEntity
{
    public string PartitionKey { get; set; } = "confirmation";
    public string RowKey { get; set; } = "";
    public string EmailKey { get; set; } = "";
    public DateTimeOffset ExpiresUtc { get; set; }
    public DateTimeOffset? Timestamp { get; set; }
    public ETag ETag { get; set; }
}
