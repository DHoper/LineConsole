using LineConsole.Domain.Entities;

namespace LineConsole.Application.LineOfficialAccounts.Interfaces;

/// <summary>
/// LINE 官方帳號的資料存取。Channel Secret、Access Token 在資料庫裡是加密的，進出這裡時自動加解密。
/// </summary>
public interface ILineOfficialAccountRepository
{
    /// <summary>
    /// 根據官方帳號 ID 取得 Channel Access Token。
    /// 不檢查權限，只給背景工作（排程、推播）用；使用者的請求請走 <see cref="IOfficialAccountAccess"/>。
    /// </summary>
    Task<string> GetAccessTokenAsync(Guid lineOfficialAccountId, CancellationToken ct = default);

    /// <summary>Channel Secret（驗證 Webhook 簽章用）；帳號不存在回傳 null。Webhook 沒有登入者，所以不檢查權限</summary>
    Task<string?> GetChannelSecretAsync(Guid lineOfficialAccountId, CancellationToken ct = default);

    /// <summary>
    /// 這個使用者在「官方帳號所屬的工作區」裡是什麼角色；帳號不存在、或他不是那個工作區的成員，回傳 null
    /// </summary>
    Task<AccountMembership?> FindMembershipAsync(Guid lineOfficialAccountId, string identityUserId, CancellationToken ct = default);

    Task<LineOfficialAccount?> FindAsync(Guid lineOfficialAccountId, CancellationToken ct = default);

    /// <summary>工作區的所有官方帳號（依建立時間）</summary>
    Task<List<LineOfficialAccount>> ListByWorkspaceAsync(Guid workspaceId, CancellationToken ct = default);

    Task<int> CountByWorkspaceAsync(Guid workspaceId, CancellationToken ct = default);

    /// <summary>這個 Channel 有沒有被任何工作區綁定過（一個頻道只能綁一次：LINE 一個頻道只有一個 Webhook 網址）</summary>
    Task<bool> ExistsChannelAsync(string channelId, CancellationToken ct = default);

    Task AddAsync(LineOfficialAccount account, CancellationToken ct = default);

    /// <summary>存帳號設定檢查的結果（方案、認證、店家確認事項）；basicId 為 null 就不改</summary>
    Task UpdateSetupAsync(Guid lineOfficialAccountId, LinePlan plan, bool? followersApiAvailable, bool lineAutoReplyOffConfirmed,
        DateTime? capabilitiesCheckedAt, string? basicId, CancellationToken ct = default);

    Task UpdateWebhookStatusAsync(Guid lineOfficialAccountId, WebhookSetupStatus status, string? message, DateTime checkedAt, CancellationToken ct = default);

    /// <summary>刪除官方帳號，連同它在本地的所有資料（圖文選單紀錄、排程、好友、Webhook 事件…）</summary>
    Task DeleteAsync(Guid lineOfficialAccountId, CancellationToken ct = default);
}

/// <summary>使用者對某個官方帳號的權限：帳號屬於哪個工作區、使用者在裡面的角色</summary>
public sealed record AccountMembership(Guid AccountId, Guid WorkspaceId, WorkspaceRole Role, Guid UserProfileId);
