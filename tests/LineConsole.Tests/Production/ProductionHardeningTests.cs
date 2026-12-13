using System.Net;
using System.Net.Http.Json;
using LineConsole.Server.Security;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace LineConsole.Tests.Production;

/// <summary>
/// 正式環境的防護：健康檢查、只接受 CloudFront 轉來的請求、訪客真實 IP、限流、安全標頭。
/// </summary>
public sealed class ProductionHardeningTests
{
    private const string Secret = "test-origin-secret-0123456789";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>展示模式＋可以指定額外設定（例如 CloudFront 驗證標頭、限流次數）</summary>
    private sealed class App(params (string Key, string Value)[] settings) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseTestEnvironment()
                .UseSetting("LineConsole:Mode", "Demo")
                .UseSetting("LineConsole:Scheduler:Enabled", "false")
                .UseSetting("LineConsole:Webhook:WorkerEnabled", "false");
            foreach (var (key, value) in settings)
                builder.UseSetting(key, value);
        }
    }

    private static HttpRequestMessage ViaCloudFront(HttpMethod method, string url, string viewer = "203.0.113.10:51234", object? json = null)
    {
        var req = new HttpRequestMessage(method, url);
        req.Headers.Add(EdgeProxyMiddleware.OriginHeader, Secret);
        req.Headers.Add(EdgeProxyMiddleware.ViewerAddressHeader, viewer);
        if (json is not null)
            req.Content = JsonContent.Create(json);
        return req;
    }

    [Fact]
    public async Task 健康檢查_活著與資料庫都正常()
    {
        await using var app = new App();
        var client = app.CreateApiClient();

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/healthz", Ct)).StatusCode);
        var ready = await client.GetAsync("/readyz", Ct);
        Assert.Equal(HttpStatusCode.OK, ready.StatusCode);
        Assert.Equal("Healthy", await ready.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task 設了驗證標頭_沒經過CloudFront的請求一律拒絕_健康檢查例外()
    {
        await using var app = new App(("LineConsole:Edge:OriginSecret", Secret));
        var client = app.CreateApiClient();

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/system/info", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/", Ct)).StatusCode);

        var wrong = new HttpRequestMessage(HttpMethod.Get, "/api/system/info");
        wrong.Headers.Add(EdgeProxyMiddleware.OriginHeader, "guess");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.SendAsync(wrong, Ct)).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(ViaCloudFront(HttpMethod.Get, "/api/system/info"), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/healthz", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/readyz", Ct)).StatusCode);
    }

    [Fact]
    public async Task 追蹤連結限流_同一個訪客狂點會被擋_圖片不限()
    {
        await using var app = new App(("LineConsole:Edge:OriginSecret", Secret), ("LineConsole:RateLimit:LinkPerMinute", "2"));
        var client = app.CreateApiClient();
        for (var i = 0; i < 2; i++)
            Assert.Equal(HttpStatusCode.NotFound, (await client.SendAsync(ViaCloudFront(HttpMethod.Get, "/r/abcdefghij"), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await client.SendAsync(ViaCloudFront(HttpMethod.Get, "/r/abcdefghij"), Ct)).StatusCode);

        // 別的好友各自計算；推播圖片（LINE 的伺服器來抓）不受影響
        Assert.Equal(HttpStatusCode.NotFound,
            (await client.SendAsync(ViaCloudFront(HttpMethod.Get, "/r/abcdefghij", viewer: "198.51.100.4:443"), Ct)).StatusCode);
        for (var i = 0; i < 3; i++)
            Assert.Equal(HttpStatusCode.NotFound, (await client.SendAsync(ViaCloudFront(HttpMethod.Get, $"/media/{Guid.NewGuid()}"), Ct)).StatusCode);
    }

    [Fact]
    public async Task 登入限流_同一個訪客超過次數回429_不同訪客各自計算()
    {
        await using var app = new App(("LineConsole:Edge:OriginSecret", Secret), ("LineConsole:RateLimit:AuthPerMinute", "3"));
        var client = app.CreateApiClient();
        var body = new { email = "nobody@example.com", password = "wrong-password1" };

        for (var i = 0; i < 3; i++)
        {
            var res = await client.SendAsync(ViaCloudFront(HttpMethod.Post, "/api/auth/login", json: body), Ct);
            Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
        }

        var limited = await client.SendAsync(ViaCloudFront(HttpMethod.Post, "/api/auth/login", json: body), Ct);
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.True(limited.Headers.RetryAfter is not null);

        // 真實 IP 取自 CloudFront-Viewer-Address：換一個訪客就有自己的額度
        var other = await client.SendAsync(ViaCloudFront(HttpMethod.Post, "/api/auth/login", viewer: "[2001:db8::7]:443", json: body), Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, other.StatusCode);
    }

    [Fact]
    public async Task 回應帶有基本安全標頭()
    {
        await using var app = new App();
        var res = await app.CreateApiClient().GetAsync("/api/system/info", Ct);

        Assert.Equal("nosniff", res.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", res.Headers.GetValues("X-Frame-Options").Single());
        Assert.True(res.Headers.Contains("Referrer-Policy"));
    }

    [Theory]
    [InlineData("203.0.113.5:443", "203.0.113.5")]
    [InlineData("2001:db8::1:443", "2001:db8::1")]
    [InlineData("[2001:db8::7]:443", "2001:db8::7")]
    public void CloudFront訪客位址_解析出IP(string header, string expected)
    {
        Assert.True(EdgeProxyMiddleware.TryParseViewerAddress(header, out var ip));
        Assert.Equal(IPAddress.Parse(expected), ip);
    }

    [Fact]
    public async Task 沒有CloudFront訪客位址時_用XForwardedFor最後一個IP_前面偽造的不算()
    {
        await using var app = new App(("LineConsole:Edge:OriginSecret", Secret), ("LineConsole:RateLimit:AuthPerMinute", "1"));
        var client = app.CreateApiClient();
        var body = new { email = "nobody@example.com", password = "wrong-password1" };

        HttpRequestMessage Req(string xff)
        {
            var req = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login") { Content = JsonContent.Create(body) };
            req.Headers.Add(EdgeProxyMiddleware.OriginHeader, Secret);
            req.Headers.Add("X-Forwarded-For", xff);
            return req;
        }

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(Req("198.51.100.1"), Ct)).StatusCode);
        // 同一個訪客在前面塞假的 IP，還是算同一個人
        Assert.Equal(HttpStatusCode.TooManyRequests, (await client.SendAsync(Req("1.2.3.4, 198.51.100.1"), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(Req("198.51.100.2"), Ct)).StatusCode);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-an-ip:443")]
    [InlineData("203.0.113.5")]
    public void CloudFront訪客位址_格式不對就不採用(string header)
    {
        Assert.False(EdgeProxyMiddleware.TryParseViewerAddress(header, out _));
    }

    [Fact]
    public void 正式模式沒有PostgreSQL連線字串_啟動就失敗()
    {
        using var app = new App(("LineConsole:Mode", "Live"), ("ConnectionStrings:DefaultConnection", ""), ("Jwt:Key", new string('k', 48)));
        var ex = Assert.ThrowsAny<Exception>(() => app.CreateApiClient());
        Assert.Contains("PostgreSQL", ex.ToString());
    }

    [Fact]
    public void 正式環境在CloudFront後面卻沒設圖片的S3_啟動就失敗()
    {
        // 連線字串隨便給一個就好：還沒連資料庫就會先因為缺 bucket 失敗
        using var app = new App(("LineConsole:Mode", "Live"), ("ConnectionStrings:DefaultConnection", "Host=127.0.0.1;Database=none;Username=x;Password=y"),
            ("Jwt:Key", new string('k', 48)), ("LineConsole:Edge:OriginSecret", Secret));
        var ex = Assert.ThrowsAny<Exception>(() => app.CreateApiClient());
        Assert.Contains("LineConsole:Media:Bucket", ex.ToString());
    }
}
