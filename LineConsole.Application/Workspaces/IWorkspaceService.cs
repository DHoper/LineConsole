using LineConsole.Domain.Entities;

namespace LineConsole.Application.Workspaces;

/// <summary>
/// 這次請求是在哪個工作區操作。前端用 X-Workspace-Id 標頭指定；沒指定就用使用者的第一個工作區（通常是自己開的）。
/// 不是成員就當作找不到（不透露工作區存在）。
/// </summary>
public interface ICurrentWorkspace
{
    Task<WorkspaceContext> GetAsync(CancellationToken ct = default);

    /// <summary>取得目前工作區，而且角色至少要是 <paramref name="required"/>，不夠就丟 ForbiddenException</summary>
    Task<WorkspaceContext> RequireAsync(WorkspaceRole required, CancellationToken ct = default);
}

/// <summary>工作區與團隊管理</summary>
public interface IWorkspaceService
{
    Task<WorkspaceDetail> GetCurrentAsync(CancellationToken ct = default);
    Task<WorkspaceDetail> RenameAsync(RenameWorkspaceInput input, CancellationToken ct = default);

    Task<TeamView> GetTeamAsync(CancellationToken ct = default);

    /// <summary>邀請成員（管理員以上）。寄出邀請信，連結 7 天內有效</summary>
    Task<InvitationView> InviteAsync(InviteMemberInput input, CancellationToken ct = default);
    Task RevokeInvitationAsync(Guid invitationId, CancellationToken ct = default);

    /// <summary>改角色：只有擁有者能把人設成管理員或降回成員；擁有者本身不能被改</summary>
    Task ChangeRoleAsync(Guid userProfileId, ChangeRoleInput input, CancellationToken ct = default);

    /// <summary>移除成員（管理員以上；管理員不能移除其他管理員或擁有者）</summary>
    Task RemoveMemberAsync(Guid userProfileId, CancellationToken ct = default);

    /// <summary>自己離開工作區（擁有者不能離開）</summary>
    Task LeaveAsync(CancellationToken ct = default);

    /// <summary>邀請連結的資訊（不用登入）</summary>
    Task<InvitationPreview> PreviewInvitationAsync(string token, CancellationToken ct = default);

    /// <summary>已登入的人接受邀請：登入的 Email 要跟邀請的一樣</summary>
    Task<WorkspaceMembershipResult> AcceptInvitationAsync(string token, CancellationToken ct = default);
}

public sealed record WorkspaceMembershipResult(Guid WorkspaceId, string WorkspaceName, WorkspaceRole Role);
