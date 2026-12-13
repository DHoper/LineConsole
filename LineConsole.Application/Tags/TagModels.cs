using LineConsole.Application.Friends;
using LineConsole.Application.Jobs;
using LineConsole.Domain.Entities;

namespace LineConsole.Application.Tags;

// ---------- 標籤 ----------

/// <summary>標籤可以選的顏色（前端對應成色票）</summary>
public static class TagColors
{
    public static readonly string[] All = ["gray", "red", "orange", "amber", "green", "teal", "blue", "indigo", "purple", "pink"];

    public static string Normalize(string? color, int fallbackIndex) =>
        All.Contains(color) ? color! : All[Math.Abs(fallbackIndex) % All.Length];
}

public sealed record TagView(Guid Id, string Name, string Color, int FriendCount, int RuleCount, DateTime CreatedAt);

public sealed record SaveTagInput(string? Name, string? Color);

/// <summary>幫一群好友貼標籤或移除標籤（一次最多 1,000 人）</summary>
public sealed record ChangeFriendTagsInput(List<Guid>? FriendIds, List<Guid>? AddTagIds, List<Guid>? RemoveTagIds);

public sealed record ChangeFriendTagsResult(int Friends, int Added, int Removed);

// ---------- 自動貼標規則 ----------

/// <summary>什麼時候自動貼標籤</summary>
public enum AutoTagTrigger
{
    /// <summary>加入好友（或解除封鎖）</summary>
    Follow,
    /// <summary>點了圖文選單上「Postback」動作的區塊（比對 postback data）</summary>
    Postback,
    /// <summary>傳了符合關鍵字的文字訊息（圖文選單的「傳送訊息」區塊也算）</summary>
    Keyword
}

public enum KeywordMatch
{
    /// <summary>整句一樣（不分大小寫、忽略前後空白）</summary>
    Exact,
    /// <summary>訊息裡有這個字</summary>
    Contains
}

public sealed record TagRuleView(Guid Id, Guid TagId, string TagName, string TagColor, AutoTagTrigger Trigger, string? Value, KeywordMatch Match,
    bool Enabled, string Description, DateTime CreatedAt);

public sealed record SaveTagRuleInput(Guid TagId, AutoTagTrigger Trigger, string? Value, KeywordMatch Match = KeywordMatch.Exact, bool Enabled = true);

/// <summary>圖文選單裡設定成 Postback 的區塊（建立「點選單貼標」規則時讓人選）</summary>
public sealed record PostbackOption(string Data, string MenuName, int AreaNumber);

// ---------- CSV ----------

public sealed record TagImportResult(int Rows, int MatchedFriends, int TagsAdded, List<string> CreatedTags, int UnknownUsers,
    List<string> UnknownUserSamples, List<string> Errors);

public sealed record CsvFile(string FileName, byte[] Content);

public interface ITagService
{
    Task<List<TagView>> ListAsync(Guid accountId, CancellationToken ct = default);
    Task<TagView> CreateAsync(Guid accountId, SaveTagInput input, CancellationToken ct = default);
    Task<TagView> UpdateAsync(Guid accountId, Guid tagId, SaveTagInput input, CancellationToken ct = default);
    Task DeleteAsync(Guid accountId, Guid tagId, CancellationToken ct = default);

    Task<ChangeFriendTagsResult> ChangeFriendTagsAsync(Guid accountId, ChangeFriendTagsInput input, CancellationToken ct = default);

    Task<List<TagRuleView>> ListRulesAsync(Guid accountId, CancellationToken ct = default);
    Task<TagRuleView> CreateRuleAsync(Guid accountId, SaveTagRuleInput input, CancellationToken ct = default);
    Task<TagRuleView> UpdateRuleAsync(Guid accountId, Guid ruleId, SaveTagRuleInput input, CancellationToken ct = default);
    Task DeleteRuleAsync(Guid accountId, Guid ruleId, CancellationToken ct = default);
    Task<List<PostbackOption>> ListPostbackOptionsAsync(Guid accountId, CancellationToken ct = default);

    /// <summary>從 CSV 幫好友貼標籤（只會新增標籤，不會移除）。沒看過的標籤名稱會自動建立</summary>
    Task<TagImportResult> ImportCsvAsync(Guid accountId, Stream csv, CancellationToken ct = default);

    /// <summary>好友名單＋標籤匯出成 CSV（Excel 打得開）</summary>
    Task<CsvFile> ExportCsvAsync(Guid accountId, CancellationToken ct = default);
}

/// <summary>Webhook 事件處理時自動貼標籤（加好友、點選單、關鍵字）</summary>
public interface IAutoTagger
{
    /// <summary>依事件和規則幫這位好友貼標籤，回傳新貼了幾個</summary>
    /// <param name="followChanged">follow 事件真的讓他變成好友（新加入或解除封鎖），才套用「加入好友」規則</param>
    Task<int> ApplyAsync(LineWebhookEvent webhookEvent, Guid friendId, bool followChanged, CancellationToken ct = default);
}

// ---------- 分眾 ----------

/// <summary>
/// 分眾條件。全部條件都要符合（且）：
/// 有 <see cref="AllOf"/> 的每一個標籤、有 <see cref="AnyOf"/> 其中至少一個、沒有 <see cref="NoneOf"/> 任何一個、
/// 最近 <see cref="FollowedWithinDays"/> 天內加入。沒設的條件不限制；什麼都沒設＝全部追蹤中的好友。
/// 封鎖的人收不到訊息、也看不到選單，一律不算。
/// </summary>
public sealed record SegmentConditions
{
    public List<Guid> AllOf { get; init; } = [];
    public List<Guid> AnyOf { get; init; } = [];
    public List<Guid> NoneOf { get; init; } = [];
    public int? FollowedWithinDays { get; init; }
}

public sealed record SegmentView(Guid Id, string Name, SegmentConditions Conditions, string Summary, int Count, bool UsedByMenuRule, DateTime UpdatedAt);

public sealed record SaveSegmentInput(string? Name, SegmentConditions? Conditions);

public sealed record SegmentPreview(int Count, string Summary, List<FriendItem> Sample);

public interface ISegmentService
{
    Task<List<SegmentView>> ListAsync(Guid accountId, CancellationToken ct = default);
    Task<SegmentView> CreateAsync(Guid accountId, SaveSegmentInput input, CancellationToken ct = default);
    Task<SegmentView> UpdateAsync(Guid accountId, Guid segmentId, SaveSegmentInput input, CancellationToken ct = default);
    Task DeleteAsync(Guid accountId, Guid segmentId, CancellationToken ct = default);

    /// <summary>還沒存的條件先算人數（編輯時即時顯示）</summary>
    Task<SegmentPreview> PreviewAsync(Guid accountId, SegmentConditions conditions, CancellationToken ct = default);
}

// ---------- 依分眾顯示不同圖文選單 ----------

/// <param name="RichMenuId">LINE 的圖文選單 ID（跟圖文選單頁一樣）</param>
/// <param name="Applied">目前被綁到這個選單的好友人數</param>
public sealed record SegmentMenuRuleView(Guid Id, int Priority, Guid SegmentId, string SegmentName, int SegmentCount,
    string RichMenuId, string RichMenuName, int Applied);

public sealed record SaveSegmentMenuRuleInput(Guid SegmentId, string? RichMenuId);

/// <summary>套用進度（背景工作回報）</summary>
public sealed record SegmentMenuSyncProgress(int Following, int Linked, int Unlinked, int Unchanged, bool Done);

public sealed record SegmentMenuStatus(List<SegmentMenuRuleView> Rules, JobView? LastSync, SegmentMenuSyncProgress? Progress);

public interface ISegmentMenuService
{
    Task<SegmentMenuStatus> GetAsync(Guid accountId, CancellationToken ct = default);
    Task<SegmentMenuRuleView> CreateRuleAsync(Guid accountId, SaveSegmentMenuRuleInput input, CancellationToken ct = default);
    Task DeleteRuleAsync(Guid accountId, Guid ruleId, CancellationToken ct = default);

    /// <summary>調整優先順序（同時符合兩個分眾的人，看排前面的）</summary>
    Task<SegmentMenuStatus> ReorderAsync(Guid accountId, List<Guid> ruleIds, CancellationToken ct = default);

    /// <summary>馬上重新套用一次</summary>
    Task<SegmentMenuStatus> SyncNowAsync(Guid accountId, CancellationToken ct = default);
}

/// <summary>「好友的標籤變了，分眾選單要重新算」：排一個背景工作（短時間內多次只會排一個）</summary>
public interface ISegmentMenuSync
{
    /// <summary>這個帳號有分眾選單規則（或還有綁著的好友）才排</summary>
    Task RequestIfNeededAsync(Guid accountId, CancellationToken ct = default);

    Task RequestAsync(Guid accountId, CancellationToken ct = default);
}
