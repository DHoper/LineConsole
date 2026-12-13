using LineConsole.Application.Common.Interfaces;
using LineConsole.Application.Common.Models;
using LineConsole.Application.Workspaces;
using LineConsole.Domain.Entities;
using LineConsole.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace LineConsole.Infrastructure.Workspaces;

/// <summary>
/// 解析這次請求的工作區：前端帶 X-Workspace-Id 就用那個（要是成員）；沒帶就用使用者最早加入的工作區。
/// 同一個請求只查一次資料庫。
/// </summary>
public sealed class CurrentWorkspace : ICurrentWorkspace
{
    public const string NotFoundCode = "WORKSPACE_NOT_FOUND";

    private readonly ApplicationDbContext _db;
    private readonly ICurrentUser _user;
    private WorkspaceContext? _cached;

    public CurrentWorkspace(ApplicationDbContext db, ICurrentUser user)
    {
        _db = db;
        _user = user;
    }

    public async Task<WorkspaceContext> GetAsync(CancellationToken ct = default)
    {
        if (_cached is not null) return _cached;

        var userId = _user.IdentityUserId ?? throw new AppException("UNAUTHENTICATED", "請先登入");
        var memberships = from m in _db.WorkspaceMembers.AsNoTracking()
                          join p in _db.UserProfiles on m.UserProfileId equals p.Id
                          where p.IdentityUserId == userId
                          select m;

        var requested = _user.RequestedWorkspaceId;
        var member = requested is { } id
            ? await memberships.FirstOrDefaultAsync(m => m.WorkspaceId == id, ct)
            : await memberships.OrderBy(m => m.CreatedAt).FirstOrDefaultAsync(ct);

        if (member is null)
            throw new NotFoundException(NotFoundCode, requested is null ? "你還沒有加入任何工作區" : "找不到這個工作區");

        return _cached = new WorkspaceContext(member.WorkspaceId, member.Role, member.UserProfileId);
    }

    public async Task<WorkspaceContext> RequireAsync(WorkspaceRole required, CancellationToken ct = default)
    {
        var ctx = await GetAsync(ct);
        if (!ctx.Role.AtLeast(required))
            throw new ForbiddenException($"這個操作需要「{required.DisplayName()}」以上的權限");
        return ctx;
    }
}
