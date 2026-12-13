using LineConsole.Infrastructure.Data;
using LineConsole.Infrastructure.Identity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LineConsole.Tests.Saas;

/// <summary>
/// 正式環境可以用 Seed:AdminEmail／Seed:AdminPassword 建一個管理員帳號（見 docs/DEPLOY.md）。
/// 它要跟一般註冊的人一樣有個人資料和工作區，不然登入會失敗。
/// </summary>
public sealed class AdminSeedTests(AdminSeedTests.App app) : IClassFixture<AdminSeedTests.App>
{
    public const string AdminEmail = "Owner-Admin@Example.com";
    public const string AdminPassword = "Adm1nPassw0rd";

    public sealed class App : SaasTestApp
    {
        protected override void Configure(IWebHostBuilder builder) =>
            builder.UseSetting("LineConsole:Auth:RequireConfirmedEmail", "true")
                .UseSetting("Seed:AdminEmail", AdminEmail)
                .UseSetting("Seed:AdminPassword", AdminPassword);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task 設定的管理員可以登入_有自己的工作區_重開機不會重複建立()
    {
        var anon = new Api(app.CreateApiClient());
        var admin = await anon.LoginAsync("owner-admin@example.com", AdminPassword);

        var me = await admin.OkAsync(admin.GetAsync("/api/auth/me"));
        Assert.Equal("Admin", me.GetProperty("role").GetString());
        var workspace = Assert.Single(me.GetProperty("workspaces").EnumerateArray());
        Assert.Equal("Owner", workspace.GetProperty("role").GetString());

        // 每次啟動都會跑一次初始化：已經有的帳號、個人資料、工作區都不會重複建立
        using (var scope = app.Services.CreateScope())
            await IdentityInitializer.SeedRolesAndAdminAsync(scope.ServiceProvider, Ct);

        using var check = app.Services.CreateScope();
        var db = check.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var userId = me.GetProperty("userId").GetString();
        Assert.Equal(1, await db.Users.CountAsync(u => u.NormalizedEmail == "OWNER-ADMIN@EXAMPLE.COM", Ct));
        var profileIds = await db.UserProfiles.Where(p => p.IdentityUserId == userId).Select(p => p.Id).ToListAsync(Ct);
        var profileId = Assert.Single(profileIds);
        Assert.Equal(1, await db.WorkspaceMembers.CountAsync(m => m.UserProfileId == profileId, Ct));
    }
}
