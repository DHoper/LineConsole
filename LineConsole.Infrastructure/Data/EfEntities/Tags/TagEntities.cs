using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using LineConsole.Application.Tags;

namespace LineConsole.Infrastructure.Data.EfEntities.Tags;

/// <summary>好友標籤（每個官方帳號各自一套，名稱不能重複）</summary>
[Table("friend_tags")]
public class FriendTagEntity
{
    [Key, Column("id")] public Guid Id { get; set; }
    [Column("account_id")] public Guid AccountId { get; set; }

    [Required, MaxLength(30), Column("name")]
    public string Name { get; set; } = string.Empty;

    [Required, MaxLength(20), Column("color")]
    public string Color { get; set; } = "gray";

    [Column("created_at")] public DateTime CreatedAt { get; set; }
}

/// <summary>哪位好友有哪個標籤。刪掉標籤或好友，這裡跟著刪</summary>
[Table("friend_tag_links")]
public class FriendTagLinkEntity
{
    [Column("friend_id")] public Guid FriendId { get; set; }
    [Column("tag_id")] public Guid TagId { get; set; }

    /// <summary>manual（手動）、csv（匯入）、rule（自動貼標規則）</summary>
    [Required, MaxLength(10), Column("source")]
    public string Source { get; set; } = FriendTagSources.Manual;

    [Column("created_at")] public DateTime CreatedAt { get; set; }

    [ForeignKey(nameof(FriendId))] public LineFriendEntity? Friend { get; set; }
    [ForeignKey(nameof(TagId))] public FriendTagEntity? Tag { get; set; }
}

public static class FriendTagSources
{
    public const string Manual = "manual";
    public const string Csv = "csv";
    public const string Rule = "rule";
    /// <summary>點了推播裡的連結</summary>
    public const string Click = "click";
}

/// <summary>自動貼標規則：加好友、點選單（postback）、關鍵字 → 貼某個標籤</summary>
[Table("tag_rules")]
public class TagRuleEntity
{
    [Key, Column("id")] public Guid Id { get; set; }
    [Column("account_id")] public Guid AccountId { get; set; }
    [Column("tag_id")] public Guid TagId { get; set; }

    [Column("trigger"), MaxLength(20)]
    public AutoTagTrigger Trigger { get; set; }

    /// <summary>postback data 或關鍵字；加入好友規則沒有值</summary>
    [MaxLength(300), Column("value")]
    public string? Value { get; set; }

    [Column("match"), MaxLength(20)]
    public KeywordMatch Match { get; set; }

    [Column("enabled")] public bool Enabled { get; set; } = true;
    [Column("created_at")] public DateTime CreatedAt { get; set; }

    [ForeignKey(nameof(TagId))] public FriendTagEntity? Tag { get; set; }
}

/// <summary>分眾：一組標籤條件（存成 JSON，見 <see cref="SegmentConditions"/>）</summary>
[Table("segments")]
public class SegmentEntity
{
    [Key, Column("id")] public Guid Id { get; set; }
    [Column("account_id")] public Guid AccountId { get; set; }

    [Required, MaxLength(50), Column("name")]
    public string Name { get; set; } = string.Empty;

    [Required, MaxLength(4000), Column("conditions")]
    public string Conditions { get; set; } = "{}";

    [Column("created_at")] public DateTime CreatedAt { get; set; }
    [Column("updated_at")] public DateTime UpdatedAt { get; set; }
}

/// <summary>依分眾顯示不同圖文選單：符合這個分眾的好友綁定這個選單。Priority 小的先比對</summary>
[Table("segment_menu_rules")]
public class SegmentMenuRuleEntity
{
    [Key, Column("id")] public Guid Id { get; set; }
    [Column("account_id")] public Guid AccountId { get; set; }
    [Column("segment_id")] public Guid SegmentId { get; set; }

    /// <summary>本系統的圖文選單 ID（rich_menus.id）</summary>
    [Column("rich_menu_id")] public Guid RichMenuId { get; set; }

    [Column("priority")] public int Priority { get; set; }
    [Column("created_at")] public DateTime CreatedAt { get; set; }

    [ForeignKey(nameof(SegmentId))] public SegmentEntity? Segment { get; set; }
    [ForeignKey(nameof(RichMenuId))] public RichMenuEntity? RichMenu { get; set; }
}
