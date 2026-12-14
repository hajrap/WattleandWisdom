using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Logging;

namespace Newsletter.Functions;

public sealed class NewsletterFunctions(ILogger<NewsletterFunctions> logger)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly NewsletterService _newsletter = new();

    [Function("Subscribe")]
    public async Task<HttpResponseData> Subscribe(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", "options", Route = "subscribe")] HttpRequestData request,
        CancellationToken cancellationToken)
    {
        if (request.Method.Equals("OPTIONS", StringComparison.OrdinalIgnoreCase))
        {
            return NewsletterHttp.CreateResponse(request, HttpStatusCode.NoContent);
        }

        var body = await ReadBodyAsync<SubscribeRequest>(request, cancellationToken);
        if (body is null || !TryNormalizeEmail(body.Email, out var email))
        {
            return await NewsletterHttp.WriteJsonAsync(
                request, HttpStatusCode.BadRequest, new { message = "Enter a valid email address." }, cancellationToken);
        }

        try
        {
            await _newsletter.EnsureTablesAsync(cancellationToken);
            await _newsletter.RequestSubscriptionAsync(email, cancellationToken);
            return await NewsletterHttp.WriteJsonAsync(request, HttpStatusCode.Accepted, new
            {
                message = "If this address can be subscribed, a confirmation email will arrive shortly."
            }, cancellationToken);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Unable to process newsletter subscription request.");
            return await NewsletterHttp.WriteJsonAsync(
                request, HttpStatusCode.ServiceUnavailable,
                new { message = "The subscription service is temporarily unavailable." }, cancellationToken);
        }
    }

    [Function("ConfirmSubscription")]
    public async Task<HttpResponseData> ConfirmSubscription(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", "options", Route = "confirm")] HttpRequestData request,
        CancellationToken cancellationToken)
    {
        if (request.Method.Equals("OPTIONS", StringComparison.OrdinalIgnoreCase))
        {
            return NewsletterHttp.CreateResponse(request, HttpStatusCode.NoContent);
        }

        var body = await ReadBodyAsync<ConfirmationRequest>(request, cancellationToken);
        if (string.IsNullOrWhiteSpace(body?.Token))
        {
            return await NewsletterHttp.WriteJsonAsync(
                request, HttpStatusCode.BadRequest,
                new { message = "This confirmation link is invalid or has expired." }, cancellationToken);
        }

        try
        {
            await _newsletter.EnsureTablesAsync(cancellationToken);
            var confirmed = await _newsletter.ConfirmSubscriptionAsync(body.Token, cancellationToken);
            return confirmed
                ? await NewsletterHttp.WriteJsonAsync(request, HttpStatusCode.OK, new
                {
                    message = "Your subscription is confirmed. Thanks for joining!"
                }, cancellationToken)
                : await NewsletterHttp.WriteJsonAsync(request, HttpStatusCode.BadRequest, new
                {
                    message = "This confirmation link is invalid or has expired."
                }, cancellationToken);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Unable to confirm newsletter subscription.");
            return await NewsletterHttp.WriteJsonAsync(
                request, HttpStatusCode.ServiceUnavailable,
                new { message = "The confirmation service is temporarily unavailable." }, cancellationToken);
        }
    }

    [Function("CleanupExpiredConfirmationTokens")]
    public async Task CleanupExpiredConfirmationTokens(
        [TimerTrigger("0 0 3 * * *")] TimerInfo timer,
        CancellationToken cancellationToken)
    {
        try
        {
            await _newsletter.EnsureTablesAsync(cancellationToken);
            var deleted = await _newsletter.CleanupExpiredDataAsync(cancellationToken);
            logger.LogInformation(
                "Removed {TokenCount} expired confirmation tokens and {SubscriberCount} pending subscribers.",
                deleted.Tokens, deleted.PendingSubscribers);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Unable to clean up expired newsletter confirmation tokens.");
            throw;
        }
    }

    private static async Task<T?> ReadBodyAsync<T>(HttpRequestData request, CancellationToken cancellationToken)
    {
        try
        {
            var buffer = new byte[8193];
            var totalRead = 0;

            while (totalRead < buffer.Length)
            {
                var bytesRead = await request.Body.ReadAsync(
                    buffer.AsMemory(totalRead, buffer.Length - totalRead), cancellationToken);
                if (bytesRead == 0)
                {
                    break;
                }

                totalRead += bytesRead;
            }

            return totalRead > 8192
                ? default
                : JsonSerializer.Deserialize<T>(buffer.AsSpan(0, totalRead), JsonOptions);
        }
        catch (JsonException)
        {
            return default;
        }
    }

    private static bool TryNormalizeEmail(string? value, out string email)
    {
        email = value?.Trim() ?? "";
        if (email.Length is 0 or > 254 || email.Contains('\r') || email.Contains('\n'))
        {
            return false;
        }

        try
        {
            var parsed = new System.Net.Mail.MailAddress(email);
            return string.Equals(parsed.Address, email, StringComparison.OrdinalIgnoreCase);
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private sealed record SubscribeRequest([property: JsonPropertyName("email")] string? Email);
    private sealed record ConfirmationRequest([property: JsonPropertyName("token")] string? Token);
}
