namespace LineConsole.Application.Admin;

/// <summary>開店邀請。Status：pending 等對方註冊／accepted 已註冊／expired 過期／revoked 已取消</summary>
public record PlatformInvitationView(Guid Id, string Email, string? Note, string Status, DateTime CreatedAt, DateTime ExpiresAt, DateTime? AcceptedAt);

public record CreatePlatformInvitationInput(string Email, string? Note);

/// <summary>註冊頁用：這個開店邀請是寄給誰、還能不能用（不需要登入）</summary>
public record PlatformInvitationPreview(string Email, string Status);

/// <summary>店家列表的一列：只有數量，不含好友、訊息內容</summary>
public record AdminWorkspaceView(
    Guid Id,
    string Name,
    string? OwnerEmail,
    DateTime CreatedAt,
    int Members,
    int Accounts,
    int Friends,
    int BroadcastsThisMonth,
    int MessagesSentThisMonth,
    int AutoRepliesThisMonth,
    int AiRepliesThisMonth,
    DateTime? LastActivityAt,
    DateTime? DisabledAt,
    string? DisabledReason);

public record AdminUserView(string Id, string Email, string DisplayName, bool EmailConfirmed, bool IsPlatformAdmin, DateTime? CreatedAt, List<string> Workspaces);

/// <summary>管理後台首頁的總數</summary>
public record AdminOverview(int Workspaces, int ActiveWorkspaces, int Users, int Accounts, int Friends, int MessagesSentThisMonth, int AiRepliesThisMonth,
    int PendingInvitations, bool InviteOnly);

public record DisableWorkspaceInput(string? Reason);

/// <summary>平台管理（只有平台管理員能用）：開店邀請、店家列表、停用店家、使用者列表、用量</summary>
public interface IPlatformAdminService
{
    Task<AdminOverview> OverviewAsync(CancellationToken ct = default);
    Task<List<PlatformInvitationView>> ListInvitationsAsync(CancellationToken ct = default);
    Task<PlatformInvitationView> InviteAsync(CreatePlatformInvitationInput input, CancellationToken ct = default);
    Task RevokeInvitationAsync(Guid id, CancellationToken ct = default);
    Task<List<AdminWorkspaceView>> ListWorkspacesAsync(CancellationToken ct = default);
    Task DisableWorkspaceAsync(Guid id, DisableWorkspaceInput input, CancellationToken ct = default);
    Task EnableWorkspaceAsync(Guid id, CancellationToken ct = default);
    Task<List<AdminUserView>> ListUsersAsync(CancellationToken ct = default);
}
