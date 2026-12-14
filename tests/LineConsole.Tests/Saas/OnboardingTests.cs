using System.Net;
using LineConsole.Application.Jobs;
using LineConsole.Infrastructure.Data;
using LineConsole.Infrastructure.Data.EfEntities.Saas;
using LineConsole.Infrastructure.Demo.FakeLine;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LineConsole.Tests.Saas;

/// <summary>
/// M6 新手引導：綁定官方帳號時自動向 LINE 設定 Webhook、測試連線；背景匯入現有好友（分頁、重跑不重複、未認證帳號給清楚的說明）。
/// 這個測試主機假裝有對外的 https 網址，所以會真的（向模擬 LINE）設定 Webhook。
/// </summary>
public sealed class OnboardingTests(OnboardingTests.App app) : IClassFixture<OnboardingTests.App>
{
    public sealed class App : SaasTestApp
    {
        protected override void Configure(IWebHostBuilder builder) =>
            builder.UseSetting("LineConsole:PublicUrl", "https://console.example.com/")
                .ConfigureTestServices(s => s.AddScoped<IJobHandler, FlakyJob>());
    }

    private readonly Api _anon = new(app.CreateApiClient());
    private FakeLineStore Line => app.Services.GetRequiredService<FakeLineStore>();

    [Fact]
    public async Task 綁定官方帳號_自動設定Webhook網址並測試成功()
    {
        var owner = await _anon.SignUpAsync(Api.NewEmail("hook"));
        var token = "token-" + Guid.NewGuid().ToString("N");
        var account = await owner.AddAccountAsync(token: token);
        var id = account.GetProperty("id").GetString();

        var expected = $"https://console.example.com/api/webhooks/line/{id}";
        Assert.Equal("Configured", account.GetProperty("webhookStatus").GetString());
        Assert.Equal(expected, account.GetProperty("webhookUrl").GetString());
        Assert.Equal(expected, Line[token].WebhookEndpoint);

        // 店家在 LINE 後台亂改了網址：按「重新設定」改回來
        Line[token].WebhookEndpoint = "https://somewhere.else/hook";
        var fixedAccount = await owner.OkAsync(owner.PostAsync($"/api/accounts/{id}/webhook"));
        Assert.Equal("Configured", fixedAccount.GetProperty("webhookStatus").GetString());
        Assert.Equal(expected, Line[token].WebhookEndpoint);
    }

    [Fact]
    public async Task 匯入好友_分頁抓完_重跑不會重複()
    {
        var owner = await _anon.SignUpAsync(Api.NewEmail("import"));
        var token = "token-" + Guid.NewGuid().ToString("N");
        var followers = Enumerable.Range(0, 2345).Select(i => $"U{Guid.NewGuid():N}").ToList();
        Line[token].AddFollowers(followers);

        var account = await owner.AddAccountAsync(token: token);
        var id = account.GetProperty("id").GetString();

        // 綁定時已經排好匯入工作，背景執行
        var status = await owner.OkAsync(owner.GetAsync($"/api/accounts/{id}/friends/import"));
        Assert.Equal("pending", status.GetProperty("job").GetProperty("status").GetString());
        await app.RunJobsAsync();

        status = await owner.OkAsync(owner.GetAsync($"/api/accounts/{id}/friends/import"));
        Assert.Equal("succeeded", status.GetProperty("job").GetProperty("status").GetString());
        var progress = status.GetProperty("progress");
        Assert.Equal(2345, progress.GetProperty("fetched").GetInt32());
        Assert.Equal(2345, progress.GetProperty("added").GetInt32());
        Assert.True(progress.GetProperty("done").GetBoolean());

        var friends = await owner.OkAsync(owner.GetAsync($"/api/accounts/{id}/friends?pageSize=5"));
        Assert.Equal(2345, friends.GetProperty("total").GetInt32());
        Assert.All(friends.GetProperty("items").EnumerateArray(), f => Assert.False(string.IsNullOrEmpty(f.GetProperty("displayName").GetString())));

        // 再匯入一次：多了 5 個新好友，舊的跳過
        Line[token].AddFollowers(Enumerable.Range(0, 5).Select(_ => $"U{Guid.NewGuid():N}"));
        await owner.OkAsync(owner.PostAsync($"/api/accounts/{id}/friends/import"));
        await app.RunJobsAsync();
        progress = (await owner.OkAsync(owner.GetAsync($"/api/accounts/{id}/friends/import"))).GetProperty("progress");
        Assert.Equal(5, progress.GetProperty("added").GetInt32());
        Assert.Equal(2345, progress.GetProperty("skipped").GetInt32());
    }

    [Fact]
    public async Task 未認證帳號不能匯入_給清楚的說明_不重試()
    {
        var owner = await _anon.SignUpAsync(Api.NewEmail("unverified"));
        var token = "token-" + Guid.NewGuid().ToString("N");
        Line[token].IsVerified = false;
        var id = (await owner.AddAccountAsync(token: token)).GetProperty("id").GetString();

        await app.RunJobsAsync();
        var job = (await owner.OkAsync(owner.GetAsync($"/api/accounts/{id}/friends/import"))).GetProperty("job");
        Assert.Equal("failed", job.GetProperty("status").GetString());
        Assert.Equal(1, job.GetProperty("attempts").GetInt32());
        Assert.Contains("認證帳號", job.GetProperty("lastError").GetString());
    }

    [Fact]
    public async Task 綁定時偵測認證帳號_店家開通後按重新檢查會更新()
    {
        var owner = await _anon.SignUpAsync(Api.NewEmail("caps"));
        var token = "token-" + Guid.NewGuid().ToString("N");
        Line[token].IsVerified = false;
        var account = await owner.AddAccountAsync(token: token);
        var id = account.GetProperty("id").GetString();

        // 一般帳號：LINE 不開放好友名單 → 畫面要說明「舊好友要互動後才會出現」
        Assert.False(account.GetProperty("followersApiAvailable").GetBoolean());
        Assert.Equal("Unknown", account.GetProperty("plan").GetString());
        Assert.False(account.GetProperty("lineAutoReplyOffConfirmed").GetBoolean());

        // 店家去 LINE 申請認證通過了，回來按「重新檢查」
        Line[token].IsVerified = true;
        var rechecked = await owner.OkAsync(owner.PostAsync($"/api/accounts/{id}/check"));
        Assert.True(rechecked.GetProperty("followersApiAvailable").GetBoolean());
        Assert.True(rechecked.TryGetProperty("capabilitiesCheckedAt", out var at) && at.ValueKind == System.Text.Json.JsonValueKind.String);
    }

    [Fact]
    public async Task 店家設定LINE方案與確認關掉LINE自動回應_存起來_成員只能看()
    {
        var owner = await _anon.SignUpAsync(Api.NewEmail("plan"));
        var id = (await owner.AddAccountAsync()).GetProperty("id").GetString();

        var updated = await owner.OkAsync(owner.PutAsync($"/api/accounts/{id}/setup", new { plan = "Light", lineAutoReplyOffConfirmed = true }));
        Assert.Equal("Light", updated.GetProperty("plan").GetString());
        Assert.True(updated.GetProperty("lineAutoReplyOffConfirmed").GetBoolean());

        // 只改一項，另一項不變
        updated = await owner.OkAsync(owner.PutAsync($"/api/accounts/{id}/setup", new { plan = "Standard" }));
        Assert.Equal("Standard", updated.GetProperty("plan").GetString());
        Assert.True(updated.GetProperty("lineAutoReplyOffConfirmed").GetBoolean());

        var listed = (await owner.OkAsync(owner.GetAsync("/api/accounts"))).EnumerateArray().Single();
        Assert.Equal("Standard", listed.GetProperty("plan").GetString());

        // 一般成員：可以重新檢查、不能改設定
        var staffEmail = Api.NewEmail("s");
        await owner.OkAsync(owner.PostAsync("/api/workspace/invitations", new { email = staffEmail, role = "Member" }));
        var staff = await _anon.SignUpAsync(staffEmail, invitationToken: app.LatestLink(staffEmail, "invite/").Split('/').Last());
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.PutAsync($"/api/accounts/{id}/setup", new { plan = "Light" })).Status);
        Assert.Equal(HttpStatusCode.OK, (await staff.PostAsync($"/api/accounts/{id}/check")).Status);
    }

    [Fact]
    public async Task 一般成員不能開始匯入()
    {
        var owner = await _anon.SignUpAsync(Api.NewEmail("o"));
        var id = (await owner.AddAccountAsync()).GetProperty("id").GetString();
        var staffEmail = Api.NewEmail("s");
        await owner.OkAsync(owner.PostAsync("/api/workspace/invitations", new { email = staffEmail, role = "Member" }));
        var staff = await _anon.SignUpAsync(staffEmail, invitationToken: app.LatestLink(staffEmail, "invite/").Split('/').Last());

        Assert.Equal(HttpStatusCode.Forbidden, (await staff.PostAsync($"/api/accounts/{id}/friends/import")).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.PostAsync($"/api/accounts/{id}/webhook")).Status);
        Assert.Equal(HttpStatusCode.OK, (await staff.GetAsync($"/api/accounts/{id}/friends/import")).Status);
    }

    [Fact]
    public async Task 背景工作失敗會等一下重試_超過次數標失敗()
    {
        Guid jobId;
        using (var scope = app.Services.CreateScope())
            jobId = await scope.ServiceProvider.GetRequiredService<IJobQueue>().EnqueueAsync(FlakyJob.JobType, new { }, maxAttempts: 2,
                ct: TestContext.Current.CancellationToken);

        await app.RunJobsAsync();
        var job = await LoadAsync(jobId);
        Assert.Equal(BackgroundJobStatus.Pending, job.Status);       // 失敗一次：放回佇列，晚一點再試
        Assert.Equal(1, job.Attempts);
        Assert.True(job.RunAfter > DateTime.UtcNow.AddSeconds(20));
        Assert.Contains("暫時失敗", job.LastError);

        // 假裝時間到了
        await UpdateAsync(jobId, j => j.RunAfter = DateTime.UtcNow.AddSeconds(-1));
        await app.RunJobsAsync();
        job = await LoadAsync(jobId);
        Assert.Equal(BackgroundJobStatus.Failed, job.Status);
        Assert.Equal(2, job.Attempts);
        Assert.NotNull(job.CompletedAt);
    }

    private async Task<BackgroundJobEntity> LoadAsync(Guid id)
    {
        using var scope = app.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().BackgroundJobs.AsNoTracking()
            .FirstAsync(j => j.Id == id, TestContext.Current.CancellationToken);
    }

    private async Task UpdateAsync(Guid id, Action<BackgroundJobEntity> change)
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var job = await db.BackgroundJobs.FirstAsync(j => j.Id == id, TestContext.Current.CancellationToken);
        change(job);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>永遠失敗的工作（測重試）</summary>
    private sealed class FlakyJob : IJobHandler
    {
        public const string JobType = "test.flaky";
        public string Type => JobType;
        public Task HandleAsync(JobContext context, CancellationToken ct) => throw new InvalidOperationException("暫時失敗");
    }
}
