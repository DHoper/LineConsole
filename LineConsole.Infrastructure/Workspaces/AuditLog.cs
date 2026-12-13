using LineConsole.Application.Audit;
using LineConsole.Application.Common.Interfaces;
using LineConsole.Application.Friends;
using LineConsole.Application.Workspaces;
using LineConsole.Domain.Entities;
using LineConsole.Infrastructure.Data;
using LineConsole.Infrastructure.Data.EfEntities.Saas;
using Microsoft.EntityFrameworkCore;

namespace LineConsole.Infrastructure.Workspaces;

public sealed class AuditLog : IAuditLog
{
    private readonly ApplicationDbContext _db;
    private readonly ICurrentUser _user;
    private readonly ICurrentWorkspace _workspace;
    private readonly TimeProvider _time;

    public AuditLog(ApplicationDbContext db, ICurrentUser user, ICurrentWorkspace workspace, TimeProvider time)
    {
        _db = db;
        _user = user;
        _workspace = workspace;
        _time = time;
    }

    public async Task WriteAsync(Guid workspaceId, string action, string? target = null, string? detail = null, CancellationToken ct = default)
    {
        Guid? profileId = null;
        string? email = null;
        if (_user.IdentityUserId is { } uid)
        {
            var actor = await (from p in _db.UserProfiles
                               join u in _db.Users on p.IdentityUserId equals u.Id
                               where p.IdentityUserId == uid
                               select new { p.Id, u.Email }).AsNoTracking().FirstOrDefaultAsync(ct);
            profileId = actor?.Id;
            email = actor?.Email;
        }

        _db.AuditLogs.Add(new AuditLogEntity
        {
            Id = Guid.NewGuid(),
            WorkspaceId = workspaceId,
            ActorProfileId = profileId,
            ActorEmail = email,
            Action = action,
            Target = Truncate(target, 200),
            Detail = Truncate(detail, 2000),
            IpAddress = Truncate(_user.IpAddress, 64),
            CreatedAt = _time.GetUtcNow().UtcDateTime
        });
        await _db.SaveChangesAsync(ct);
    }

    public async Task<PagedResult<AuditLogView>> ListAsync(int page, int pageSize, CancellationToken ct = default)
    {
        var ctx = await _workspace.RequireAsync(WorkspaceRole.Admin, ct);
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = _db.AuditLogs.AsNoTracking().Where(x => x.WorkspaceId == ctx.WorkspaceId);
        var total = await query.CountAsync(ct);
        var rows = await query.OrderByDescending(x => x.CreatedAt)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);

        return new PagedResult<AuditLogView>(
            rows.Select(r => new AuditLogView(r.Id, r.Action, AuditActions.NameOf(r.Action), r.Target, r.Detail, r.ActorEmail, r.IpAddress, r.CreatedAt)).ToList(),
            total, page, pageSize);
    }

    private static string? Truncate(string? s, int max) => s is { Length: > 0 } && s.Length > max ? s[..max] : s;
}
