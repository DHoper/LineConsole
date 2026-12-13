using LineConsole.Domain.Entities;
using LineConsole.Infrastructure.Data;
using LineConsole.Infrastructure.Data.EfEntities;
using LineConsole.Infrastructure.Workspaces;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LineConsole.Infrastructure.Identity;

/// <summary>
/// 初始化角色；有設定 Seed:AdminEmail、Seed:AdminPassword 時才建立管理員帳號（帳密不寫在程式裡）。
/// 管理員跟一般註冊的人一樣有個人資料和自己的工作區，才能登入後台。
/// </summary>
public static class IdentityInitializer
{
    public static async Task SeedRolesAndAdminAsync(IServiceProvider services, CancellationToken ct = default)
    {
        var roleManager = services.GetRequiredService<RoleManager<IdentityRole>>();
        var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();
        var configuration = services.GetRequiredService<IConfiguration>();

        foreach (var role in new[] { RoleNames.Admin, RoleNames.User })
        {
            if (!await roleManager.RoleExistsAsync(role))
                await roleManager.CreateAsync(new IdentityRole(role));
        }

        var adminEmail = configuration["Seed:AdminEmail"]?.Trim();
        var adminPassword = configuration["Seed:AdminPassword"];
        if (string.IsNullOrWhiteSpace(adminEmail) || string.IsNullOrWhiteSpace(adminPassword))
            return;

        adminEmail = WorkspaceService.NormalizeEmail(adminEmail);
        var adminUser = await userManager.FindByEmailAsync(adminEmail);
        if (adminUser is null)
        {
            adminUser = new ApplicationUser
            {
                UserName = adminEmail,
                Email = adminEmail,
                EmailConfirmed = true,
                AccountType = RoleNames.Admin
            };

            var result = await userManager.CreateAsync(adminUser, adminPassword);
            if (!result.Succeeded)
                throw new InvalidOperationException("建立管理員帳號失敗：" + string.Join(", ", result.Errors.Select(e => e.Description)));

            await userManager.AddToRoleAsync(adminUser, RoleNames.Admin);
        }

        await EnsureProfileAndWorkspaceAsync(services, adminUser, ct);
    }

    /// <summary>補上個人資料和工作區（已經有就不動），重複執行沒關係</summary>
    private static async Task EnsureProfileAndWorkspaceAsync(IServiceProvider services, ApplicationUser user, CancellationToken ct)
    {
        var db = services.GetRequiredService<ApplicationDbContext>();
        var profileId = await db.UserProfiles.Where(p => p.IdentityUserId == user.Id).Select(p => (Guid?)p.Id).FirstOrDefaultAsync(ct);
        if (profileId is null)
        {
            var profile = UserProfile.Create(user.Id, "管理員");
            db.UserProfiles.Add(new UserProfileEntity
            {
                Id = profile.Id,
                IdentityUserId = user.Id,
                DisplayName = profile.DisplayName,
                CreatedAt = profile.CreatedAt,
                UpdatedAt = profile.UpdatedAt
            });
            await db.SaveChangesAsync(ct);
            profileId = profile.Id;
        }

        if (!await db.WorkspaceMembers.AnyAsync(m => m.UserProfileId == profileId, ct))
            await services.GetRequiredService<IWorkspaceProvisioning>().CreateWorkspaceAsync(profileId.Value, "平台管理", ct);
    }
}
