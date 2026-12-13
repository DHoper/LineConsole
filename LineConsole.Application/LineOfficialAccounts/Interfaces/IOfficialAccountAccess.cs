using LineConsole.Domain.Entities;

namespace LineConsole.Application.LineOfficialAccounts.Interfaces;

/// <summary>
/// 官方帳號的存取控制：使用者發出的請求，一律經過這裡。
/// 官方帳號屬於工作區；工作區的成員才能操作，部分操作（綁定、解除）要管理員以上。
/// 不是成員一律當作「找不到」，不透露帳號存在。
/// </summary>
public interface IOfficialAccountAccess
{
    /// <summary>取得 Channel Access Token（成員以上）。帳號不存在或沒有權限都丟 NotFoundException</summary>
    Task<string> GetAccessTokenAsync(Guid lineOfficialAccountId, CancellationToken ct = default);

    /// <summary>確認目前使用者可以操作這個帳號（成員以上）</summary>
    Task EnsureOwnerAsync(Guid lineOfficialAccountId, CancellationToken ct = default);

    /// <summary>確認角色至少是 <paramref name="required"/>：不是成員丟 NotFoundException，角色不夠丟 ForbiddenException</summary>
    Task<AccountMembership> RequireAsync(Guid lineOfficialAccountId, WorkspaceRole required = WorkspaceRole.Member, CancellationToken ct = default);
}
