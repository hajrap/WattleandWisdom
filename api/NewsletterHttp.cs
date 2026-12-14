using System.Net;
using System.Text.Json;
using Microsoft.Azure.Functions.Worker.Http;

namespace Newsletter.Functions;

internal static class NewsletterHttp
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static HttpResponseData CreateResponse(HttpRequestData request, HttpStatusCode statusCode)
    {
        var response = request.CreateResponse(statusCode);
        AddCorsHeaders(request, response);
        return response;
    }

    public static async Task<HttpResponseData> WriteJsonAsync(
        HttpRequestData request,
        HttpStatusCode statusCode,
        object body,
        CancellationToken cancellationToken)
    {
        var response = CreateResponse(request, statusCode);
        response.Headers.Add("Content-Type", "application/json; charset=utf-8");
        await JsonSerializer.SerializeAsync(response.Body, body, JsonOptions, cancellationToken);
        return response;
    }

    private static void AddCorsHeaders(HttpRequestData request, HttpResponseData response)
    {
        if (!request.Headers.TryGetValues("Origin", out var values))
        {
            return;
        }

        var origin = values.FirstOrDefault();
        var allowedOrigins = (Environment.GetEnvironmentVariable("ALLOWED_ORIGINS") ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        if (origin is null || !allowedOrigins.Contains(origin, StringComparer.OrdinalIgnoreCase))
        {
            return;
        }

        response.Headers.Add("Access-Control-Allow-Origin", origin);
        response.Headers.Add("Access-Control-Allow-Methods", "POST, OPTIONS");
        response.Headers.Add("Access-Control-Allow-Headers", "Content-Type");
        response.Headers.Add("Vary", "Origin");
    }
}
