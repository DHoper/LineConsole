using LineConsole.Application.Common.Interfaces;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace LineConsole.Tests.Saas;

/// <summary>
/// 寄信失敗（例如 AWS 寄信還在試用模式，只能寄給驗證過的信箱）時，邀請照樣建立，
/// 回應裡有邀請連結，讓邀請的人自己用 LINE 傳給對方。
/// </summary>
public sealed class InviteLinkTests(InviteLinkTests.App app) : IClassFixture<InviteLinkTests.App>
{
    private const string AdminEmail = "link-admin@example.com";
    private const string AdminPassword = "Adm1nPassw0rd";

    public sealed class App : SaasTestApp
    {
        protected override void Configure(IWebHostBuilder builder) =>
            builder.UseSetting("LineConsole:Registration:InviteOnly", "true")
                .UseSetting("LineConsole:Webhook:WorkerEnabled", "false")
                .UseSetting("Seed:AdminEmail", AdminEmail)
                .UseSetting("Seed:AdminPassword", AdminPassword)
                .ConfigureTestServices(s => s.AddSingleton<IEmailSender, FailingEmailSender>());
    }

    private sealed class FailingEmailSender : IEmailSender
    {
        public Task SendAsync(EmailMessage message, CancellationToken ct = default) =>
            throw new InvalidOperationException("Email address is not verified (sandbox)");
    }

    private readonly Api _anon = new(app.CreateApiClient());

    [Fact]
    public async Task 信寄不出去_開店邀請和店員邀請照樣建立_回傳連結可以自己傳()
    {
        var admin = await _anon.LoginAsync(AdminEmail, AdminPassword);

        // 開店邀請：信寄不出去，但有連結，用連結就能註冊
        var ownerEmail = Api.NewEmail("owner");
        var invite = await admin.OkAsync(admin.PostAsync("/api/admin/invitations", new { email = ownerEmail }));
        Assert.False(invite.GetProperty("emailSent").GetBoolean());
        var link = invite.GetProperty("link").GetString()!;
        Assert.Contains("auth/register?signup=", link);
        var signup = SaasTestApp.Query(link)["signup"];
        await _anon.OkAsync(_anon.PostAsync("/api/auth/register", new { email = ownerEmail, password = "Passw0rd", displayName = "店長", signupToken = signup }));
        var owner = await _anon.LoginAsync(ownerEmail);

        // 列表不會再給連結（只在建立時看得到一次）
        var list = await admin.OkAsync(admin.GetAsync("/api/admin/invitations"));
        Assert.All(list.EnumerateArray(), i => Assert.True(i.GetProperty("link").ValueKind == System.Text.Json.JsonValueKind.Null));

        // 店員邀請：一樣回傳連結，用連結註冊加入
        var staffEmail = Api.NewEmail("staff");
        var staffInvite = await owner.OkAsync(owner.PostAsync("/api/workspace/invitations", new { email = staffEmail, role = "Member" }));
        Assert.False(staffInvite.GetProperty("emailSent").GetBoolean());
        var staffLink = staffInvite.GetProperty("link").GetString()!;
        var token = Uri.UnescapeDataString(staffLink[(staffLink.IndexOf("invite/", StringComparison.Ordinal) + "invite/".Length)..]);
        var staff = await _anon.SignUpAsync(staffEmail, invitationToken: token);
        var team = await owner.OkAsync(owner.GetAsync("/api/workspace/team"));
        Assert.Contains(team.GetProperty("members").EnumerateArray(), m => m.GetProperty("email").GetString() == staffEmail);
        Assert.NotNull(staff);
    }
}
