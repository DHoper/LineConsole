using LineConsole.Application.Friends;

namespace LineConsole.Application.Broadcasts;

// ---------- 訊息內容（編輯器用的格式，送出時才轉成 LINE 的格式） ----------

public static class MessageKinds
{
    public const string Text = "text";
    public const string Image = "image";

    /// <summary>按鈕卡片（LINE 的 buttons 樣板訊息）：可以有圖、標題、說明和最多 4 個按鈕</summary>
    public const string Buttons = "buttons";
}

public static class ButtonActions
{
    /// <summary>開網址</summary>
    public const string Uri = "uri";

    /// <summary>替好友送出一句話（可以觸發自動貼標的關鍵字）</summary>
    public const string Message = "message";

    /// <summary>送回一段資料（可以觸發「點了某個按鈕就貼標」）</summary>
    public const string Postback = "postback";
}

public sealed record MessageButton(string? Label, string? Action, string? Value);

public sealed record MessageItem
{
    public string Type { get; init; } = MessageKinds.Text;

    /// <summary>文字訊息的內容；按鈕卡片的說明文字</summary>
    public string? Text { get; init; }

    /// <summary>圖片訊息的圖；按鈕卡片上方的圖（可以不放）</summary>
    public Guid? ImageId { get; init; }

    /// <summary>按鈕卡片的標題（可以不放）</summary>
    public string? Title { get; init; }

    public List<MessageButton> Buttons { get; init; } = [];
}

// ---------- 推播 ----------

public enum BroadcastStatus
{
    /// <summary>草稿：還可以改</summary>
    Draft,

    /// <summary>已預約（或按了「立即發送」正在排隊）</summary>
    Scheduled,

    /// <summary>發送中</summary>
    Sending,

    /// <summary>發送完成（可能有部分失敗，看 FailedCount）</summary>
    Sent,

    /// <summary>一則都沒送出去</summary>
    Failed
}

public enum BroadcastAudience
{
    /// <summary>全部好友：用 LINE 的 broadcast，連我們名單上沒有的好友也收得到</summary>
    All,

    /// <summary>某個分眾：用 multicast，每次 500 人</summary>
    Segment
}

/// <param name="RecipientCount">預計發送人數（全部好友時是我們名單上追蹤中的人數，實際以 LINE 為準）</param>
/// <param name="Clicks">所有追蹤連結的點擊次數</param>
public sealed record BroadcastView(
    Guid Id,
    string Name,
    BroadcastStatus Status,
    BroadcastAudience Audience,
    Guid? SegmentId,
    string? SegmentName,
    List<MessageItem> Messages,
    bool TrackClicks,
    DateTime? ScheduledAt,
    DateTime? StartedAt,
    DateTime? CompletedAt,
    int RecipientCount,
    int SentCount,
    int FailedCount,
    string? LastError,
    int Clicks,
    string? CreatedBy,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    TagChip? ClickTag = null,
    int Clickers = 0);

/// <param name="Clickers">點過的人數（只有個人連結才知道是誰，同一人點很多次算一位）</param>
public sealed record TrackedLinkView(string Url, string ShortUrl, int Clicks, DateTime? LastClickedAt, int Clickers = 0);

/// <param name="Batches">分成幾批送（每批最多 500 人）</param>
/// <param name="BatchesDone">已經處理完的批數（成功或失敗）</param>
public sealed record BroadcastDetail(BroadcastView Broadcast, List<TrackedLinkView> Links, int Batches, int BatchesDone);

/// <param name="ClickTagId">點了連結的好友自動貼上這個標籤（要打開追蹤點擊；改成一位一位發，每個人的連結不一樣）</param>
public sealed record SaveBroadcastInput(string? Name, BroadcastAudience Audience, Guid? SegmentId, List<MessageItem>? Messages, bool TrackClicks = true,
    Guid? ClickTagId = null);

/// <param name="ScheduledAt">預約時間（UTC）；不填就是立即發送</param>
public sealed record ScheduleBroadcastInput(DateTime? ScheduledAt);

public sealed record EstimateAudienceInput(BroadcastAudience Audience, Guid? SegmentId);

/// <param name="Approximate">全部好友時是「大約」：LINE 上可能還有我們名單沒有的好友</param>
public sealed record AudienceEstimate(int Count, bool Approximate, string Summary);

/// <summary>
/// 官方帳號本月的訊息則數（店家自己付給 LINE 的方案，不是我們收的）。
/// <paramref name="Available"/> 是 false 代表這次問不到（LINE 暫時沒回應）。
/// </summary>
/// <param name="Limit">本月可以發幾則；null＝沒有上限</param>
/// <param name="Remaining">還剩幾則；null＝沒有上限或問不到</param>
public sealed record MessageQuotaView(bool Available, int? Limit, int Used, int? Remaining);

public sealed record TestSendInput(List<MessageItem>? Messages, List<Guid>? FriendIds);

public sealed record TestSendResult(int Recipients);

public sealed record MessageImageView(Guid Id, string Url, int Size);

public interface IBroadcastService
{
    Task<PagedResult<BroadcastView>> ListAsync(Guid accountId, int page, int pageSize, CancellationToken ct = default);
    Task<BroadcastDetail> GetAsync(Guid accountId, Guid broadcastId, CancellationToken ct = default);
    Task<BroadcastView> CreateAsync(Guid accountId, SaveBroadcastInput input, CancellationToken ct = default);

    /// <summary>只有草稿可以改</summary>
    Task<BroadcastView> UpdateAsync(Guid accountId, Guid broadcastId, SaveBroadcastInput input, CancellationToken ct = default);

    /// <summary>草稿和已經發完的可以刪；預約中、發送中的要先取消或等它發完</summary>
    Task DeleteAsync(Guid accountId, Guid broadcastId, CancellationToken ct = default);

    /// <summary>複製成一則新的草稿（例如再發一次）</summary>
    Task<BroadcastView> DuplicateAsync(Guid accountId, Guid broadcastId, CancellationToken ct = default);

    /// <summary>立即發送或預約。送出前先請 LINE 檢查訊息格式</summary>
    Task<BroadcastView> ScheduleAsync(Guid accountId, Guid broadcastId, ScheduleBroadcastInput input, CancellationToken ct = default);

    /// <summary>取消預約，回到草稿</summary>
    Task<BroadcastView> CancelAsync(Guid accountId, Guid broadcastId, CancellationToken ct = default);

    Task<AudienceEstimate> EstimateAsync(Guid accountId, EstimateAudienceInput input, CancellationToken ct = default);
    Task<MessageQuotaView> QuotaAsync(Guid accountId, CancellationToken ct = default);

    /// <summary>先發給自己或同事看看（也會算 LINE 的則數）</summary>
    Task<TestSendResult> TestSendAsync(Guid accountId, TestSendInput input, CancellationToken ct = default);

    Task<MessageImageView> UploadImageAsync(Guid accountId, Stream content, CancellationToken ct = default);
}

/// <summary>不用登入的部分：LINE 來抓圖片、好友點追蹤連結</summary>
public interface IBroadcastPublic
{
    Task<(byte[] Data, string ContentType)?> GetImageAsync(Guid imageId, CancellationToken ct = default);

    /// <summary>記一次點擊（看起來是機器人的不算），回傳要轉去的網址；找不到回 null</summary>
    Task<string?> ClickAsync(string code, string? token, string? userAgent, CancellationToken ct = default);
}
