using System.Net;
using System.Text;
using Amazon.Runtime;
using Amazon.S3;
using LineConsole.Infrastructure.Media;
using Microsoft.Extensions.Logging.Abstractions;

namespace LineConsole.Tests.Saas;

/// <summary>
/// 正式環境的推播圖片放 S3：路徑要是 media/{id}（CloudFront 的 /media/* 才對得上）、Content-Type 和長期快取要設好。
/// 不連真的 AWS：用一個假的 S3（記下收到的請求、回固定的答案）。
/// </summary>
public sealed class S3MediaStoreTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task 存圖_路徑是media加ID_設好格式和快取_讀得回來_刪除一次送一批()
    {
        var fake = new FakeS3();
        var store = new S3MediaStore(fake.Client(), "lc-media", NullLogger<S3MediaStore>.Instance);
        var id = Guid.NewGuid();
        var png = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4, 5 };

        await store.SaveAsync(id, png, "image/png", Ct);
        var put = Assert.Single(fake.Requests, r => r.Method == HttpMethod.Put);
        Assert.Equal($"/lc-media/media/{id}", put.Path);
        Assert.Equal("image/png", put.ContentType);
        Assert.Equal(MediaFiles.CacheControl, put.CacheControl);
        Assert.True(Contains(put.Body, png), "上傳的內容要包含圖片");

        fake.Objects[$"media/{id}"] = (png, "image/png");
        var got = await store.GetAsync(id, Ct);
        Assert.NotNull(got);
        Assert.Equal(png, got.Value.Data);
        Assert.Equal("image/png", got.Value.ContentType);
        Assert.Null(await store.GetAsync(Guid.NewGuid(), Ct));

        var ids = Enumerable.Range(0, 1001).Select(_ => Guid.NewGuid()).Prepend(id).ToList();
        await store.DeleteAsync(ids, Ct);
        var deletes = fake.Requests.Where(r => r.Method == HttpMethod.Post && r.Query.Contains("delete")).ToList();
        Assert.Equal(2, deletes.Count);   // 一次最多 1000 個
        var body = Encoding.UTF8.GetString(deletes[0].Body);
        Assert.Contains($"<Key>media/{id}</Key>", body);
    }

    [Fact]
    public async Task 刪除失敗不丟例外_不擋住刪除帳號()
    {
        var fake = new FakeS3 { FailDeletes = true };
        var store = new S3MediaStore(fake.Client(), "lc-media", NullLogger<S3MediaStore>.Instance);
        await store.DeleteAsync([Guid.NewGuid()], Ct);
        Assert.Single(fake.Requests);
    }

    private static bool Contains(byte[] haystack, byte[] needle)
    {
        for (var i = 0; i + needle.Length <= haystack.Length; i++)
            if (haystack.AsSpan(i, needle.Length).SequenceEqual(needle))
                return true;
        return false;
    }

    private sealed record Recorded(HttpMethod Method, string Path, string Query, string? ContentType, string? CacheControl, byte[] Body);

    /// <summary>假的 S3：只認得這裡用到的四種請求</summary>
    private sealed class FakeS3 : HttpMessageHandler
    {
        public List<Recorded> Requests { get; } = [];
        public Dictionary<string, (byte[] Data, string ContentType)> Objects { get; } = [];
        public bool FailDeletes { get; init; }

        public IAmazonS3 Client() => new AmazonS3Client(new BasicAWSCredentials("test", "test"), new AmazonS3Config
        {
            ServiceURL = "http://s3.test",
            ForcePathStyle = true,
            AuthenticationRegion = "ap-northeast-1",
            MaxErrorRetry = 0,
            HttpClientFactory = new Factory(this)
        });

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var body = request.Content is null ? [] : await request.Content.ReadAsByteArrayAsync(ct);
            var path = request.RequestUri!.AbsolutePath;
            Requests.Add(new Recorded(request.Method, path, request.RequestUri.Query, request.Content?.Headers.ContentType?.MediaType,
                request.Headers.CacheControl?.ToString() ?? (request.Headers.TryGetValues("Cache-Control", out var cc) ? string.Join(",", cc) : null), body));

            if (request.Method == HttpMethod.Put)
                return new HttpResponseMessage(HttpStatusCode.OK) { Headers = { ETag = new System.Net.Http.Headers.EntityTagHeaderValue("\"abc\"") }, Content = new ByteArrayContent([]) };

            if (request.Method == HttpMethod.Get)
            {
                var key = path["/lc-media/".Length..];
                if (!Objects.TryGetValue(key, out var obj))
                    return Xml(HttpStatusCode.NotFound, "<Error><Code>NoSuchKey</Code><Message>not found</Message></Error>");
                var content = new ByteArrayContent(obj.Data);
                content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(obj.ContentType);
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
            }

            if (FailDeletes)
                return Xml(HttpStatusCode.InternalServerError, "<Error><Code>InternalError</Code><Message>boom</Message></Error>");
            return Xml(HttpStatusCode.OK, "<DeleteResult xmlns=\"http://s3.amazonaws.com/doc/2006-03-01/\"></DeleteResult>");
        }

        private static HttpResponseMessage Xml(HttpStatusCode status, string xml) =>
            new(status) { Content = new StringContent("<?xml version=\"1.0\" encoding=\"UTF-8\"?>" + xml, Encoding.UTF8, "application/xml") };

        private sealed class Factory(HttpMessageHandler handler) : HttpClientFactory
        {
            public override HttpClient CreateHttpClient(IClientConfig clientConfig) => new(handler, disposeHandler: false);
        }
    }
}
