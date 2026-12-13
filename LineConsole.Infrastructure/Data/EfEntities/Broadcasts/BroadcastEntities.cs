using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using LineConsole.Application.Broadcasts;
using LineConsole.Infrastructure.Data.EfEntities.Tags;

namespace LineConsole.Infrastructure.Data.EfEntities.Broadcasts;

/// <summary>一則推播（草稿、預約、發送紀錄都是這張表）</summary>
[Table("broadcasts")]
public class BroadcastEntity
{
    [Key, Column("id")] public Guid Id { get; set; }
    [Column("account_id")] public Guid AccountId { get; set; }

    /// <summary>給店家自己看的名稱（好友看不到）</summary>
    [Required, MaxLength(100), Column("name")]
    public string Name { get; set; } = string.Empty;

    [Column("status"), MaxLength(20)]
    public BroadcastStatus Status { get; set; }

    [Column("audience"), MaxLength(20)]
    public BroadcastAudience Audience { get; set; }

    /// <summary>分眾被刪掉時變成空的（草稿要重新選；發過的看 <see cref="SegmentName"/>）</summary>
    [Column("segment_id")] public Guid? SegmentId { get; set; }

    /// <summary>儲存、發送當下的分眾名稱（分眾之後改名或刪掉，發送紀錄還看得懂）</summary>
    [MaxLength(50), Column("segment_name")]
    public string? SegmentName { get; set; }

    /// <summary>編輯器的訊息內容（JSON，<see cref="MessageItem"/> 陣列）</summary>
    [Required, Column("messages")]
    public string Messages { get; set; } = "[]";

    [Column("track_clicks")] public bool TrackClicks { get; set; } = true;

    /// <summary>點了連結的好友自動貼上這個標籤（標籤被刪掉時變成空的）。有設定時每位好友拿到自己的連結，才知道是誰點的</summary>
    [Column("click_tag_id")] public Guid? ClickTagId { get; set; }

    /// <summary>發送時決定：是不是一位一位發、每個人的連結不一樣（有設定點擊標籤、訊息裡也有網址）</summary>
    [Column("personal_links")] public bool PersonalLinks { get; set; }

    /// <summary>個人連結的簽章金鑰（每則推播一把，發送時產生）：連結被改掉就認不出是誰，不會貼錯人</summary>
    [MaxLength(64), Column("click_secret")]
    public string? ClickSecret { get; set; }

    [Column("scheduled_at")] public DateTime? ScheduledAt { get; set; }

    /// <summary>每次預約換一個：取消、改時間後，舊的背景工作醒來發現對不上就不發</summary>
    [Column("schedule_token")] public Guid? ScheduleToken { get; set; }

    [Column("started_at")] public DateTime? StartedAt { get; set; }
    [Column("completed_at")] public DateTime? CompletedAt { get; set; }

    [Column("recipient_count")] public int RecipientCount { get; set; }
    [Column("sent_count")] public int SentCount { get; set; }
    [Column("failed_count")] public int FailedCount { get; set; }

    [MaxLength(500), Column("last_error")]
    public string? LastError { get; set; }

    /// <summary>真正送給 LINE 的訊息（JSON，連結已換成追蹤網址）。開始發送時產生，重試時送一模一樣的內容</summary>
    [Column("line_payload")]
    public string? LinePayload { get; set; }

    [Column("created_by")] public Guid? CreatedBy { get; set; }
    [Column("created_at")] public DateTime CreatedAt { get; set; }
    [Column("updated_at")] public DateTime UpdatedAt { get; set; }

    [ForeignKey(nameof(SegmentId))] public SegmentEntity? Segment { get; set; }
    [ForeignKey(nameof(ClickTagId))] public FriendTagEntity? ClickTag { get; set; }
}

/// <summary>
/// 推播分批：每批最多 500 人（LINE multicast 的上限），各有一把重試金鑰（X-Line-Retry-Key）。
/// 同一批重送時 LINE 認得金鑰，不會讓好友收到兩次。個人連結一位一位發，每批 100 人，每個人的金鑰從批次金鑰算出來。
/// </summary>
[Table("broadcast_batches")]
public class BroadcastBatchEntity
{
    [Key, Column("id")] public Guid Id { get; set; }
    [Column("broadcast_id")] public Guid BroadcastId { get; set; }

    /// <summary>第幾批（從 1 開始）</summary>
    [Column("number")] public int Number { get; set; }

    /// <summary>這批的 LINE userId（JSON 陣列）；發給全部好友時是空的</summary>
    [Required, Column("user_ids")]
    public string UserIds { get; set; } = "[]";

    [Column("recipient_count")] public int RecipientCount { get; set; }
    [Column("retry_key")] public Guid RetryKey { get; set; }

    [Required, MaxLength(10), Column("status")]
    public string Status { get; set; } = BroadcastBatchStatus.Pending;

    [MaxLength(500), Column("error")]
    public string? Error { get; set; }

    [Column("sent_at")] public DateTime? SentAt { get; set; }

    [ForeignKey(nameof(BroadcastId))] public BroadcastEntity? Broadcast { get; set; }
}

public static class BroadcastBatchStatus
{
    public const string Pending = "pending";
    public const string Sent = "sent";
    public const string Failed = "failed";
}

/// <summary>追蹤連結：推播裡的網址換成 /r/{code}，好友點了先到我們這裡記一次，再轉去原本的網址</summary>
[Table("tracked_links")]
public class TrackedLinkEntity
{
    [Key, Column("id")] public Guid Id { get; set; }
    [Column("account_id")] public Guid AccountId { get; set; }
    [Column("broadcast_id")] public Guid BroadcastId { get; set; }

    [Required, MaxLength(16), Column("code")]
    public string Code { get; set; } = string.Empty;

    [Required, MaxLength(1000), Column("url")]
    public string Url { get; set; } = string.Empty;

    [Column("clicks")] public int Clicks { get; set; }
    [Column("last_clicked_at")] public DateTime? LastClickedAt { get; set; }
    [Column("created_at")] public DateTime CreatedAt { get; set; }

    [ForeignKey(nameof(BroadcastId))] public BroadcastEntity? Broadcast { get; set; }
}

/// <summary>誰點了哪個連結（只有個人連結才知道是誰）：同一人點同一個連結只記第一次</summary>
[Table("tracked_link_clicks")]
public class TrackedLinkClickEntity
{
    [Key, Column("id")] public Guid Id { get; set; }
    [Column("broadcast_id")] public Guid BroadcastId { get; set; }
    [Column("link_id")] public Guid LinkId { get; set; }
    [Column("friend_id")] public Guid FriendId { get; set; }
    [Column("clicked_at")] public DateTime ClickedAt { get; set; }

    [ForeignKey(nameof(LinkId))] public TrackedLinkEntity? Link { get; set; }
}

/// <summary>
/// 推播用的圖片（只記哪個帳號的、格式、大小；檔案本身在 <see cref="LineConsole.Infrastructure.Media.IMediaStore"/>）。
/// LINE 發送時會用公開網址 /media/{id} 來抓：正式環境由 CloudFront 從 S3 給，展示模式由程式從資料庫給。
/// 前端上傳前先縮到 1 MB 以內（LINE 預覽圖的上限），同一張圖當原圖也當預覽圖。
/// </summary>
[Table("message_images")]
public class MessageImageEntity
{
    [Key, Column("id")] public Guid Id { get; set; }
    [Column("account_id")] public Guid AccountId { get; set; }

    [Required, MaxLength(30), Column("content_type")]
    public string ContentType { get; set; } = "image/jpeg";

    [Column("size")] public int Size { get; set; }
    [Column("created_at")] public DateTime CreatedAt { get; set; }
}
