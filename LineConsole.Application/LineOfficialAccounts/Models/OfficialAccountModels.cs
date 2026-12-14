using LineConsole.Application.Jobs;
using LineConsole.Domain.Entities;

namespace LineConsole.Application.LineOfficialAccounts.Models;


/// <summary>官方帳號清單的一筆。不含 Secret、Access Token：這兩個只進不出</summary>
public sealed record OfficialAccountSummary(Guid Id, string ChannelName, string ChannelId, string? BasicId, DateTime CreatedAt)
{
    /// <summary>Webhook 設定狀態</summary>
    public WebhookSetupStatus WebhookStatus { get; init; }

    /// <summary>Webhook 設定結果的說明（失敗原因、要店家去做的事）</summary>
    public string? WebhookMessage { get; init; }

    public DateTime? WebhookCheckedAt { get; init; }

    /// <summary>這個帳號的 Webhook 網址（自動設定失敗時，店家可以複製到 LINE Developers 手動貼上）</summary>
    public string WebhookUrl { get; init; } = string.Empty;

    /// <summary>店家選的 LINE 訊息方案</summary>
    public LinePlan Plan { get; init; }

    /// <summary>LINE 有沒有開放好友名單（認證帳號才有）；null＝還沒檢查</summary>
    public bool? FollowersApiAvailable { get; init; }

    /// <summary>店家確認已經關掉 LINE 後台自己的自動回應、歡迎訊息</summary>
    public bool LineAutoReplyOffConfirmed { get; init; }

    public DateTime? CapabilitiesCheckedAt { get; init; }
}

/// <summary>店家自己設定的帳號資訊（管理員以上）；沒給的欄位不改</summary>
public sealed record UpdateAccountSetupInput
{
    public LinePlan? Plan { get; init; }
    public bool? LineAutoReplyOffConfirmed { get; init; }
}

/// <summary>好友匯入的狀態（最近一次）</summary>
public sealed record FollowerImportStatus(JobView? Job, Friends.FollowerImportProgress? Progress);

/// <summary>新增官方帳號：在 LINE Developers 後台的 Messaging API 頁面可以找到這些值</summary>
public sealed record CreateOfficialAccountInput
{
    /// <summary>顯示名稱；不填就用 LINE 上的名稱</summary>
    public string? ChannelName { get; init; }
    public string ChannelId { get; init; } = string.Empty;
    public string ChannelSecret { get; init; } = string.Empty;
    public string ChannelAccessToken { get; init; } = string.Empty;
}

/// <summary>LINE 的 GET /v2/bot/info 回應（只取用得到的欄位）</summary>
public sealed record LineBotInfo
{
    public string UserId { get; init; } = string.Empty;
    public string BasicId { get; init; } = string.Empty;
    public string DisplayName { get; init; } = string.Empty;
    public string? PictureUrl { get; init; }
}
