using LineConsole.Application.Admin;
using LineConsole.Application.Audit;
using LineConsole.Application.AutoReplies;
using LineConsole.Application.Common.Models;
using LineConsole.Application.Common.Interfaces;
using LineConsole.Application.Friends;
using LineConsole.Domain.Entities;
using LineConsole.Infrastructure.Data;
using LineConsole.Infrastructure.Data.EfEntities.Saas;
using LineConsole.Infrastructure.Email;
using LineConsole.Infrastructure.Identity;
using LineConsole.Infrastructure.Workspaces;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace LineConsole.Infrastructure.Admin;

/// <summary>註冊方式：InviteOnly＝只有收到開店邀請的人能自己開店（被店家邀請當成員不受影響）</summary>
public sealed record RegistrationOptions(bool InviteOnly);

/// <summary>
/// 平台管理後台。每個方法都先確認是平台管理員（Identity 角色 Admin）。
/// 只看數量（好友數、發了幾則），不讀好友名單、訊息內容。
/// </summary>
public sealed class PlatformAdminService : IPlatformAdminService
{
    public static readonly TimeSpan InvitationLifetime = TimeSpan.FromDays(14);

    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _users;
    private readonly ICurrentUser _user;
    private readonly IEmailSender _email;
    private readonly IPublicUrl _url;
    private readonly IAuditLog _audit;
    private readonly RegistrationOptions _registration;
    private readonly TimeProvider _time;
    private readonly TimeZoneInfo _zone;
    private readonly ILogger<PlatformAdminService> _logger;

    public PlatformAdminService(ApplicationDbContext db, UserManager<ApplicationUser> users, ICurrentUser user, IEmailSender email, IPublicUrl url,
        IAuditLog audit, RegistrationOptions registration, TimeProvider time, ReportingTimeZone zone, ILogger<PlatformAdminService> logger)
    {
        _db = db;
        _users = users;
        _user = user;
        _email = email;
        _url = url;
        _audit = audit;
        _registration = registration;
        _time = time;
        _zone = zone.Zone;
        _logger = logger;
    }

    private DateTime Now => _time.GetUtcNow().UtcDateTime;

    /// <summary>台灣時間這個月 1 號 0 點（UTC）</summary>
    private DateTime MonthStart
    {
        get
        {
            var local = TimeZoneInfo.ConvertTimeFromUtc(Now, _zone);
            return TimeZoneInfo.ConvertTimeToUtc(new DateTime(local.Year, local.Month, 1), _zone);
        }
    }

    private async Task<ApplicationUser> RequireAdminAsync()
    {
        var id = _user.IdentityUserId ?? throw new AppException("UNAUTHENTICATED", "請先登入");
        var user = await _users.FindByIdAsync(id) ?? throw new AppException("UNAUTHENTICATED", "請先登入");
        if (!await _users.IsInRoleAsync(user, RoleNames.Admin))
            throw new ForbiddenException("只有平台管理員可以使用管理後台");
        return user;
    }

    public async Task<AdminOverview> OverviewAsync(CancellationToken ct = default)
    {
        await RequireAdminAsync();
        var monthStart = MonthStart;
        return new AdminOverview(
            await _db.Workspaces.CountAsync(ct),
            await _db.Workspaces.CountAsync(w => w.DisabledAt == null, ct),
            await _db.Users.CountAsync(ct),
            await _db.LineOfficialAccounts.CountAsync(ct),
            await _db.LineFriends.CountAsync(f => f.Status == LineFriendStatus.Following, ct),
            await _db.Broadcasts.Where(b => b.StartedAt >= monthStart).SumAsync(b => (int?)b.SentCount, ct) ?? 0,
            await AiQueryable(monthStart).CountAsync(ct),
            await _db.PlatformInvitations.CountAsync(i => i.AcceptedAt == null && i.RevokedAt == null && i.ExpiresAt > Now, ct),
            _registration.InviteOnly);
    }

    private IQueryable<Data.EfEntities.AutoReplies.AutoReplyLogEntity> AiQueryable(DateTime monthStart) =>
        _db.AutoReplyLogs.Where(l => l.CreatedAt >= monthStart && (l.Kind == AutoReplyKind.Ai || l.Kind == AutoReplyKind.AiTest)
                                     && (l.Status == AutoReplyStatus.Sent || l.InputTokens > 0));

    // ---------- 開店邀請 ----------

    public async Task<List<PlatformInvitationView>> ListInvitationsAsync(CancellationToken ct = default)
    {
        await RequireAdminAsync();
        var list = await _db.PlatformInvitations.AsNoTracking().OrderByDescending(i => i.CreatedAt).Take(500).ToListAsync(ct);
        return list.Select(ToView).ToList();
    }

    public async Task<PlatformInvitationView> InviteAsync(CreatePlatformInvitationInput input, CancellationToken ct = default)
    {
        var admin = await RequireAdminAsync();
        var email = WorkspaceService.NormalizeEmail(input.Email);
        var note = string.IsNullOrWhiteSpace(input.Note) ? null : input.Note.Trim();
        if (note is { Length: > 100 }) note = note[..100];

        if (await _db.Users.AnyAsync(u => u.NormalizedEmail == email.ToUpperInvariant(), ct))
            throw new AppException("USER_EXISTS", "這個 Email 已經註冊過了，不用再邀請");

        // 同一個 Email 還有沒用掉的邀請：作廢舊的，重新寄一封
        var now = Now;
        foreach (var old in await _db.PlatformInvitations.Where(i => i.Email == email && i.AcceptedAt == null && i.RevokedAt == null).ToListAsync(ct))
            old.RevokedAt = now;

        var token = WorkspaceService.NewToken();
        var invitation = new PlatformInvitationEntity
        {
            Id = Guid.NewGuid(),
            Email = email,
            Note = note,
            TokenHash = WorkspaceService.HashToken(token),
            InvitedByUserId = admin.Id,
            CreatedAt = now,
            ExpiresAt = now.Add(InvitationLifetime)
        };
        _db.PlatformInvitations.Add(invitation);
        await _db.SaveChangesAsync(ct);

        var link = _url.Combine($"auth/register?signup={Uri.EscapeDataString(token)}");
        var sent = await _email.TrySendAsync(EmailTemplates.PlatformInvitation(email, link), _logger, ct);
        _logger.LogInformation("平台管理員 {Admin} 建立開店邀請給 {Email}（信{Sent}）", admin.Email, email, sent ? "已寄出" : "沒寄出");
        return ToView(invitation) with { Link = link, EmailSent = sent };
    }

    public async Task RevokeInvitationAsync(Guid id, CancellationToken ct = default)
    {
        await RequireAdminAsync();
        var invitation = await _db.PlatformInvitations.FirstOrDefaultAsync(i => i.Id == id, ct)
                         ?? throw new NotFoundException("INVITATION_NOT_FOUND", "找不到這個邀請");
        if (invitation.AcceptedAt is not null)
            throw new AppException("INVITATION_ACCEPTED", "對方已經註冊了，不能取消；要停用請到「店家」停用他的店");
        invitation.RevokedAt ??= Now;
        await _db.SaveChangesAsync(ct);
    }

    private PlatformInvitationView ToView(PlatformInvitationEntity i) =>
        new(i.Id, i.Email, i.Note, StatusOf(i, Now), i.CreatedAt, i.ExpiresAt, i.AcceptedAt);

    internal static string StatusOf(PlatformInvitationEntity i, DateTime now) =>
        i.AcceptedAt is not null ? "accepted"
        : i.RevokedAt is not null ? "revoked"
        : i.ExpiresAt <= now ? "expired"
        : "pending";

    // ---------- 店家 ----------

    public async Task<List<AdminWorkspaceView>> ListWorkspacesAsync(CancellationToken ct = default)
    {
        await RequireAdminAsync();
        var monthStart = MonthStart;

        var workspaces = await _db.Workspaces.AsNoTracking().OrderByDescending(w => w.CreatedAt).ToListAsync(ct);
        var owners = await (from m in _db.WorkspaceMembers
                            join p in _db.UserProfiles on m.UserProfileId equals p.Id
                            join u in _db.Users on p.IdentityUserId equals u.Id
                            where m.Role == WorkspaceRole.Owner
                            select new { m.WorkspaceId, u.Email }).ToListAsync(ct);
        var members = await _db.WorkspaceMembers.GroupBy(m => m.WorkspaceId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        var accounts = await _db.LineOfficialAccounts.AsNoTracking().Select(a => new { a.Id, a.WorkspaceId }).ToListAsync(ct);
        var accountWorkspace = accounts.ToDictionary(a => a.Id, a => a.WorkspaceId);

        Dictionary<Guid, T> ByWorkspace<T>(IEnumerable<(Guid AccountId, T Value)> rows, Func<T, T, T> add) where T : struct
        {
            var result = new Dictionary<Guid, T>();
            foreach (var (accountId, value) in rows)
            {
                if (!accountWorkspace.TryGetValue(accountId, out var ws)) continue;
                result[ws] = result.TryGetValue(ws, out var v) ? add(v, value) : value;
            }
            return result;
        }

        var friends = ByWorkspace((await _db.LineFriends.Where(f => f.Status == LineFriendStatus.Following)
            .GroupBy(f => f.AccountId).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct)).Select(x => (x.Key, x.Count)), (a, b) => a + b);
        var broadcastRows = await _db.Broadcasts.Where(b => b.StartedAt >= monthStart)
            .GroupBy(b => b.AccountId).Select(g => new { g.Key, Count = g.Count(), Sent = g.Sum(b => b.SentCount) }).ToListAsync(ct);
        var broadcasts = ByWorkspace(broadcastRows.Select(x => (x.Key, x.Count)), (a, b) => a + b);
        var sent = ByWorkspace(broadcastRows.Select(x => (x.Key, x.Sent)), (a, b) => a + b);
        var replies = ByWorkspace((await _db.AutoReplyLogs.Where(l => l.CreatedAt >= monthStart && l.Status == AutoReplyStatus.Sent && l.Kind != AutoReplyKind.AiTest)
            .GroupBy(l => l.AccountId).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct)).Select(x => (x.Key, x.Count)), (a, b) => a + b);
        var ai = ByWorkspace((await AiQueryable(monthStart).GroupBy(l => l.AccountId).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct))
            .Select(x => (x.Key, x.Count)), (a, b) => a + b);
        var lastEvent = ByWorkspace((await _db.LineWebhookEvents.GroupBy(e => e.AccountId).Select(g => new { g.Key, Last = g.Max(e => e.ReceivedAt) }).ToListAsync(ct))
            .Select(x => (x.Key, x.Last)), (a, b) => a > b ? a : b);
        var lastAudit = await _db.AuditLogs.GroupBy(a => a.WorkspaceId).Select(g => new { g.Key, Last = g.Max(a => a.CreatedAt) })
            .ToDictionaryAsync(x => x.Key, x => x.Last, ct);

        int Get(Dictionary<Guid, int> d, Guid id) => d.TryGetValue(id, out var v) ? v : 0;
        return workspaces.Select(w =>
        {
            DateTime? last = null;
            if (lastEvent.TryGetValue(w.Id, out var e)) last = e;
            if (lastAudit.TryGetValue(w.Id, out var a) && (last is null || a > last)) last = a;
            return new AdminWorkspaceView(w.Id, w.Name, owners.FirstOrDefault(o => o.WorkspaceId == w.Id)?.Email, w.CreatedAt,
                Get(members, w.Id), accounts.Count(x => x.WorkspaceId == w.Id), Get(friends, w.Id), Get(broadcasts, w.Id), Get(sent, w.Id),
                Get(replies, w.Id), Get(ai, w.Id), last, w.DisabledAt, w.DisabledReason);
        }).ToList();
    }

    public async Task DisableWorkspaceAsync(Guid id, DisableWorkspaceInput input, CancellationToken ct = default)
    {
        var admin = await RequireAdminAsync();
        var ws = await _db.Workspaces.FirstOrDefaultAsync(w => w.Id == id, ct) ?? throw new NotFoundException("WORKSPACE_NOT_FOUND", "找不到這個店家");
        var reason = string.IsNullOrWhiteSpace(input.Reason) ? null : input.Reason.Trim();
        if (reason is { Length: > 200 }) reason = reason[..200];
        ws.DisabledAt ??= Now;
        ws.DisabledReason = reason;
        await _db.SaveChangesAsync(ct);
        await _audit.WriteAsync(ws.Id, AuditActions.WorkspaceDisabled, ws.Name, reason, ct);
        _logger.LogWarning("平台管理員 {Admin} 停用了店家 {Workspace}（{Id}）：{Reason}", admin.Email, ws.Name, ws.Id, reason);
    }

    public async Task EnableWorkspaceAsync(Guid id, CancellationToken ct = default)
    {
        var admin = await RequireAdminAsync();
        var ws = await _db.Workspaces.FirstOrDefaultAsync(w => w.Id == id, ct) ?? throw new NotFoundException("WORKSPACE_NOT_FOUND", "找不到這個店家");
        ws.DisabledAt = null;
        ws.DisabledReason = null;
        await _db.SaveChangesAsync(ct);
        await _audit.WriteAsync(ws.Id, AuditActions.WorkspaceEnabled, ws.Name, null, ct);
        _logger.LogInformation("平台管理員 {Admin} 恢復了店家 {Workspace}（{Id}）", admin.Email, ws.Name, ws.Id);
    }

    // ---------- 使用者 ----------

    public async Task<List<AdminUserView>> ListUsersAsync(CancellationToken ct = default)
    {
        await RequireAdminAsync();
        var admins = (await _users.GetUsersInRoleAsync(RoleNames.Admin)).Select(u => u.Id).ToHashSet();
        var rows = await (from u in _db.Users.AsNoTracking()
                          join p in _db.UserProfiles on u.Id equals p.IdentityUserId into ps
                          from p in ps.DefaultIfEmpty()
                          orderby u.Email
                          select new { u.Id, u.Email, u.EmailConfirmed, ProfileId = (Guid?)p.Id, DisplayName = p == null ? null : p.DisplayName, CreatedAt = p == null ? (DateTime?)null : p.CreatedAt })
            .ToListAsync(ct);
        var memberships = await (from m in _db.WorkspaceMembers
                                 join w in _db.Workspaces on m.WorkspaceId equals w.Id
                                 select new { m.UserProfileId, w.Name, m.Role }).ToListAsync(ct);
        return rows.Select(r => new AdminUserView(r.Id, r.Email ?? "", r.DisplayName ?? "", r.EmailConfirmed, admins.Contains(r.Id), r.CreatedAt,
                memberships.Where(m => m.UserProfileId == r.ProfileId).Select(m => $"{m.Name}（{m.Role.DisplayName()}）").ToList()))
            .ToList();
    }
}
