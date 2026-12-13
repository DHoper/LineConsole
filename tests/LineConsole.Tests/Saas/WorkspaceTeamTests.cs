using System.Net;
using System.Text.Json;

namespace LineConsole.Tests.Saas;

/// <summary>
/// M6 工作區與團隊：每個店家自己的工作區、資料互相隔離；邀請員工、分權限（擁有者／管理員／成員）、操作紀錄。
/// </summary>
public sealed class WorkspaceTeamTests(SaasTestApp app) : IClassFixture<SaasTestApp>
{
    private readonly Api _anon = new(app.CreateApiClient());

    private static Guid WorkspaceIdOf(JsonElement me) => me.GetProperty("workspaces")[0].GetProperty("id").GetGuid();

    [Fact]
    public async Task 註冊就有自己的工作區_自己是擁有者()
    {
        var owner = await _anon.SignUpAsync(Api.NewEmail("owner"), displayName: "王老闆");
        var me = await owner.OkAsync(owner.GetAsync("/api/auth/me"));
        var ws = Assert.Single(me.GetProperty("workspaces").EnumerateArray());
        Assert.Equal("王老闆 的店", ws.GetProperty("name").GetString());
        Assert.Equal("Owner", ws.GetProperty("role").GetString());

        var detail = await owner.OkAsync(owner.GetAsync("/api/workspace"));
        Assert.Equal(1, detail.GetProperty("memberCount").GetInt32());
        Assert.Equal(0, detail.GetProperty("accountCount").GetInt32());
    }

    [Fact]
    public async Task 不同店家的資料互相看不到()
    {
        var alice = await _anon.SignUpAsync(Api.NewEmail("alice"));
        var bob = await _anon.SignUpAsync(Api.NewEmail("bob"));
        var account = await alice.AddAccountAsync();
        var accountId = account.GetProperty("id").GetString();
        var aliceWs = WorkspaceIdOf(await alice.OkAsync(alice.GetAsync("/api/auth/me")));

        Assert.Empty((await bob.OkAsync(bob.GetAsync("/api/accounts"))).EnumerateArray());
        Assert.Equal(HttpStatusCode.NotFound, (await bob.GetAsync($"/api/accounts/{accountId}/friends")).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.DeleteAsync($"/api/accounts/{accountId}")).Status);

        // 硬指定別人的工作區：當作找不到
        var (status, body) = await bob.InWorkspace(aliceWs).GetAsync("/api/accounts");
        Assert.Equal(HttpStatusCode.NotFound, status);
        Assert.Equal("WORKSPACE_NOT_FOUND", body.GetProperty("error").GetProperty("code").GetString());
    }

    [Fact]
    public async Task 邀請員工_用邀請連結註冊_加入店家並依角色限制操作()
    {
        var owner = await _anon.SignUpAsync(Api.NewEmail("owner"));
        var account = await owner.AddAccountAsync();
        var accountId = account.GetProperty("id").GetString();

        var staffEmail = Api.NewEmail("staff");
        var invitation = await owner.OkAsync(owner.PostAsync("/api/workspace/invitations", new { email = staffEmail.ToUpperInvariant(), role = "Member" }));
        Assert.Equal(staffEmail, invitation.GetProperty("email").GetString());   // Email 一律存小寫

        // 邀請信裡的連結：不用登入就看得到是哪家店邀請
        var link = app.LatestLink(staffEmail, "invite/");
        var token = link[(link.LastIndexOf('/') + 1)..];
        var preview = await _anon.OkAsync(_anon.GetAsync($"/api/invitations/{token}"));
        Assert.Equal("pending", preview.GetProperty("status").GetString());
        Assert.False(preview.GetProperty("hasAccount").GetBoolean());

        // 用邀請碼註冊：直接加入，不另外開工作區，Email 算驗證過
        var staff = await _anon.SignUpAsync(staffEmail, invitationToken: token);
        var me = await staff.OkAsync(staff.GetAsync("/api/auth/me"));
        Assert.True(me.GetProperty("emailConfirmed").GetBoolean());
        var ws = Assert.Single(me.GetProperty("workspaces").EnumerateArray());
        Assert.Equal("Member", ws.GetProperty("role").GetString());

        // 成員：看得到帳號、用得了日常功能；不能綁定、解除綁定、邀請、看操作紀錄
        Assert.Single((await staff.OkAsync(staff.GetAsync("/api/accounts"))).EnumerateArray());
        Assert.Equal(HttpStatusCode.OK, (await staff.GetAsync($"/api/accounts/{accountId}/friends")).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.PostAsync("/api/accounts", new { channelId = "123", channelSecret = "s", channelAccessToken = "t" })).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.DeleteAsync($"/api/accounts/{accountId}")).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.PostAsync("/api/workspace/invitations", new { email = Api.NewEmail(), role = "Member" })).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.GetAsync("/api/workspace/audit-logs")).Status);

        // 邀請用過就不能再用
        Assert.Equal("accepted", (await _anon.OkAsync(_anon.GetAsync($"/api/invitations/{token}"))).GetProperty("status").GetString());
        var other = await _anon.SignUpAsync(Api.NewEmail("other"));
        Assert.Equal(HttpStatusCode.BadRequest, (await other.PostAsync($"/api/invitations/{token}/accept")).Status);

        // 升成管理員：可以邀請成員，但不能邀請管理員、不能移除擁有者
        var team = await owner.OkAsync(owner.GetAsync("/api/workspace/team"));
        var staffProfileId = team.GetProperty("members").EnumerateArray().Single(m => m.GetProperty("email").GetString() == staffEmail).GetProperty("userProfileId").GetString();
        var ownerProfileId = team.GetProperty("members").EnumerateArray().Single(m => m.GetProperty("role").GetString() == "Owner").GetProperty("userProfileId").GetString();
        await owner.OkAsync(owner.PutAsync($"/api/workspace/members/{staffProfileId}/role", new { role = "Admin" }));

        await staff.OkAsync(staff.PostAsync("/api/workspace/invitations", new { email = Api.NewEmail(), role = "Member" }));
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.PostAsync("/api/workspace/invitations", new { email = Api.NewEmail(), role = "Admin" })).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await staff.DeleteAsync($"/api/workspace/members/{ownerProfileId}")).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.PutAsync($"/api/workspace/members/{ownerProfileId}/role", new { role = "Member" })).Status);
        Assert.Equal(HttpStatusCode.OK, (await staff.GetAsync("/api/workspace/audit-logs")).Status);

        // 擁有者不能離開；移除員工後他就看不到了
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsync("/api/workspace/leave")).Status);
        await owner.OkAsync(owner.DeleteAsync($"/api/workspace/members/{staffProfileId}"));
        Assert.Equal(HttpStatusCode.NotFound, (await staff.GetAsync($"/api/accounts/{accountId}/friends")).Status);

        // 操作紀錄：誰做了什麼
        var logs = await owner.OkAsync(owner.GetAsync("/api/workspace/audit-logs"));
        var actions = logs.GetProperty("items").EnumerateArray().Select(l => l.GetProperty("action").GetString()).ToList();
        Assert.Contains("account.added", actions);
        Assert.Contains("member.invited", actions);
        Assert.Contains("member.joined", actions);
        Assert.Contains("member.role_changed", actions);
        Assert.Contains("member.removed", actions);
        Assert.All(logs.GetProperty("items").EnumerateArray(), l => Assert.False(string.IsNullOrEmpty(l.GetProperty("actionName").GetString())));
    }

    [Fact]
    public async Task 已經有帳號的人_登入後接受邀請_可以切換工作區()
    {
        var owner = await _anon.SignUpAsync(Api.NewEmail("owner"));
        await owner.AddAccountAsync(name: "老闆的店");
        var friendEmail = Api.NewEmail("friend");
        var friend = await _anon.SignUpAsync(friendEmail);

        await owner.OkAsync(owner.PostAsync("/api/workspace/invitations", new { email = friendEmail, role = "Member" }));
        var token = app.LatestLink(friendEmail, "invite/").Split('/').Last();
        Assert.True((await _anon.OkAsync(_anon.GetAsync($"/api/invitations/{token}"))).GetProperty("hasAccount").GetBoolean());

        // Email 不一樣的人不能接受
        var stranger = await _anon.SignUpAsync(Api.NewEmail("stranger"));
        var (status, body) = await stranger.PostAsync($"/api/invitations/{token}/accept");
        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Equal("INVITATION_EMAIL_MISMATCH", body.GetProperty("error").GetProperty("code").GetString());

        var joined = await friend.OkAsync(friend.PostAsync($"/api/invitations/{token}/accept"));
        var ownerWs = joined.GetProperty("workspaceId").GetGuid();

        var me = await friend.OkAsync(friend.GetAsync("/api/auth/me"));
        Assert.Equal(2, me.GetProperty("workspaces").GetArrayLength());
        // 沒指定：自己的工作區（最早加入）；指定老闆的工作區：看得到老闆的帳號
        Assert.Empty((await friend.OkAsync(friend.GetAsync("/api/accounts"))).EnumerateArray());
        var accounts = await friend.InWorkspace(ownerWs).OkAsync(friend.InWorkspace(ownerWs).GetAsync("/api/accounts"));
        Assert.Equal("老闆的店", Assert.Single(accounts.EnumerateArray()).GetProperty("channelName").GetString());

        // 自己離開
        await friend.InWorkspace(ownerWs).OkAsync(friend.InWorkspace(ownerWs).PostAsync("/api/workspace/leave"));
        Assert.Equal(HttpStatusCode.NotFound, (await friend.InWorkspace(ownerWs).GetAsync("/api/accounts")).Status);
    }

    [Fact]
    public async Task 取消邀請後_連結就不能用()
    {
        var owner = await _anon.SignUpAsync(Api.NewEmail("owner"));
        var email = Api.NewEmail("cancelled");
        var invitation = await owner.OkAsync(owner.PostAsync("/api/workspace/invitations", new { email, role = "Member" }));
        var token = app.LatestLink(email, "invite/").Split('/').Last();

        await owner.OkAsync(owner.DeleteAsync($"/api/workspace/invitations/{invitation.GetProperty("id").GetString()}"));
        Assert.Equal("revoked", (await _anon.OkAsync(_anon.GetAsync($"/api/invitations/{token}"))).GetProperty("status").GetString());

        var (status, body) = await _anon.PostAsync("/api/auth/register", new { email, password = "Passw0rd", displayName = "x", invitationToken = token });
        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Equal("INVITATION_REVOKED", body.GetProperty("error").GetProperty("code").GetString());
        // 註冊失敗整個不算：同一個 Email 之後還能正常註冊
        await _anon.SignUpAsync(email);
    }

    [Fact]
    public async Task 同一個LINE頻道_不能被兩個店家綁定()
    {
        var a = await _anon.SignUpAsync(Api.NewEmail("a"));
        var b = await _anon.SignUpAsync(Api.NewEmail("b"));
        var channelId = Random.Shared.NextInt64(3_000_000_000, 9_999_999_999).ToString();
        await a.AddAccountAsync(channelId);
        var (status, body) = await b.PostAsync("/api/accounts", new { channelId, channelSecret = "s", channelAccessToken = "t-" + Guid.NewGuid() });
        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Equal("ACCOUNT_DUPLICATED", body.GetProperty("error").GetProperty("code").GetString());
    }
}
