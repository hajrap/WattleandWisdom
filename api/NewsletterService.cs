using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using Azure;
using Azure.Data.Tables;
using Azure.Identity;
using Azure.Core;

namespace Newsletter.Functions;

public sealed class NewsletterService
{
    private static readonly TimeSpan ConfirmationLifetime = TimeSpan.FromHours(24);
    private static readonly TimeSpan ResendCooldown = TimeSpan.FromMinutes(1);
    private static readonly HttpClient BrevoHttpClient = new();
    private static readonly Uri BrevoEmailEndpoint = new("https://api.brevo.com/v3/smtp/email");
    private readonly TableClient _subscribers;
    private readonly TableClient _tokens;
    private readonly string? _brevoApiKey;
    private readonly string _senderAddress;
    private readonly Uri _publicSiteUrl;
    private readonly byte[] _subscriberHashSecret;
    private readonly bool _localEmailMode;

    public NewsletterService()
    {
        var connectionString = Environment.GetEnvironmentVariable("SUBSCRIBER_STORAGE_CONNECTION_STRING");
        var tableEndpoint = Environment.GetEnvironmentVariable("SUBSCRIBER_TABLES_ENDPOINT");
        TableServiceClient tableService;

        if (!string.IsNullOrWhiteSpace(connectionString))
        {
            tableService = new TableServiceClient(connectionString);
        }
        else if (Uri.TryCreate(tableEndpoint, UriKind.Absolute, out var endpoint))
        {
            tableService = new TableServiceClient(endpoint, new DefaultAzureCredential());
        }
        else
        {
            throw new InvalidOperationException(
                "Configure SUBSCRIBER_STORAGE_CONNECTION_STRING or SUBSCRIBER_TABLES_ENDPOINT.");
        }

        _subscribers = tableService.GetTableClient("Subscribers");
        _tokens = tableService.GetTableClient("SubscriberConfirmationTokens");
        _localEmailMode = string.Equals(
            Environment.GetEnvironmentVariable("LOCAL_EMAIL_MODE"),
            "true",
            StringComparison.OrdinalIgnoreCase);
        if (_localEmailMode)
        {
            _brevoApiKey = null;
            _senderAddress = "DoNotReply@localhost";
        }
        else
        {
            _brevoApiKey = GetRequiredSetting("BREVO_API_KEY");
            _senderAddress = GetRequiredSetting("BREVO_SENDER_EMAIL");
        }
        _publicSiteUrl = new Uri(GetRequiredSetting("PUBLIC_SITE_URL"), UriKind.Absolute);
        _subscriberHashSecret = Encoding.UTF8.GetBytes(GetRequiredSetting("SUBSCRIBER_HASH_SECRET"));

        if (_subscriberHashSecret.Length < 32)
        {
            throw new InvalidOperationException("SUBSCRIBER_HASH_SECRET must contain at least 32 characters.");
        }

        if (_publicSiteUrl.Scheme != Uri.UriSchemeHttps && !_publicSiteUrl.IsLoopback)
        {
            throw new InvalidOperationException("PUBLIC_SITE_URL must use HTTPS outside local development.");
        }
    }

    public async Task EnsureTablesAsync(CancellationToken cancellationToken)
    {
        await _subscribers.CreateIfNotExistsAsync(cancellationToken);
        await _tokens.CreateIfNotExistsAsync(cancellationToken);
    }

    public async Task RequestSubscriptionAsync(string email, CancellationToken cancellationToken)
    {
        var normalizedEmail = email.Trim().ToLowerInvariant();
        var emailKey = CreateSubscriberKey(normalizedEmail);
        var existing = await _subscribers.GetEntityIfExistsAsync<SubscriberEntity>(
            "subscribers", emailKey, cancellationToken: cancellationToken);

        if (existing.HasValue && existing.Value is { } subscriber)
        {
            if (subscriber.Status == "active" ||
                DateTimeOffset.UtcNow - subscriber.LastConfirmationRequestedUtc < ResendCooldown)
            {
                return;
            }

            await AddPendingConfirmationAsync(subscriber, emailKey, normalizedEmail, cancellationToken);
            return;
        }

        var newSubscriber = new SubscriberEntity
        {
            RowKey = emailKey,
            Email = normalizedEmail,
            CreatedUtc = DateTimeOffset.UtcNow
        };

        await AddPendingConfirmationAsync(newSubscriber, emailKey, normalizedEmail, cancellationToken, isNew: true);
    }

    public async Task<bool> ConfirmSubscriptionAsync(string token, CancellationToken cancellationToken)
    {
        if (token.Length is < 32 or > 100 || token.Any(c => !(char.IsAsciiLetterOrDigit(c) || c is '-' or '_')))
        {
            return false;
        }

        var tokenHash = HashToken(token);
        var confirmation = await _tokens.GetEntityIfExistsAsync<ConfirmationTokenEntity>(
            "confirmation", tokenHash, cancellationToken: cancellationToken);

        if (!confirmation.HasValue || confirmation.Value is not { } confirmationEntity ||
            confirmationEntity.ExpiresUtc <= DateTimeOffset.UtcNow)
        {
            return false;
        }

        var subscriberResponse = await _subscribers.GetEntityIfExistsAsync<SubscriberEntity>(
            "subscribers", confirmationEntity.EmailKey, cancellationToken: cancellationToken);

        if (!subscriberResponse.HasValue || subscriberResponse.Value is not { } subscriber)
        {
            return false;
        }

        if (subscriber.ConfirmationTokenHash != tokenHash)
        {
            return false;
        }

        if (subscriber.Status == "active")
        {
            return true;
        }

        subscriber.Status = "active";
        subscriber.ConfirmedUtc = DateTimeOffset.UtcNow;

        try
        {
            await _subscribers.UpdateEntityAsync(subscriber, subscriber.ETag, TableUpdateMode.Replace, cancellationToken);
            return true;
        }
        catch (RequestFailedException exception) when (exception.Status is 409 or 412)
        {
            var latest = await _subscribers.GetEntityIfExistsAsync<SubscriberEntity>(
                "subscribers", confirmationEntity.EmailKey, cancellationToken: cancellationToken);
            return latest.HasValue &&
                latest.Value is { } activeSubscriber &&
                activeSubscriber.Status == "active" &&
                activeSubscriber.ConfirmationTokenHash == tokenHash;
        }
    }

    public async Task<(int Tokens, int PendingSubscribers)> CleanupExpiredDataAsync(
        CancellationToken cancellationToken)
    {
        var expiredBefore = DateTimeOffset.UtcNow;
        var filter = $"ExpiresUtc le datetime'{expiredBefore.UtcDateTime:yyyy-MM-ddTHH:mm:ss.fffffffZ}'";
        var deletedTokens = 0;

        await foreach (var token in _tokens.QueryAsync<ConfirmationTokenEntity>(
            filter: filter, cancellationToken: cancellationToken))
        {
            await _tokens.DeleteEntityAsync(
                token.PartitionKey, token.RowKey, token.ETag, cancellationToken);
            deletedTokens++;
        }

        var expiredPendingFilter =
            $"Status eq 'pending' and ConfirmationExpiresUtc le datetime'{expiredBefore.UtcDateTime:yyyy-MM-ddTHH:mm:ss.fffffffZ}'";
        var deletedSubscribers = 0;
        await foreach (var subscriber in _subscribers.QueryAsync<SubscriberEntity>(
            filter: expiredPendingFilter, cancellationToken: cancellationToken))
        {
            await _subscribers.DeleteEntityAsync(
                subscriber.PartitionKey, subscriber.RowKey, subscriber.ETag, cancellationToken);
            deletedSubscribers++;
        }

        return (deletedTokens, deletedSubscribers);
    }

    private async Task AddPendingConfirmationAsync(
        SubscriberEntity subscriber,
        string emailKey,
        string email,
        CancellationToken cancellationToken,
        bool isNew = false)
    {
        var now = DateTimeOffset.UtcNow;
        var token = CreateToken();
        var tokenHash = HashToken(token);
        var expires = now.Add(ConfirmationLifetime);

        subscriber.Status = "pending";
        subscriber.ConfirmationTokenHash = tokenHash;
        subscriber.ConfirmationExpiresUtc = expires;
        subscriber.LastConfirmationRequestedUtc = now;

        if (isNew)
        {
            await _subscribers.AddEntityAsync(subscriber, cancellationToken);
        }
        else
        {
            await _subscribers.UpdateEntityAsync(subscriber, subscriber.ETag, TableUpdateMode.Replace, cancellationToken);
        }

        await _tokens.UpsertEntityAsync(new ConfirmationTokenEntity
        {
            RowKey = tokenHash,
            EmailKey = emailKey,
            ExpiresUtc = expires
        }, TableUpdateMode.Replace, cancellationToken);

        var confirmationUrl = new Uri(_publicSiteUrl, $"confirm.html#token={token}");
        var safeConfirmationUrl = HtmlEncoder.Default.Encode(confirmationUrl.AbsoluteUri);
        var safeEmail = HtmlEncoder.Default.Encode(email);
        var plainText =
            $"Confirm your subscription for {email} by opening this link: {confirmationUrl}\n\n" +
            "This link expires in 24 hours. If you did not request this, you can ignore this email.";
        var htmlContent =
            "<p>Confirm your email address to receive occasional Wattle &amp; Wisdom updates.</p>" +
            $"<p><a href=\"{safeConfirmationUrl}\">Confirm your subscription</a></p>" +
            $"<p>This link expires in 24 hours. If you did not request this for {safeEmail}, you can ignore this email.</p>";

        if (_brevoApiKey is not null)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, BrevoEmailEndpoint);
            request.Headers.Add("api-key", _brevoApiKey);
            request.Content = JsonContent.Create(new
            {
                sender = new { email = _senderAddress },
                to = new[] { new { email } },
                subject = "Confirm your Wattle & Wisdom subscription",
                htmlContent,
                textContent = plainText
            });

            using var response = await BrevoHttpClient.SendAsync(request, cancellationToken);
            response.EnsureSuccessStatusCode();
        }
    }

    private string CreateSubscriberKey(string email) =>
        Convert.ToHexString(HMACSHA256.HashData(_subscriberHashSecret, Encoding.UTF8.GetBytes(email)));

    private static string CreateToken() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');

    private static string HashToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private static string GetRequiredSetting(string name) =>
        Environment.GetEnvironmentVariable(name) is { Length: > 0 } value
            ? value
            : throw new InvalidOperationException($"Configure the {name} application setting.");
}
