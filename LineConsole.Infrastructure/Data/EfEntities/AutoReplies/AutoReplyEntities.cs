using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using LineConsole.Application.AutoReplies;
using LineConsole.Application.Tags;

namespace LineConsole.Infrastructure.Data.EfEntities.AutoReplies;

/// <summary>每個官方帳號一筆：歡迎訊息、營業時間外回覆、AI 客服的設定</summary>
[Table("auto_reply_settings")]
public class AutoReplySettingsEntity
{
    [Key, Column("account_id")] public Guid AccountId { get; set; }

    [Column("welcome_enabled")] public bool WelcomeEnabled { get; set; }

    /// <summary>JSON，<see cref="Application.Broadcasts.MessageItem"/> 陣列</summary>
    [Required, Column("welcome_messages")]
    public string WelcomeMessages { get; set; } = "[]";

    [Column("away_enabled")] public bool AwayEnabled { get; set; }

    [Required, Column("away_messages")]
    public string AwayMessages { get; set; } = "[]";

    /// <summary>JSON，<see cref="BusinessHours"/></summary>
    [Required, Column("business_hours")]
    public string BusinessHours { get; set; } = "{}";

    [Column("ai_enabled")] public bool AiEnabled { get; set; }

    /// <summary>只在營業時間外由 AI 回覆</summary>
    [Column("ai_outside_hours_only")] public bool AiOutsideHoursOnly { get; set; }

    /// <summary>店家資料（AI 只照這些回答）</summary>
    [Required, Column("ai_knowledge")]
    public string AiKnowledge { get; set; } = string.Empty;

    /// <summary>AI 答不出來時幫客人貼的標籤；標籤刪掉就清空</summary>
    [Column("ai_handoff_tag_id")] public Guid? AiHandoffTagId { get; set; }

    [Column("updated_at")] public DateTime UpdatedAt { get; set; }
}

/// <summary>關鍵字回覆規則：好友傳的文字符合其中一個關鍵字就回覆（由上到下比對，第一個符合的算）</summary>
[Table("auto_reply_rules")]
public class AutoReplyRuleEntity
{
    [Key, Column("id")] public Guid Id { get; set; }
    [Column("account_id")] public Guid AccountId { get; set; }

    [Required, MaxLength(50), Column("name")]
    public string Name { get; set; } = string.Empty;

    /// <summary>JSON 字串陣列</summary>
    [Required, Column("keywords")]
    public string Keywords { get; set; } = "[]";

    [Column("match"), MaxLength(20)]
    public KeywordMatch Match { get; set; }

    [Required, Column("messages")]
    public string Messages { get; set; } = "[]";

    /// <summary>符合時也貼上的標籤（JSON Guid 陣列；標籤被刪掉的會自動略過）</summary>
    [Required, Column("tag_ids")]
    public string TagIds { get; set; } = "[]";

    [Column("enabled")] public bool Enabled { get; set; } = true;
    [Column("sort_order")] public int SortOrder { get; set; }
    [Column("hit_count")] public int HitCount { get; set; }
    [Column("last_hit_at")] public DateTime? LastHitAt { get; set; }
    [Column("created_at")] public DateTime CreatedAt { get; set; }
    [Column("updated_at")] public DateTime UpdatedAt { get; set; }
}

/// <summary>
/// 自動回覆紀錄：回了誰、回什麼（店家看機器人有沒有亂回）。
/// AI 回覆也用這張表排隊：先存一筆 Pending（含 LINE 的回覆 token），背景服務再去問 AI、回覆後把 token 清掉。
/// </summary>
[Table("auto_reply_logs")]
public class AutoReplyLogEntity
{
    [Key, Column("id")] public Guid Id { get; set; }
    [Column("account_id")] public Guid AccountId { get; set; }

    /// <summary>後台測試 AI 時是空的；好友被刪掉也會清空</summary>
    [Column("friend_id")] public Guid? FriendId { get; set; }

    [Column("kind"), MaxLength(20)]
    public AutoReplyKind Kind { get; set; }

    [Column("status"), MaxLength(20)]
    public AutoReplyStatus Status { get; set; }

    [Column("rule_id")] public Guid? RuleId { get; set; }

    /// <summary>當下的規則名稱（規則之後改名、刪掉，紀錄還看得懂）</summary>
    [MaxLength(50), Column("rule_name")]
    public string? RuleName { get; set; }

    [MaxLength(1000), Column("incoming_text")]
    public string? IncomingText { get; set; }

    [MaxLength(2000), Column("reply_text")]
    public string? ReplyText { get; set; }

    /// <summary>AI 判斷要真人回覆</summary>
    [Column("handoff")] public bool Handoff { get; set; }

    [MaxLength(500), Column("error")]
    public string? Error { get; set; }

    /// <summary>LINE 的回覆 token（只在排隊時存，用完就清掉）</summary>
    [MaxLength(100), Column("reply_token")]
    public string? ReplyToken { get; set; }

    /// <summary>事件發生時間：LINE 的回覆 token 大約 1 分鐘內有效</summary>
    [Column("event_at")] public DateTime EventAt { get; set; }

    [Column("input_tokens")] public int InputTokens { get; set; }
    [Column("output_tokens")] public int OutputTokens { get; set; }

    [Column("locked_at")] public DateTime? LockedAt { get; set; }
    [Column("created_at")] public DateTime CreatedAt { get; set; }
    [Column("completed_at")] public DateTime? CompletedAt { get; set; }
}
