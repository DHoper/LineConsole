using System;

namespace LineConsole.Domain.Entities;

/// <summary>
/// LINE 官方帳號實體，綁定後台使用者與其 LINE channel 資訊
/// </summary>
public class LineOfficialAccount
{
    /// <summary>官方帳號主鍵 ID</summary>
    public Guid Id { get; init; }

    /// <summary>所屬工作區（店家）：權限、方案都看工作區</summary>
    public Guid WorkspaceId { get; init; }

    /// <summary>綁定這個帳號的人（使用者個人資料 ID）</summary>
    public Guid UserProfileId { get; init; }

    /// <summary>所綁定的後台使用者</summary>
    public virtual UserProfile UserProfile { get; set; } = default!;

    /// <summary>LINE Channel ID（即原 LineUserId，系統中唯一）</summary>
    public string ChannelId { get; set; } = string.Empty;

    /// <summary>LINE Channel 名稱（顯示用）</summary>
    public string ChannelName { get; set; } = string.Empty;

    /// <summary>LINE Channel Access Token（建議加密儲存）</summary>
    public string ChannelAccessToken { get; set; } = string.Empty;

    /// <summary>LINE Channel Secret，用於驗證 webhook</summary>
    public string ChannelSecret { get; set; } = string.Empty;

    /// <summary>LINE 的 @ID（例如 @123abcde），新增時向 LINE 查到的；查不到是 null</summary>
    public string? BasicId { get; set; }

    /// <summary>Webhook 設定狀態（新增時自動向 LINE 設定 Webhook 網址的結果）</summary>
    public WebhookSetupStatus WebhookStatus { get; set; } = WebhookSetupStatus.NotConfigured;

    /// <summary>Webhook 設定結果的說明（失敗原因、要使用者去做的事）</summary>
    public string? WebhookMessage { get; set; }

    /// <summary>最後一次檢查／設定 Webhook 的時間（UTC）</summary>
    public DateTime? WebhookCheckedAt { get; set; }

    /// <summary>店家在 LINE 用的訊息方案（店家自己選；不確定就是 Unknown）。只用來顯示提醒，不影響功能</summary>
    public LinePlan Plan { get; set; } = LinePlan.Unknown;

    /// <summary>
    /// LINE 有沒有開放「好友名單」給這個帳號（認證帳號、進階帳號才有）。null＝還沒檢查。
    /// 沒有的話不能一次匯入舊好友，舊好友要互動之後才會出現。
    /// </summary>
    public bool? FollowersApiAvailable { get; set; }

    /// <summary>店家確認過已經關掉 LINE 官方帳號後台自己的自動回應、歡迎訊息（不然客人會收到兩份）。LINE 沒有提供查詢方式，只能請店家確認</summary>
    public bool LineAutoReplyOffConfirmed { get; set; }

    /// <summary>最後一次向 LINE 檢查帳號狀態（認證、名稱）的時間（UTC）</summary>
    public DateTime? CapabilitiesCheckedAt { get; set; }

    /// <summary>建立時間（UTC）</summary>
    public DateTime CreatedAt { get; init; }

    /// <summary>最後更新時間（UTC）</summary>
    public DateTime UpdatedAt { get; set; }

    /// <summary>建立一個新的官方帳號實體</summary>
    public static LineOfficialAccount Create(
        Guid workspaceId,
        Guid userProfileId,
        string channelId,
        string channelSecret,
        string channelAccessToken,
        string channelName)
    {
        var now = DateTime.UtcNow;
        return new LineOfficialAccount
        {
            Id = Guid.NewGuid(),
            WorkspaceId = workspaceId,
            UserProfileId = userProfileId,
            ChannelId = channelId,
            ChannelSecret = channelSecret,
            ChannelAccessToken = channelAccessToken,
            ChannelName = channelName,
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    public static LineOfficialAccount Load(
     Guid id,
     Guid workspaceId,
     Guid userProfileId,
     string channelId,
     string channelSecret,
     string channelAccessToken,
     string channelName,
     DateTime createdAt,
     DateTime updatedAt)
    {
        return new LineOfficialAccount
        {
            Id = id,
            WorkspaceId = workspaceId,
            UserProfileId = userProfileId,
            ChannelId = channelId,
            ChannelSecret = channelSecret,
            ChannelAccessToken = channelAccessToken,
            ChannelName = channelName,
            CreatedAt = createdAt,
            UpdatedAt = updatedAt
        };
    }
}

/// <summary>LINE 官方帳號的訊息方案（台灣）</summary>
public enum LinePlan
{
    /// <summary>店家還沒選／不確定</summary>
    Unknown = 0,
    /// <summary>輕用量：免費，每月 200 則，用完不能加購</summary>
    Light = 1,
    /// <summary>中用量：每月 3,000 則，可以加購</summary>
    Standard = 2,
    /// <summary>高用量：每月 6,000 則，可以加購</summary>
    Pro = 3
}

/// <summary>Webhook 設定狀態</summary>
public enum WebhookSetupStatus
{
    /// <summary>還沒設定</summary>
    NotConfigured = 0,
    /// <summary>已經向 LINE 設定好網址，而且 LINE 測試連線成功</summary>
    Configured = 1,
    /// <summary>設定或測試失敗（原因在 WebhookMessage）</summary>
    Failed = 2,
    /// <summary>沒有自動設定（例如本機開發，網址 LINE 連不到）</summary>
    Skipped = 3
}
