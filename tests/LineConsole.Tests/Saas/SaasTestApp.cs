using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using LineConsole.Application.Jobs;
using LineConsole.Infrastructure.Email;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace LineConsole.Tests.Saas;

/// <summary>
/// SaaS 功能的測試主機：展示模式（模擬 LINE），背景服務都關掉，由測試自己叫 RunDueAsync。
/// 子類別可以再加設定（例如要求驗證 Email、對外網址）。
/// </summary>
public class SaasTestApp : WebApplicationFactory<Program>
{
    protected virtual void Configure(IWebHostBuilder builder)
    {
    }

    protected sealed override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseTestEnvironment()
            .UseSetting("LineConsole:Mode", "Demo")
            .UseSetting("LineConsole:Scheduler:Enabled", "false")
            .UseSetting("LineConsole:Jobs:WorkerEnabled", "false");
        Configure(builder);
    }

    public DevEmailOutbox Outbox => Services.GetRequiredService<DevEmailOutbox>();

    /// <summary>處理所有到期的背景工作</summary>
    public async Task RunJobsAsync()
    {
        using var scope = Services.CreateScope();
        var runner = scope.ServiceProvider.GetRequiredService<IJobRunner>();
        while (await runner.RunDueAsync(10, TestContext.Current.CancellationToken) > 0)
        {
        }
    }

    /// <summary>寄給這個 Email 的最新一封信裡的連結（含 token）</summary>
    public string LatestLink(string to, string pathPrefix)
    {
        var mail = Outbox.List(to).FirstOrDefault() ?? throw new InvalidOperationException($"沒有寄給 {to} 的信");
        var match = Regex.Match(mail.TextBody, $@"https?://\S*/{Regex.Escape(pathPrefix)}\S*");
        Assert.True(match.Success, $"信裡找不到 {pathPrefix} 連結：{mail.TextBody}");
        return match.Value;
    }

    public static Dictionary<string, string> Query(string url) =>
        new Uri(url).Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => p.Split('=', 2))
            .ToDictionary(p => p[0], p => Uri.UnescapeDataString(p[1]));
}

/// <summary>測試用的 API 呼叫：帶 Bearer token，可以指定工作區</summary>
public sealed class Api(HttpClient client, string? token = null, Guid? workspaceId = null)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public string? Token { get; } = token;
    public Guid? WorkspaceId { get; } = workspaceId;

    public Api As(string token) => new(client, token, WorkspaceId);
    public Api InWorkspace(Guid workspaceId) => new(client, Token, workspaceId);

    public async Task<(HttpStatusCode Status, JsonElement Body)> SendAsync(HttpMethod method, string url, object? json = null)
    {
        var req = new HttpRequestMessage(method, url) { Content = json is null ? null : JsonContent.Create(json) };
        if (Token is not null) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token);
        if (WorkspaceId is not null) req.Headers.Add("X-Workspace-Id", WorkspaceId.ToString());
        var res = await client.SendAsync(req, Ct);
        var text = await res.Content.ReadAsStringAsync(Ct);
        return (res.StatusCode, text.Length == 0 ? default : JsonDocument.Parse(text).RootElement.Clone());
    }

    public Task<(HttpStatusCode Status, JsonElement Body)> GetAsync(string url) => SendAsync(HttpMethod.Get, url);
    public Task<(HttpStatusCode Status, JsonElement Body)> PostAsync(string url, object? json = null) => SendAsync(HttpMethod.Post, url, json ?? new { });
    public Task<(HttpStatusCode Status, JsonElement Body)> PutAsync(string url, object json) => SendAsync(HttpMethod.Put, url, json);
    public Task<(HttpStatusCode Status, JsonElement Body)> DeleteAsync(string url) => SendAsync(HttpMethod.Delete, url);

    /// <summary>成功的話回傳 data；失敗就讓測試失敗並印出回應</summary>
    public async Task<JsonElement> OkAsync(Task<(HttpStatusCode Status, JsonElement Body)> call)
    {
        var (status, body) = await call;
        Assert.True(status == HttpStatusCode.OK, $"預期 200，實際 {(int)status}：{body}");
        return body.GetProperty("data");
    }

    /// <summary>註冊並登入，回傳帶 token 的 Api</summary>
    public async Task<Api> SignUpAsync(string email, string password = "Passw0rd", string displayName = "店長", string? invitationToken = null)
    {
        await OkAsync(PostAsync("/api/auth/register", new { email, password, displayName, invitationToken }));
        return await LoginAsync(email, password);
    }

    public async Task<Api> LoginAsync(string email, string password = "Passw0rd")
    {
        var data = await OkAsync(PostAsync("/api/auth/login", new { email, password }));
        return new Api(client, data.GetProperty("token").GetString()!, WorkspaceId);
    }

    public static string NewEmail(string prefix = "user") => $"{prefix}-{Guid.NewGuid():N}@example.com";

    /// <summary>新增一個官方帳號（模擬 LINE 接受任何 token）</summary>
    public Task<JsonElement> AddAccountAsync(string? channelId = null, string? token = null, string name = "測試店") =>
        OkAsync(PostAsync("/api/accounts", new
        {
            channelName = name,
            channelId = channelId ?? Random.Shared.NextInt64(3_000_000_000, 9_999_999_999).ToString(),
            channelSecret = "secret-" + Guid.NewGuid().ToString("N"),
            channelAccessToken = token ?? "token-" + Guid.NewGuid().ToString("N")
        }));
}
