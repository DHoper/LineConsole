using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using LineConsole.Application.Audit;
using LineConsole.Application.Common.Interfaces;
using LineConsole.Application.Common.Models;
using LineConsole.Application.Workspaces;
using LineConsole.Domain.Entities;
using LineConsole.Infrastructure.Data.EfEntities.Saas;
using LineConsole.Infrastructure.Data;
using LineConsole.Infrastructure.Email;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace LineConsole.Infrastructure.Workspaces;

/// <summary>建立工作區、用邀請碼加入：註冊流程和接受邀請共用</summary>
public interface IWorkspaceProvisioning
{
    Task<Guid> CreateWorkspaceAsync(Guid ownerProfileId, string name, CancellationToken ct = default);

    /// <summary>用邀請碼加入工作區。邀請碼無效、過期、Email 不符都丟 AppException</summary>
    Task<WorkspaceMembershipResult> JoinByInvitationAsync(Guid profileId, string email, string token, CancellationToken ct = default);
}

public sealed class WorkspaceService : IWorkspaceService, IWorkspaceProvisioning
{
    public static readonly TimeSpan InvitationLifetime = TimeSpan.FromDays(7);

    private readonly ApplicationDbContext _db;
    private readonly ICurrentWorkspace _current;
    private readonly ICurrentUser _user;
    private readonly IAuditLog _audit;
    private readonly IEmailSender _email;
    private readonly IPublicUrl _url;
    private readonly TimeProvider _time;
    private readonly ILogger<WorkspaceService> _logger;

    public WorkspaceService(ApplicationDbContext db, ICurrentWorkspace current, ICurrentUser user, IAuditLog audit,
        IEmailSender email, IPublicUrl url, TimeProvider time, ILogger<WorkspaceService> logger)
    {
        _logger = logger;
        _db = db;
        _current = current;
        _user = user;
        _audit = audit;
        _email = email;
        _url = url;
        _time = time;
    }

    private DateTime Now => _time.GetUtcNow().UtcDateTime;

    // ---------- 工作區 ----------

    public async Task<WorkspaceDetail> GetCurrentAsync(CancellationToken ct = default)
    {
        var ctx = await _current.GetAsync(ct);
        return await DetailAsync(ctx, ct);
    }

    public async Task<WorkspaceDetail> RenameAsync(RenameWorkspaceInput input, CancellationToken ct = default)
    {
        var ctx = await _current.RequireAsync(WorkspaceRole.Admin, ct);
        var name = (input.Name ?? "").Trim();
        if (name.Length is 0 or > 100)
            throw new AppException("WORKSPACE_NAME_INVALID", "店家名稱要 1 到 100 個字");

        var ws = await _db.Workspaces.FirstAsync(w => w.Id == ctx.WorkspaceId, ct);
        var old = ws.Name;
        ws.Name = name;
        ws.UpdatedAt = Now;
        await _db.SaveChangesAsync(ct);
        await _audit.WriteAsync(ctx.WorkspaceId, AuditActions.WorkspaceRenamed, name, $"原本：{old}", ct);
        return await DetailAsync(ctx, ct);
    }

    private async Task<WorkspaceDetail> DetailAsync(WorkspaceContext ctx, CancellationToken ct)
    {
        var ws = await _db.Workspaces.AsNoTracking().FirstAsync(w => w.Id == ctx.WorkspaceId, ct);
        var members = await _db.WorkspaceMembers.CountAsync(m => m.WorkspaceId == ws.Id, ct);
        var accounts = await _db.LineOfficialAccounts.CountAsync(a => a.WorkspaceId == ws.Id, ct);
        return new WorkspaceDetail(ws.Id, ws.Name, ctx.Role, ws.CreatedAt, members, accounts);
    }

    public async Task<Guid> CreateWorkspaceAsync(Guid ownerProfileId, string name, CancellationToken ct = default)
    {
        var now = Now;
        var ws = new WorkspaceEntity { Id = Guid.NewGuid(), Name = name.Trim() is { Length: > 0 } n ? n[..Math.Min(n.Length, 100)] : "我的店家", CreatedAt = now, UpdatedAt = now };
        _db.Workspaces.Add(ws);
        _db.WorkspaceMembers.Add(new WorkspaceMemberEntity
        {
            Id = Guid.NewGuid(), WorkspaceId = ws.Id, UserProfileId = ownerProfileId, Role = WorkspaceRole.Owner, CreatedAt = now
        });
        await _db.SaveChangesAsync(ct);
        return ws.Id;
    }

    // ---------- 團隊 ----------

    public async Task<TeamView> GetTeamAsync(CancellationToken ct = default)
    {
        var ctx = await _current.GetAsync(ct);
        var members = await (from m in _db.WorkspaceMembers.AsNoTracking()
                             join p in _db.UserProfiles on m.UserProfileId equals p.Id
                             join u in _db.Users on p.IdentityUserId equals u.Id
                             where m.WorkspaceId == ctx.WorkspaceId
                             orderby m.Role descending, m.CreatedAt
                             select new MemberView(p.Id, u.Email ?? "", p.DisplayName, m.Role, m.CreatedAt, p.Id == ctx.UserProfileId))
            .ToListAsync(ct);

        // 待接受的邀請只給管理員以上看（成員看不到別人的 Email 邀請）
        var invitations = new List<InvitationView>();
        if (ctx.Role.AtLeast(WorkspaceRole.Admin))
        {
            var now = Now;
            invitations = await (from i in _db.WorkspaceInvitations.AsNoTracking()
                                 join p in _db.UserProfiles on i.InvitedByProfileId equals p.Id into inviter
                                 from p in inviter.DefaultIfEmpty()
                                 where i.WorkspaceId == ctx.WorkspaceId && i.AcceptedAt == null && i.RevokedAt == null && i.ExpiresAt > now
                                 orderby i.CreatedAt descending
                                 select new InvitationView(i.Id, i.Email, i.Role, i.CreatedAt, i.ExpiresAt, p == null ? null : p.DisplayName))
                .ToListAsync(ct);
        }

        return new TeamView(members, invitations);
    }

    public async Task<InvitationView> InviteAsync(InviteMemberInput input, CancellationToken ct = default)
    {
        var ctx = await _current.RequireAsync(WorkspaceRole.Admin, ct);
        var email = NormalizeEmail(input.Email);

        if (input.Role == WorkspaceRole.Owner)
            throw new AppException("ROLE_INVALID", "擁有者只有一位，不能用邀請的方式指定");
        if (input.Role == WorkspaceRole.Admin && ctx.Role != WorkspaceRole.Owner)
            throw new ForbiddenException("只有擁有者可以邀請管理員");

        var alreadyMember = await (from m in _db.WorkspaceMembers
                                   join p in _db.UserProfiles on m.UserProfileId equals p.Id
                                   join u in _db.Users on p.IdentityUserId equals u.Id
                                   where m.WorkspaceId == ctx.WorkspaceId && u.NormalizedEmail == email.ToUpperInvariant()
                                   select m.Id).AnyAsync(ct);
        if (alreadyMember)
            throw new AppException("MEMBER_EXISTS", "這個人已經是成員了");

        await EnsureSeatAvailableAsync(ctx.WorkspaceId, ct);

        // 同一個 Email 還有沒用掉的邀請：作廢舊的，重新寄一封
        var now = Now;
        var pending = await _db.WorkspaceInvitations
            .Where(i => i.WorkspaceId == ctx.WorkspaceId && i.Email == email && i.AcceptedAt == null && i.RevokedAt == null)
            .ToListAsync(ct);
        foreach (var p in pending) p.RevokedAt = now;

        var token = NewToken();
        var invitation = new WorkspaceInvitationEntity
        {
            Id = Guid.NewGuid(),
            WorkspaceId = ctx.WorkspaceId,
            Email = email,
            Role = input.Role,
            TokenHash = HashToken(token),
            InvitedByProfileId = ctx.UserProfileId,
            CreatedAt = now,
            ExpiresAt = now.Add(InvitationLifetime)
        };
        _db.WorkspaceInvitations.Add(invitation);
        await _db.SaveChangesAsync(ct);

        var ws = await _db.Workspaces.AsNoTracking().FirstAsync(w => w.Id == ctx.WorkspaceId, ct);
        var inviter = await _db.UserProfiles.AsNoTracking().Where(p => p.Id == ctx.UserProfileId).Select(p => p.DisplayName).FirstAsync(ct);
        var link = _url.Combine($"invite/{token}");
        var sent = await _email.TrySendAsync(EmailTemplates.Invitation(email, ws.Name, string.IsNullOrWhiteSpace(inviter) ? "你的同事" : inviter,
            input.Role.DisplayName(), link), _logger, ct);

        await _audit.WriteAsync(ctx.WorkspaceId, AuditActions.MemberInvited, email, input.Role.DisplayName(), ct);
        return new InvitationView(invitation.Id, email, invitation.Role, invitation.CreatedAt, invitation.ExpiresAt, inviter, link, sent);
    }

    public async Task RevokeInvitationAsync(Guid invitationId, CancellationToken ct = default)
    {
        var ctx = await _current.RequireAsync(WorkspaceRole.Admin, ct);
        var invitation = await _db.WorkspaceInvitations.FirstOrDefaultAsync(i => i.Id == invitationId && i.WorkspaceId == ctx.WorkspaceId, ct)
                         ?? throw new NotFoundException("INVITATION_NOT_FOUND", "找不到這個邀請");
        if (invitation.AcceptedAt is not null)
            throw new AppException("INVITATION_ACCEPTED", "這個邀請已經被接受了");
        invitation.RevokedAt ??= Now;
        await _db.SaveChangesAsync(ct);
        await _audit.WriteAsync(ctx.WorkspaceId, AuditActions.InvitationRevoked, invitation.Email, null, ct);
    }

    public async Task ChangeRoleAsync(Guid userProfileId, ChangeRoleInput input, CancellationToken ct = default)
    {
        var ctx = await _current.RequireAsync(WorkspaceRole.Owner, ct);
        if (input.Role is not (WorkspaceRole.Admin or WorkspaceRole.Member))
            throw new AppException("ROLE_INVALID", "只能設成管理員或成員");

        var member = await FindMemberAsync(ctx.WorkspaceId, userProfileId, ct);
        if (member.Role == WorkspaceRole.Owner)
            throw new AppException("OWNER_ROLE_FIXED", "擁有者的角色不能改");

        var old = member.Role;
        member.Role = input.Role;
        await _db.SaveChangesAsync(ct);
        await _audit.WriteAsync(ctx.WorkspaceId, AuditActions.MemberRoleChanged, await EmailOfAsync(userProfileId, ct),
            $"{old.DisplayName()} → {input.Role.DisplayName()}", ct);
    }

    public async Task RemoveMemberAsync(Guid userProfileId, CancellationToken ct = default)
    {
        var ctx = await _current.RequireAsync(WorkspaceRole.Admin, ct);
        if (userProfileId == ctx.UserProfileId)
            throw new AppException("CANNOT_REMOVE_SELF", "要離開工作區請用「離開」");

        var member = await FindMemberAsync(ctx.WorkspaceId, userProfileId, ct);
        if (member.Role == WorkspaceRole.Owner)
            throw new AppException("CANNOT_REMOVE_OWNER", "擁有者不能被移除");
        if (member.Role == WorkspaceRole.Admin && ctx.Role != WorkspaceRole.Owner)
            throw new ForbiddenException("只有擁有者可以移除管理員");

        var email = await EmailOfAsync(userProfileId, ct);
        _db.WorkspaceMembers.Remove(member);
        await _db.SaveChangesAsync(ct);
        await _audit.WriteAsync(ctx.WorkspaceId, AuditActions.MemberRemoved, email, member.Role.DisplayName(), ct);
    }

    public async Task LeaveAsync(CancellationToken ct = default)
    {
        var ctx = await _current.GetAsync(ct);
        if (ctx.Role == WorkspaceRole.Owner)
            throw new AppException("OWNER_CANNOT_LEAVE", "擁有者不能離開自己的工作區");

        var member = await FindMemberAsync(ctx.WorkspaceId, ctx.UserProfileId, ct);
        var email = await EmailOfAsync(ctx.UserProfileId, ct);
        _db.WorkspaceMembers.Remove(member);
        await _db.SaveChangesAsync(ct);
        await _audit.WriteAsync(ctx.WorkspaceId, AuditActions.MemberLeft, email, null, ct);
    }

    // ---------- 邀請連結 ----------

    public async Task<InvitationPreview> PreviewInvitationAsync(string token, CancellationToken ct = default)
    {
        var invitation = await FindInvitationAsync(token, ct);
        var ws = await _db.Workspaces.AsNoTracking().FirstAsync(w => w.Id == invitation.WorkspaceId, ct);
        var hasAccount = await _db.Users.AnyAsync(u => u.NormalizedEmail == invitation.Email.ToUpperInvariant(), ct);
        return new InvitationPreview(ws.Name, invitation.Email, invitation.Role, StatusOf(invitation), hasAccount);
    }

    public async Task<WorkspaceMembershipResult> AcceptInvitationAsync(string token, CancellationToken ct = default)
    {
        var userId = _user.IdentityUserId ?? throw new AppException("UNAUTHENTICATED", "請先登入");
        var me = await (from p in _db.UserProfiles
                        join u in _db.Users on p.IdentityUserId equals u.Id
                        where u.Id == userId
                        select new { ProfileId = p.Id, u.Email }).FirstAsync(ct);
        return await JoinByInvitationAsync(me.ProfileId, me.Email ?? "", token, ct);
    }

    public async Task<WorkspaceMembershipResult> JoinByInvitationAsync(Guid profileId, string email, string token, CancellationToken ct = default)
    {
        var invitation = await FindInvitationAsync(token, ct);
        var status = StatusOf(invitation);
        if (status == "expired") throw new AppException("INVITATION_EXPIRED", "邀請已經過期，請對方重新邀請");
        if (status == "revoked") throw new AppException("INVITATION_REVOKED", "邀請已經被取消");
        if (!string.Equals(invitation.Email, NormalizeEmail(email), StringComparison.Ordinal))
            throw new AppException("INVITATION_EMAIL_MISMATCH", $"這個邀請是寄給 {invitation.Email} 的，請用那個 Email 登入");

        var ws = await _db.Workspaces.AsNoTracking().FirstAsync(w => w.Id == invitation.WorkspaceId, ct);
        var existing = await _db.WorkspaceMembers.FirstOrDefaultAsync(m => m.WorkspaceId == ws.Id && m.UserProfileId == profileId, ct);
        if (existing is not null)
        {
            invitation.AcceptedAt ??= Now;
            await _db.SaveChangesAsync(ct);
            return new WorkspaceMembershipResult(ws.Id, ws.Name, existing.Role);
        }
        if (status == "accepted")
            throw new AppException("INVITATION_ACCEPTED", "這個邀請已經用過了");

        await EnsureSeatAvailableAsync(ws.Id, ct);

        _db.WorkspaceMembers.Add(new WorkspaceMemberEntity
        {
            Id = Guid.NewGuid(), WorkspaceId = ws.Id, UserProfileId = profileId, Role = invitation.Role, CreatedAt = Now
        });
        invitation.AcceptedAt = Now;
        await _db.SaveChangesAsync(ct);
        await _audit.WriteAsync(ws.Id, AuditActions.MemberJoined, invitation.Email, invitation.Role.DisplayName(), ct);
        return new WorkspaceMembershipResult(ws.Id, ws.Name, invitation.Role);
    }

    // ---------- 工具 ----------

    /// <summary>方案的成員人數上限（M10 接上方案；目前不限制）</summary>
    private Task EnsureSeatAvailableAsync(Guid workspaceId, CancellationToken ct) => Task.CompletedTask;

    private async Task<WorkspaceMemberEntity> FindMemberAsync(Guid workspaceId, Guid profileId, CancellationToken ct) =>
        await _db.WorkspaceMembers.FirstOrDefaultAsync(m => m.WorkspaceId == workspaceId && m.UserProfileId == profileId, ct)
        ?? throw new NotFoundException("MEMBER_NOT_FOUND", "找不到這個成員");

    private Task<string?> EmailOfAsync(Guid profileId, CancellationToken ct) =>
        (from p in _db.UserProfiles join u in _db.Users on p.IdentityUserId equals u.Id where p.Id == profileId select u.Email).FirstOrDefaultAsync(ct);

    private async Task<WorkspaceInvitationEntity> FindInvitationAsync(string token, CancellationToken ct)
    {
        var hash = HashToken(token ?? "");
        return await _db.WorkspaceInvitations.FirstOrDefaultAsync(i => i.TokenHash == hash, ct)
               ?? throw new NotFoundException("INVITATION_NOT_FOUND", "邀請連結無效");
    }

    private string StatusOf(WorkspaceInvitationEntity i) =>
        i.AcceptedAt is not null ? "accepted"
        : i.RevokedAt is not null ? "revoked"
        : i.ExpiresAt <= Now ? "expired"
        : "pending";

    internal static string NormalizeEmail(string? email)
    {
        var e = (email ?? "").Trim().ToLowerInvariant();
        if (e.Length is 0 or > 256 || !MailAddress.TryCreate(e, out var parsed) || parsed.Address != e)
            throw new AppException("EMAIL_INVALID", "Email 格式不正確");
        return e;
    }

    internal static string NewToken() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
        .TrimEnd('=').Replace('+', '-').Replace('/', '_');

    internal static string HashToken(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
