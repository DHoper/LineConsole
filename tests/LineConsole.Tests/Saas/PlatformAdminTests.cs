using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using LineConsole.Application.Broadcasts;
using LineConsole.Application.Webhooks;
using LineConsole.Domain.Entities;
using LineConsole.Infrastructure.Data;
using LineConsole.Infrastructure.Demo;
using LineConsole.Infrastructure.Demo.FakeLine;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LineConsole.Tests.Saas;

/// <summary>
/// 內部測試期間只開放受邀者註冊；平台管理員在管理後台寄開店邀請、看店家和用量、停用店家。
/// </summary>
public sealed class PlatformAdminTests(PlatformAdminTests.App app) : IClassFixture<PlatformAdminTests.App>
{
    public const string AdminEmail = "platform-admin@example.com";
    public const string AdminPassword = "Adm1nPassw0rd";

    public sealed class App : SaasTestApp
    {
        protected override void Configure(IWebHostBuilder builder) =>
            builder.UseSetting("LineConsole:Registration:InviteOnly", "true")
                .UseSetting("LineConsole:Auth:RequireConfirmedEmail", "true")
                .UseSetting("LineConsole:Webhook:WorkerEnabled", "false")
                .UseSetting("Seed:AdminEmail", AdminEmail)
                .UseSetting("Seed:AdminPassword", AdminPassword);
    }

    private readonly Api _anon = new(app.CreateApiClient());
    private FakeLineStore Line => app.Services.GetRequiredService<FakeLineStore>();
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private Task<Api> AdminAsync() => _anon.LoginAsync(AdminEmail, AdminPassword);

    private static string? ErrorCode(JsonElement body) => body.GetProperty("error").GetProperty("code").GetString();

    /// <summary>管理員寄開店邀請，回傳信裡連結的邀請碼</summary>
    private async Task<string> InviteAsync(Api admin, string email, string? note = null)
    {
        await admin.OkAsync(admin.PostAsync("/api/admin/invitations", new { email, note }));
        return SaasTestApp.Query(app.LatestLink(email, "auth/register"))["signup"];
    }

    private async Task<Api> SignUpWithInviteAsync(string email)
    {
        var admin = await AdminAsync();
        var signup = await InviteAsync(admin, email);
        await _anon.OkAsync(_anon.PostAsync("/api/auth/register", new { email, password = "Passw0rd", displayName = "店長", signupToken = signup }));
        return await _anon.LoginAsync(email);
    }

    [Fact]
    public async Task 只開放受邀者_沒有邀請不能自己開店_被店家邀請當成員還是可以()
    {
        var info = await _anon.OkAsync(_anon.GetAsync("/api/system/info"));
        Assert.True(info.GetProperty("inviteOnly").GetBoolean());

        var (status, body) = await _anon.PostAsync("/api/auth/register", new { email = Api.NewEmail("walkin"), password = "Passw0rd", displayName = "路人" });
        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Equal("REGISTRATION_INVITE_ONLY", ErrorCode(body));

        // 受邀的店家邀請同事：同事不用開店邀請，照樣可以註冊加入
        var owner = await SignUpWithInviteAsync(Api.NewEmail("owner"));
        var staff = Api.NewEmail("staff");
        await owner.OkAsync(owner.PostAsync("/api/workspace/invitations", new { email = staff, role = "Member" }));
        var token = app.LatestLink(staff, "invite/").Split("/invite/")[1];
        var member = await _anon.SignUpAsync(staff, invitationToken: token);
        var me = await member.OkAsync(member.GetAsync("/api/auth/me"));
        Assert.Equal("Member", Assert.Single(me.GetProperty("workspaces").EnumerateArray()).GetProperty("role").GetString());
    }

    [Fact]
    public async Task 開店邀請_用連結註冊不用再驗證Email_只能用一次_Email要一樣_可以取消()
    {
        var admin = await AdminAsync();
        var email = Api.NewEmail("shop");
        var signup = await InviteAsync(admin, email, "我妹的網拍");

        var preview = await _anon.OkAsync(_anon.GetAsync($"/api/auth/signup-invitations/{Uri.EscapeDataString(signup)}"));
        Assert.Equal(email, preview.GetProperty("email").GetString());
        Assert.Equal("pending", preview.GetProperty("status").GetString());

        var (status, body) = await _anon.PostAsync("/api/auth/register", new { email = Api.NewEmail("other"), password = "Passw0rd", displayName = "別人", signupToken = signup });
        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Equal("INVITATION_EMAIL_MISMATCH", ErrorCode(body));

        await _anon.OkAsync(_anon.PostAsync("/api/auth/register", new { email, password = "Passw0rd", displayName = "妹妹", workspaceName = "妹妹的網拍", signupToken = signup }));
        // 這個環境要驗證 Email 才能登入；邀請信已經證明信箱是他的，所以直接可以登入
        var shop = await _anon.LoginAsync(email);
        var me = await shop.OkAsync(shop.GetAsync("/api/auth/me"));
        Assert.True(me.GetProperty("emailConfirmed").GetBoolean());
        Assert.Equal("妹妹的網拍", Assert.Single(me.GetProperty("workspaces").EnumerateArray()).GetProperty("name").GetString());

        (status, body) = await _anon.PostAsync("/api/auth/register", new { email = "again-" + email, password = "Passw0rd", displayName = "再一次", signupToken = signup });
        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Equal("INVITATION_ACCEPTED", ErrorCode(body));

        var invitations = await admin.OkAsync(admin.GetAsync("/api/admin/invitations"));
        var row = invitations.EnumerateArray().Single(i => i.GetProperty("email").GetString() == email);
        Assert.Equal("accepted", row.GetProperty("status").GetString());
        Assert.Equal("我妹的網拍", row.GetProperty("note").GetString());

        // 已經註冊過的人不用再邀請
        (status, body) = await admin.PostAsync("/api/admin/invitations", new { email });
        Assert.Equal("USER_EXISTS", ErrorCode(body));

        // 取消邀請：連結不能用了
        var cancelled = Api.NewEmail("cancel");
        var cancelledToken = await InviteAsync(admin, cancelled);
        var id = (await admin.OkAsync(admin.GetAsync("/api/admin/invitations"))).EnumerateArray()
            .Single(i => i.GetProperty("email").GetString() == cancelled).GetProperty("id").GetString();
        await admin.OkAsync(admin.DeleteAsync($"/api/admin/invitations/{id}"));
        (status, body) = await _anon.PostAsync("/api/auth/register", new { email = cancelled, password = "Passw0rd", displayName = "x", signupToken = cancelledToken });
        Assert.Equal("INVITATION_REVOKED", ErrorCode(body));
    }

    [Fact]
    public async Task 一般店家不能用管理後台()
    {
        var owner = await SignUpWithInviteAsync(Api.NewEmail("plain"));
        foreach (var url in new[] { "/api/admin/overview", "/api/admin/workspaces", "/api/admin/users", "/api/admin/invitations" })
            Assert.Equal(HttpStatusCode.Forbidden, (await owner.GetAsync(url)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.PostAsync("/api/admin/invitations", new { email = Api.NewEmail("x") })).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _anon.GetAsync("/api/admin/overview")).Status);
    }

    [Fact]
    public async Task 停用店家_打不開後台_自動回覆和預約推播暫停_恢復後照常()
    {
        var admin = await AdminAsync();
        var owner = await SignUpWithInviteAsync(Api.NewEmail("paused"));
        var token = "token-" + Guid.NewGuid().ToString("N");
        Line[token].AddFollowers(Enumerable.Range(0, 3).Select(_ => "U" + Guid.NewGuid().ToString("N")));
        var accountId = Guid.Parse((await owner.AddAccountAsync(token: token)).GetProperty("id").GetString()!);
        await app.RunJobsAsync();
        await owner.OkAsync(owner.PutAsync($"/api/accounts/{accountId}/auto-reply/welcome",
            new { enabled = true, messages = new[] { new { type = "text", text = "歡迎！" } } }));
        var broadcast = (await owner.OkAsync(owner.PostAsync($"/api/accounts/{accountId}/broadcasts",
            new { name = "預約的推播", audience = "All", messages = new[] { new { type = "text", text = "週末優惠" } } }))).GetProperty("id").GetString()!;
        await owner.OkAsync(owner.PostAsync($"/api/accounts/{accountId}/broadcasts/{broadcast}/schedule", new { scheduledAt = DateTime.UtcNow.AddMinutes(10) }));

        var workspaceId = (await owner.OkAsync(owner.GetAsync("/api/auth/me"))).GetProperty("workspaces")[0].GetProperty("id").GetString();
        var listed = (await admin.OkAsync(admin.GetAsync("/api/admin/workspaces"))).EnumerateArray().Single(w => w.GetProperty("id").GetString() == workspaceId);
        Assert.Equal(1, listed.GetProperty("accounts").GetInt32());
        Assert.Equal(3, listed.GetProperty("friends").GetInt32());

        await admin.OkAsync(admin.PostAsync($"/api/admin/workspaces/{workspaceId}/disable", new { reason = "測試結束" }));

        var (status, body) = await owner.GetAsync("/api/accounts");
        Assert.Equal(HttpStatusCode.Forbidden, status);
        Assert.Equal("WORKSPACE_DISABLED", ErrorCode(body));
        Assert.Contains("測試結束", body.GetProperty("error").GetProperty("message").GetString());

        // 加好友：不自動回覆
        var follow = DemoWebhookSimulator.Event("follow", "U" + Guid.NewGuid().ToString("N"), DateTime.UtcNow, Random.Shared);
        await SendAsync(accountId, follow);
        Assert.DoesNotContain(Line[token].Replies, r => r.Token == (string)follow["replyToken"]!);

        // 預約時間到了：不發，標成沒發出
        await DueNowAsync(broadcast);
        await app.RunJobsAsync();
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var b = await db.Broadcasts.AsNoTracking().SingleAsync(x => x.Id == Guid.Parse(broadcast), Ct);
            Assert.Equal(BroadcastStatus.Failed, b.Status);
            Assert.Equal(0, b.SentCount);
            Assert.Contains("暫停使用", b.LastError);
        }

        // 恢復：照常使用，操作紀錄看得到 LineConsole 停用、恢復過
        await admin.OkAsync(admin.PostAsync($"/api/admin/workspaces/{workspaceId}/enable"));
        await owner.OkAsync(owner.GetAsync("/api/accounts"));
        var again = DemoWebhookSimulator.Event("follow", "U" + Guid.NewGuid().ToString("N"), DateTime.UtcNow, Random.Shared);
        await SendAsync(accountId, again);
        Assert.Contains(Line[token].Replies, r => r.Token == (string)again["replyToken"]!);

        var logs = await owner.OkAsync(owner.GetAsync("/api/workspace/audit-logs"));
        var actions = logs.GetProperty("items").EnumerateArray().Select(l => l.GetProperty("action").GetString()).ToList();
        Assert.Contains("workspace.disabled", actions);
        Assert.Contains("workspace.enabled", actions);
    }

    [Fact]
    public async Task 總覽和使用者列表()
    {
        var admin = await AdminAsync();
        var email = Api.NewEmail("listed");
        await SignUpWithInviteAsync(email);

        var overview = await admin.OkAsync(admin.GetAsync("/api/admin/overview"));
        Assert.True(overview.GetProperty("inviteOnly").GetBoolean());
        Assert.True(overview.GetProperty("workspaces").GetInt32() >= 2);

        var users = await admin.OkAsync(admin.GetAsync("/api/admin/users"));
        var me = users.EnumerateArray().Single(u => u.GetProperty("email").GetString() == AdminEmail);
        Assert.True(me.GetProperty("isPlatformAdmin").GetBoolean());
        var shop = users.EnumerateArray().Single(u => u.GetProperty("email").GetString() == email);
        Assert.False(shop.GetProperty("isPlatformAdmin").GetBoolean());
        Assert.Contains("擁有者", Assert.Single(shop.GetProperty("workspaces").EnumerateArray()).GetString());
    }

    private async Task SendAsync(Guid accountId, params JsonObject[] events)
    {
        using var scope = app.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<DemoWebhookSimulator>().SendAsync(accountId, events, Ct);
        var processor = scope.ServiceProvider.GetRequiredService<IWebhookEventProcessor>();
        while (await processor.ProcessPendingAsync(100, Ct) > 0)
        {
        }
    }

    /// <summary>把預約推播和它的背景工作改成「現在就該跑」</summary>
    private async Task DueNowAsync(string broadcastId)
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var past = DateTime.UtcNow.AddSeconds(-1);
        await db.BackgroundJobs.Where(j => j.Payload.Contains(broadcastId)).ExecuteUpdateAsync(s => s.SetProperty(j => j.RunAfter, past), Ct);
    }
}
