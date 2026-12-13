using Amazon.S3;
using Amazon.S3.Model;
using LineConsole.Infrastructure.Data;
using LineConsole.Infrastructure.Data.EfEntities.Media;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace LineConsole.Infrastructure.Media;

/// <summary>
/// 上傳檔案（推播圖片）放哪裡。對外的網址固定是 {PublicUrl}/media/{id}：
/// - 正式環境（有設 LineConsole:Media:Bucket）：存到 S3 的 media/{id}，CloudFront 的 /media/* 直接從 S3 給，LINE 也從這裡抓。
/// - 展示模式、本機：存在資料庫，由程式的 /media/{id} 給。
/// 檔案上傳後不會改內容（換圖＝新的 ID），所以可以快取很久。
/// </summary>
public interface IMediaStore
{
    Task SaveAsync(Guid id, byte[] data, string contentType, CancellationToken ct = default);

    /// <summary>給程式的 /media/{id} 用（正式環境 CloudFront 直接從 S3 給，通常不會走到這裡）</summary>
    Task<(byte[] Data, string ContentType)?> GetAsync(Guid id, CancellationToken ct = default);

    /// <summary>刪掉檔案。失敗只記錄、不丟例外：留下沒人用的檔案不影響功能，不要因此擋住刪除帳號</summary>
    Task DeleteAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default);
}

public static class MediaFiles
{
    public const string CacheControl = "public, max-age=31536000, immutable";

    /// <summary>S3 的路徑要跟網址的 /media/{id} 一樣，CloudFront 才對得上</summary>
    public static string Key(Guid id) => $"media/{id}";
}

public sealed class DatabaseMediaStore(ApplicationDbContext db, TimeProvider time) : IMediaStore
{
    public async Task SaveAsync(Guid id, byte[] data, string contentType, CancellationToken ct = default)
    {
        db.MediaBlobs.Add(new MediaBlobEntity { Id = id, ContentType = contentType, Data = data, CreatedAt = time.GetUtcNow().UtcDateTime });
        await db.SaveChangesAsync(ct);
    }

    public async Task<(byte[] Data, string ContentType)?> GetAsync(Guid id, CancellationToken ct = default)
    {
        var blob = await db.MediaBlobs.AsNoTracking().Where(b => b.Id == id).Select(b => new { b.Data, b.ContentType }).FirstOrDefaultAsync(ct);
        return blob is null ? null : (blob.Data, blob.ContentType);
    }

    public async Task DeleteAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default)
    {
        if (ids.Count == 0) return;
        foreach (var chunk in ids.Chunk(500))
            await db.MediaBlobs.Where(b => chunk.Contains(b.Id)).ExecuteDeleteAsync(ct);
    }
}

public sealed class S3MediaStore(IAmazonS3 s3, string bucket, ILogger<S3MediaStore> logger) : IMediaStore
{
    public async Task SaveAsync(Guid id, byte[] data, string contentType, CancellationToken ct = default)
    {
        using var body = new MemoryStream(data, writable: false);
        var request = new PutObjectRequest
        {
            BucketName = bucket,
            Key = MediaFiles.Key(id),
            InputStream = body,
            ContentType = contentType,
            AutoCloseStream = false
        };
        request.Headers.CacheControl = MediaFiles.CacheControl;
        await s3.PutObjectAsync(request, ct);
    }

    public async Task<(byte[] Data, string ContentType)?> GetAsync(Guid id, CancellationToken ct = default)
    {
        try
        {
            using var response = await s3.GetObjectAsync(bucket, MediaFiles.Key(id), ct);
            using var buffer = new MemoryStream();
            await response.ResponseStream.CopyToAsync(buffer, ct);
            return (buffer.ToArray(), response.Headers.ContentType ?? "application/octet-stream");
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    public async Task DeleteAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default)
    {
        // S3 一次最多刪 1000 個
        foreach (var chunk in ids.Chunk(1000))
        {
            try
            {
                await s3.DeleteObjectsAsync(new DeleteObjectsRequest
                {
                    BucketName = bucket,
                    Objects = chunk.Select(id => new KeyVersion { Key = MediaFiles.Key(id) }).ToList(),
                    Quiet = true
                }, ct);
            }
            catch (Exception ex) when (ex is AmazonS3Exception or HttpRequestException)
            {
                logger.LogWarning(ex, "刪除 S3 上的 {Count} 個檔案失敗（留著不影響功能）", chunk.Length);
            }
        }
    }
}
