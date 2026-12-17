using System.Security.Cryptography;
using System.Text;
using Azure;
using Azure.Data.Tables;

namespace Newsletter.Functions;

public sealed class ArticleLikeService
{
    private readonly TableClient _likes =
        TableStorageClientFactory.Create().GetTableClient("ArticleLikes");

    public async Task EnsureTableAsync(CancellationToken cancellationToken)
    {
        await _likes.CreateIfNotExistsAsync(cancellationToken);
    }

    public async Task<(int Count, bool Liked)> GetStateAsync(
        string articleId,
        string visitorId,
        CancellationToken cancellationToken)
    {
        var visitorKey = HashVisitorId(articleId, visitorId);
        var visitorLike = await _likes.GetEntityIfExistsAsync<ArticleLikeEntity>(
            articleId, visitorKey, cancellationToken: cancellationToken);
        var count = 0;

        await foreach (var _ in _likes.QueryAsync<ArticleLikeEntity>(
            filter: $"PartitionKey eq '{articleId}'",
            cancellationToken: cancellationToken))
        {
            count++;
        }

        return (count, visitorLike.HasValue);
    }

    public async Task<(int Count, bool Liked)> SetLikedAsync(
        string articleId,
        string visitorId,
        bool liked,
        CancellationToken cancellationToken)
    {
        var visitorKey = HashVisitorId(articleId, visitorId);

        if (liked)
        {
            try
            {
                await _likes.AddEntityAsync(new ArticleLikeEntity
                {
                    PartitionKey = articleId,
                    RowKey = visitorKey,
                    CreatedUtc = DateTimeOffset.UtcNow
                }, cancellationToken);
            }
            catch (RequestFailedException exception) when (exception.Status == 409)
            {
                return await GetStateAsync(articleId, visitorId, cancellationToken);
            }
        }
        else
        {
            try
            {
                await _likes.DeleteEntityAsync(
                    articleId, visitorKey, ETag.All, cancellationToken);
            }
            catch (RequestFailedException exception) when (exception.Status == 404)
            {
                return await GetStateAsync(articleId, visitorId, cancellationToken);
            }
        }

        return await GetStateAsync(articleId, visitorId, cancellationToken);
    }

    private static string HashVisitorId(string articleId, string visitorId) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(articleId + ":" + visitorId)));
}
