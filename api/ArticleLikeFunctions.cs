using System.Net;
using System.Text.Json.Serialization;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Logging;

namespace Newsletter.Functions;

public sealed class ArticleLikeFunctions(ILogger<ArticleLikeFunctions> logger)
{
    private static readonly HashSet<string> ArticleIds = new(StringComparer.Ordinal)
    {
        "apim_secuirty",
        "apim-function-app",
        "azure-vnet-integration",
        "breaking-rules-to-make-a-story",
        "dotnetupdateusinggithubCopilot",
        "inquisitiveness",
        "life-is-a-short-journey"
    };

    private readonly ArticleLikeService _likes = new();

    [Function("ArticleLikes")]
    public async Task<HttpResponseData> ArticleLikes(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", "options", Route = "article-likes")]
        HttpRequestData request,
        CancellationToken cancellationToken)
    {
        if (request.Method.Equals("OPTIONS", StringComparison.OrdinalIgnoreCase))
        {
            return NewsletterHttp.CreateResponse(request, HttpStatusCode.NoContent);
        }

        var body = await NewsletterHttp.ReadBodyAsync<ArticleLikeRequest>(request, cancellationToken);
        if (body is null ||
            string.IsNullOrWhiteSpace(body.ArticleId) ||
            !ArticleIds.Contains(body.ArticleId) ||
            !Guid.TryParse(body.VisitorId, out var visitorId))
        {
            return await NewsletterHttp.WriteJsonAsync(
                request,
                HttpStatusCode.BadRequest,
                new { message = "A valid article and browser identifier are required." },
                cancellationToken);
        }

        var normalizedVisitorId = visitorId.ToString("N");

        try
        {
            await _likes.EnsureTableAsync(cancellationToken);
            var state = body.Liked.HasValue
                ? await _likes.SetLikedAsync(
                    body.ArticleId, normalizedVisitorId, body.Liked.Value, cancellationToken)
                : await _likes.GetStateAsync(body.ArticleId, normalizedVisitorId, cancellationToken);

            return await NewsletterHttp.WriteJsonAsync(
                request,
                HttpStatusCode.OK,
                new { count = state.Count, liked = state.Liked },
                cancellationToken);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Unable to process likes for article {ArticleId}.", body.ArticleId);
            return await NewsletterHttp.WriteJsonAsync(
                request,
                HttpStatusCode.ServiceUnavailable,
                new { message = "Article likes are temporarily unavailable." },
                cancellationToken);
        }
    }

    private sealed record ArticleLikeRequest(
        [property: JsonPropertyName("articleId")] string? ArticleId,
        [property: JsonPropertyName("visitorId")] string? VisitorId,
        [property: JsonPropertyName("liked")] bool? Liked);
}
