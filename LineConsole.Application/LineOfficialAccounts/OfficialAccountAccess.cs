using LineConsole.Application.Common.Interfaces;
using LineConsole.Application.Common.Models;
using LineConsole.Application.LineOfficialAccounts.Interfaces;
using LineConsole.Domain.Entities;

namespace LineConsole.Application.LineOfficialAccounts;

/// <summary>
/// 確認目前登入者是官方帳號所屬工作區的成員，才交出 Access Token（防止帶別人的帳號 ID 越權操作）。
/// </summary>
public class OfficialAccountAccess : IOfficialAccountAccess
{
    public const string NotFoundCode = "ACCOUNT_NOT_FOUND";

    private readonly ICurrentUser _currentUser;
    private readonly ILineOfficialAccountRepository _accounts;

    public OfficialAccountAccess(ICurrentUser currentUser, ILineOfficialAccountRepository accounts)
    {
        _currentUser = currentUser;
        _accounts = accounts;
    }

    public async Task<string> GetAccessTokenAsync(Guid lineOfficialAccountId, CancellationToken ct = default)
    {
        await RequireAsync(lineOfficialAccountId, WorkspaceRole.Member, ct);
        return await _accounts.GetAccessTokenAsync(lineOfficialAccountId, ct);
    }

    public Task EnsureOwnerAsync(Guid lineOfficialAccountId, CancellationToken ct = default) =>
        RequireAsync(lineOfficialAccountId, WorkspaceRole.Member, ct);

    public async Task<AccountMembership> RequireAsync(Guid lineOfficialAccountId, WorkspaceRole required = WorkspaceRole.Member, CancellationToken ct = default)
    {
        var userId = _currentUser.IdentityUserId;
        var membership = string.IsNullOrEmpty(userId)
            ? null
            : await _accounts.FindMembershipAsync(lineOfficialAccountId, userId, ct);

        if (membership is null)
            throw new NotFoundException(NotFoundCode, "找不到這個 LINE 官方帳號");
        if (!membership.Role.AtLeast(required))
            throw new ForbiddenException($"這個操作需要「{required.DisplayName()}」以上的權限");

        return membership;
    }
}
