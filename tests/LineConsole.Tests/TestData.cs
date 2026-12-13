using LineConsole.Domain.Entities;
using LineConsole.Infrastructure.Data;
using LineConsole.Infrastructure.Data.EfEntities;
using LineConsole.Infrastructure.Data.EfEntities.Saas;

namespace LineConsole.Tests;

/// <summary>直接寫資料庫的測試資料（不經過 API 的單元測試用）</summary>
public static class TestData
{
    /// <summary>建一個使用者個人資料，回傳 profile ID</summary>
    public static Guid AddProfile(ApplicationDbContext db, string identityUserId, DateTime? now = null)
    {
        var t = now ?? DateTime.UtcNow;
        var id = Guid.NewGuid();
        db.UserProfiles.Add(new UserProfileEntity { Id = id, IdentityUserId = identityUserId, DisplayName = identityUserId, CreatedAt = t, UpdatedAt = t });
        return id;
    }

    /// <summary>建一個工作區，並把 <paramref name="ownerProfileId"/> 設成擁有者；回傳工作區 ID</summary>
    public static Guid AddWorkspace(ApplicationDbContext db, Guid ownerProfileId, string name = "測試店家", DateTime? now = null)
    {
        var t = now ?? DateTime.UtcNow;
        var ws = new WorkspaceEntity { Id = Guid.NewGuid(), Name = name, CreatedAt = t, UpdatedAt = t };
        db.Workspaces.Add(ws);
        AddMember(db, ws.Id, ownerProfileId, WorkspaceRole.Owner, t);
        return ws.Id;
    }

    public static void AddMember(ApplicationDbContext db, Guid workspaceId, Guid profileId, WorkspaceRole role, DateTime? now = null) =>
        db.WorkspaceMembers.Add(new WorkspaceMemberEntity
        {
            Id = Guid.NewGuid(), WorkspaceId = workspaceId, UserProfileId = profileId, Role = role, CreatedAt = now ?? DateTime.UtcNow
        });
}
