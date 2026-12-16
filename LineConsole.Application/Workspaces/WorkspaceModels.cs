using LineConsole.Domain.Entities;

namespace LineConsole.Application.Workspaces;

/// <summary>這次請求操作的工作區，以及目前使用者在裡面的角色</summary>
public sealed record WorkspaceContext(Guid WorkspaceId, WorkspaceRole Role, Guid UserProfileId);

public sealed record WorkspaceDetail(Guid Id, string Name, WorkspaceRole MyRole, DateTime CreatedAt, int MemberCount, int AccountCount);

public sealed record MemberView(Guid UserProfileId, string Email, string DisplayName, WorkspaceRole Role, DateTime JoinedAt, bool IsMe);

/// <summary>Link、EmailSent 只有剛建立時有（見 PlatformInvitationView）</summary>
public sealed record InvitationView(Guid Id, string Email, WorkspaceRole Role, DateTime CreatedAt, DateTime ExpiresAt, string? InvitedBy,
    string? Link = null, bool? EmailSent = null);

/// <summary>邀請連結打開時看到的資訊（不用登入）</summary>
public sealed record InvitationPreview(string WorkspaceName, string Email, WorkspaceRole Role, string Status, bool HasAccount);

public sealed record TeamView(List<MemberView> Members, List<InvitationView> Invitations);

public sealed class RenameWorkspaceInput
{
    public string Name { get; set; } = string.Empty;
}

public sealed class InviteMemberInput
{
    public string Email { get; set; } = string.Empty;
    public WorkspaceRole Role { get; set; } = WorkspaceRole.Member;
}

public sealed class ChangeRoleInput
{
    public WorkspaceRole Role { get; set; }
}
