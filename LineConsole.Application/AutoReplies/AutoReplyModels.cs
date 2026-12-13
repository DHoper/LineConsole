using LineConsole.Application.Broadcasts;
using LineConsole.Application.Friends;
using LineConsole.Application.Tags;
using LineConsole.Domain.Entities;

namespace LineConsole.Application.AutoReplies;

// ---------- 營業時間 ----------

/// <param name="Start">開始時間，例如 "10:00"</param>
/// <param name="End">結束時間，例如 "21:00"；可以填 "24:00"；比開始早代表跨過半夜（例如 18:00–02:00）</param>
public sealed record TimeRange(string Start, string End);

/// <param name="Day">星期幾：0＝星期日、1＝星期一…6＝星期六</param>
public sealed record BusinessDay(int Day, bool Open, List<TimeRange> Ranges);

public sealed record BusinessHours(List<BusinessDay> Days);

// ---------- 設定（歡迎訊息、營業時間外、AI） ----------

/// <param name="Available">平台有沒有接上 AI（沒設定金鑰時是 false）</param>
/// <param name="MonthlyLimit">這個工作區每月可以用幾次 AI 回覆（含測試）</param>
/// <param name="Provider">客人的訊息會送到哪一家 AI（給店家看的說明）</param>
public sealed record AiUsageView(bool Available, string? UnavailableReason, int UsedThisMonth, int MonthlyLimit, string Provider);

public sealed record AutoReplySettingsView(
    bool WelcomeEnabled,
    List<MessageItem> WelcomeMessages,
    bool AwayEnabled,
    List<MessageItem> AwayMessages,
    BusinessHours Hours,
    string HoursSummary,
    bool OpenNow,
    bool AiEnabled,
    bool AiOutsideHoursOnly,
    string AiKnowledge,
    Guid? AiHandoffTagId,
    AiUsageView Ai,
    DateTime? UpdatedAt);

public sealed record SaveWelcomeInput(bool Enabled, List<MessageItem>? Messages);

public sealed record SaveAwayInput(bool Enabled, List<MessageItem>? Messages, BusinessHours? Hours);

/// <param name="Knowledge">店家資料：營業時間以外的地址、菜單、價格、常見問題… AI 只照這些回答</param>
/// <param name="HandoffTagId">AI 答不出來、要真人回覆時，幫客人貼的標籤（可以不設）</param>
/// <param name="OutsideHoursOnly">只在營業時間外由 AI 回覆（營業時間店員自己用 LINE 官方帳號 App 回，避免 AI 插話）</param>
public sealed record SaveAiInput(bool Enabled, string? Knowledge, Guid? HandoffTagId, bool OutsideHoursOnly = false);

public sealed record AiTestInput(string? Question);

public sealed record AiTestResult(string Reply, bool NeedsHuman, AiUsageView Usage);

// ---------- 關鍵字回覆 ----------

public sealed record AutoReplyRuleView(
    Guid Id,
    string Name,
    List<string> Keywords,
    KeywordMatch Match,
    List<MessageItem> Messages,
    List<TagChip> Tags,
    bool Enabled,
    int SortOrder,
    int HitCount,
    DateTime? LastHitAt,
    DateTime CreatedAt,
    DateTime UpdatedAt);

/// <param name="TagIds">符合時也幫客人貼上這些標籤</param>
public sealed record SaveAutoReplyRuleInput(string? Name, List<string>? Keywords, KeywordMatch Match, List<MessageItem>? Messages,
    List<Guid>? TagIds, bool Enabled = true);

/// <summary>關鍵字規則的新順序（由上到下先比對）</summary>
public sealed record ReorderRulesInput(List<Guid>? RuleIds);

// ---------- 回覆紀錄 ----------

public enum AutoReplyKind
{
    /// <summary>加入好友的歡迎訊息</summary>
    Welcome,
    /// <summary>關鍵字回覆</summary>
    Keyword,
    /// <summary>營業時間外的回覆</summary>
    Away,
    /// <summary>AI 回覆</summary>
    Ai,
    /// <summary>後台按「試問 AI」（不會送給客人，但算 AI 次數）</summary>
    AiTest
}

public enum AutoReplyStatus
{
    /// <summary>AI 回覆排隊中</summary>
    Pending,
    /// <summary>AI 正在想</summary>
    Running,
    Sent,
    Failed,
    /// <summary>沒有回（例如 LINE 的回覆期限過了、AI 次數用完）</summary>
    Skipped
}

public sealed record AutoReplyLogView(
    Guid Id,
    AutoReplyKind Kind,
    AutoReplyStatus Status,
    Guid? FriendId,
    string? FriendName,
    string? FriendPictureUrl,
    string? RuleName,
    string? IncomingText,
    string? ReplyText,
    bool Handoff,
    string? Error,
    DateTime CreatedAt);

// ---------- 介面 ----------

/// <summary>後台的自動回覆設定（成員以上都可以改：日常工作）</summary>
public interface IAutoReplyService
{
    Task<AutoReplySettingsView> GetSettingsAsync(Guid accountId, CancellationToken ct = default);
    Task<AutoReplySettingsView> SaveWelcomeAsync(Guid accountId, SaveWelcomeInput input, CancellationToken ct = default);
    Task<AutoReplySettingsView> SaveAwayAsync(Guid accountId, SaveAwayInput input, CancellationToken ct = default);
    Task<AutoReplySettingsView> SaveAiAsync(Guid accountId, SaveAiInput input, CancellationToken ct = default);

    /// <summary>用目前的店家資料問 AI 一題（不會送給客人）</summary>
    Task<AiTestResult> TestAiAsync(Guid accountId, AiTestInput input, CancellationToken ct = default);

    Task<List<AutoReplyRuleView>> ListRulesAsync(Guid accountId, CancellationToken ct = default);
    Task<AutoReplyRuleView> CreateRuleAsync(Guid accountId, SaveAutoReplyRuleInput input, CancellationToken ct = default);
    Task<AutoReplyRuleView> UpdateRuleAsync(Guid accountId, Guid ruleId, SaveAutoReplyRuleInput input, CancellationToken ct = default);
    Task DeleteRuleAsync(Guid accountId, Guid ruleId, CancellationToken ct = default);
    Task<List<AutoReplyRuleView>> ReorderRulesAsync(Guid accountId, ReorderRulesInput input, CancellationToken ct = default);

    Task<PagedResult<AutoReplyLogView>> ListLogsAsync(Guid accountId, AutoReplyKind? kind, int page, int pageSize, CancellationToken ct = default);
}

/// <summary>收到好友的事件時決定要不要自動回覆、回什麼（Webhook 背景處理時呼叫）</summary>
public interface IAutoReplier
{
    /// <param name="followChanged">這是一次真的加入好友（或解除封鎖），不是重複的事件</param>
    Task HandleAsync(LineWebhookEvent e, LineFriend friend, bool followChanged, CancellationToken ct = default);
}

/// <summary>處理排隊中的 AI 回覆（背景服務呼叫；測試也直接呼叫）</summary>
public interface IAiReplyRunner
{
    /// <summary>處理最多 <paramref name="max"/> 筆，回傳處理了幾筆</summary>
    Task<int> RunPendingAsync(int max = 4, CancellationToken ct = default);
}

// ---------- AI ----------

public sealed record AiTurn(string Customer, string Reply);

/// <param name="Knowledge">店家自己寫的資料</param>
/// <param name="HoursSummary">營業時間的白話說明</param>
/// <param name="NowLocal">台灣時間的現在</param>
/// <param name="History">同一位客人最近的幾來幾往（舊的在前）</param>
public sealed record AiQuestion(
    string ShopName,
    string Knowledge,
    string HoursSummary,
    DateTime NowLocal,
    bool OpenNow,
    string? CustomerName,
    IReadOnlyList<AiTurn> History,
    string Question);

/// <param name="NeedsHuman">AI 答不出來或客人要找真人（訂位、客訴…）</param>
public sealed record AiAnswer(string Reply, bool NeedsHuman, int InputTokens, int OutputTokens);

/// <summary>AI 不能用（平台沒設定金鑰、服務暫時出錯）</summary>
public sealed class AiUnavailableException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>問 AI。正式環境接 DeepSeek（預設）或 Claude；展示模式用假的（不連網）</summary>
public interface IAiResponder
{
    bool IsAvailable { get; }

    /// <summary>不能用的原因（給店家看）</summary>
    string? UnavailableReason { get; }

    Task<AiAnswer> AnswerAsync(AiQuestion question, CancellationToken ct = default);
}
