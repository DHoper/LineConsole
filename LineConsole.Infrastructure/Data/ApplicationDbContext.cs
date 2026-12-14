using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using LineConsole.Infrastructure.Data.EfEntities;
using LineConsole.Infrastructure.Data.EfEntities.Saas;
using LineConsole.Infrastructure.Data.EfEntities.AutoReplies;
using LineConsole.Infrastructure.Data.EfEntities.Broadcasts;
using LineConsole.Infrastructure.Data.EfEntities.Media;
using LineConsole.Infrastructure.Data.EfEntities.Tags;
using LineConsole.Infrastructure.Identity;

namespace LineConsole.Infrastructure.Data;

/// <summary>
/// EF Core 資料庫上下文，負責管理資料表對應與連線。
/// 也存 ASP.NET Data Protection 的金鑰（IDataProtectionKeyContext）：加密官方帳號憑證用的金鑰跟資料放在一起，
/// 容器重開、換機器都還解得開。
/// </summary>
public class ApplicationDbContext : IdentityDbContext<ApplicationUser>, IDataProtectionKeyContext
{
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
        : base(options)
    {
    }

    /// <summary>使用者擴充資料（對應 ASP.NET Identity 帳號）</summary>
    public DbSet<UserProfileEntity> UserProfiles { get; set; } = null!;

    /// <summary>LINE 官方帳號</summary>
    public DbSet<LineOfficialAccountEntity> LineOfficialAccounts { get; set; } = null!;

    /// <summary>Rich Menu 主資料表</summary>
    public DbSet<RichMenuEntity> RichMenus { get; set; } = null!;

    /// <summary>Rich Menu 點擊區域</summary>
    public DbSet<RichMenuAreaEntity> RichMenuAreas { get; set; } = null!;

    /// <summary>Rich Menu 排程資料</summary>
    public DbSet<RichMenuScheduleEntity> RichMenuSchedules { get; set; } = null!;

    /// <summary>官方帳號的好友</summary>
    public DbSet<LineFriendEntity> LineFriends { get; set; } = null!;

    /// <summary>Webhook 收件匣</summary>
    public DbSet<LineWebhookEventEntity> LineWebhookEvents { get; set; } = null!;

    /// <summary>工作區（店家）</summary>
    public DbSet<WorkspaceEntity> Workspaces { get; set; } = null!;

    /// <summary>工作區成員</summary>
    public DbSet<WorkspaceMemberEntity> WorkspaceMembers { get; set; } = null!;

    /// <summary>成員邀請</summary>
    public DbSet<WorkspaceInvitationEntity> WorkspaceInvitations { get; set; } = null!;

    /// <summary>操作紀錄</summary>
    public DbSet<AuditLogEntity> AuditLogs { get; set; } = null!;

    /// <summary>開店邀請（平台管理員寄的）</summary>
    public DbSet<PlatformInvitationEntity> PlatformInvitations { get; set; } = null!;

    /// <summary>背景工作佇列</summary>
    public DbSet<BackgroundJobEntity> BackgroundJobs { get; set; } = null!;

    /// <summary>ASP.NET Data Protection 的金鑰</summary>
    public DbSet<DataProtectionKey> DataProtectionKeys { get; set; } = null!;

    public DbSet<FriendTagEntity> FriendTags { get; set; } = null!;
    public DbSet<FriendTagLinkEntity> FriendTagLinks { get; set; } = null!;
    public DbSet<TagRuleEntity> TagRules { get; set; } = null!;
    public DbSet<SegmentEntity> Segments { get; set; } = null!;
    public DbSet<SegmentMenuRuleEntity> SegmentMenuRules { get; set; } = null!;
    public DbSet<BroadcastEntity> Broadcasts { get; set; } = null!;
    public DbSet<BroadcastBatchEntity> BroadcastBatches { get; set; } = null!;
    public DbSet<TrackedLinkEntity> TrackedLinks { get; set; } = null!;
    public DbSet<TrackedLinkClickEntity> TrackedLinkClicks { get; set; } = null!;
    public DbSet<MessageImageEntity> MessageImages { get; set; } = null!;
    public DbSet<MediaBlobEntity> MediaBlobs { get; set; } = null!;
    public DbSet<AutoReplySettingsEntity> AutoReplySettings { get; set; } = null!;
    public DbSet<AutoReplyRuleEntity> AutoReplyRules { get; set; } = null!;
    public DbSet<AutoReplyLogEntity> AutoReplyLogs { get; set; } = null!;

    /// <summary>
    /// 所有時間一律用 UTC 存取。PostgreSQL 的 timestamptz 只收 UTC，傳入沒標時區（Unspecified）或本地時間的值會直接報錯；
    /// 這裡寫入前先轉成 UTC，讀出來也標成 UTC，各個地方不用再自己 SpecifyKind。
    /// </summary>
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
        configurationBuilder.Properties<DateTime?>().HaveConversion<NullableUtcDateTimeConverter>();
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        // ---------- 工作區 ----------
        // 角色存文字（Owner/Admin/Member），資料庫裡直接看得懂
        builder.Entity<WorkspaceMemberEntity>().Property(x => x.Role).HasConversion<string>();
        builder.Entity<WorkspaceInvitationEntity>().Property(x => x.Role).HasConversion<string>();
        // 一個人在同一個工作區只會有一筆
        builder.Entity<WorkspaceMemberEntity>()
            .HasIndex(x => new { x.WorkspaceId, x.UserProfileId }).IsUnique();
        builder.Entity<WorkspaceMemberEntity>().HasIndex(x => x.UserProfileId);
        builder.Entity<WorkspaceInvitationEntity>().HasIndex(x => x.TokenHash).IsUnique();
        builder.Entity<WorkspaceInvitationEntity>().HasIndex(x => new { x.WorkspaceId, x.Email });
        builder.Entity<PlatformInvitationEntity>().HasIndex(x => x.TokenHash).IsUnique();
        builder.Entity<PlatformInvitationEntity>().HasIndex(x => x.Email);
        builder.Entity<AuditLogEntity>().HasIndex(x => new { x.WorkspaceId, x.CreatedAt });
        // 背景服務找「該做了」的工作
        builder.Entity<BackgroundJobEntity>().HasIndex(x => new { x.Status, x.RunAfter });
        builder.Entity<BackgroundJobEntity>().HasIndex(x => new { x.AccountId, x.Type, x.CreatedAt });

        // 同一個 LINE 官方帳號只能被一個工作區綁定（LINE 一個頻道只有一個 Webhook 網址）
        builder.Entity<LineOfficialAccountEntity>().HasIndex(x => x.ChannelId).IsUnique();
        builder.Entity<LineOfficialAccountEntity>().HasIndex(x => x.WorkspaceId);
        builder.Entity<LineOfficialAccountEntity>().Property(x => x.WebhookStatus).HasConversion<string>().HasMaxLength(20);
        builder.Entity<LineOfficialAccountEntity>().Property(x => x.Plan).HasConversion<string>().HasMaxLength(20).HasDefaultValue(LineConsole.Domain.Entities.LinePlan.Unknown).HasSentinel(LineConsole.Domain.Entities.LinePlan.Unknown);

        // 用 LINE 的選單 ID 找本地紀錄（刪除、排程都會用到）
        builder.Entity<RichMenuEntity>()
            .HasIndex(x => new { x.LineOfficialAccountId, x.LineRichMenuId });

        // 背景服務每次都要找「該開始／該結束」的排程
        builder.Entity<RichMenuScheduleEntity>()
            .HasIndex(x => new { x.Status, x.StartTime });
        builder.Entity<RichMenuScheduleEntity>()
            .HasIndex(x => x.AccountId);

        // 同一個帳號的好友唯一
        builder.Entity<LineFriendEntity>()
            .HasIndex(x => new { x.AccountId, x.LineUserId })
            .IsUnique();

        // Webhook 去重：同一個帳號的 webhookEventId 只能存一次（LINE 重送的事件靠這個擋掉）
        builder.Entity<LineWebhookEventEntity>()
            .HasIndex(x => new { x.AccountId, x.WebhookEventId })
            .IsUnique();
        // 背景服務找待處理的事件；儀表板依時間統計
        builder.Entity<LineWebhookEventEntity>()
            .HasIndex(x => new { x.Status, x.OccurredAt });
        builder.Entity<LineWebhookEventEntity>()
            .HasIndex(x => new { x.AccountId, x.OccurredAt });

        // ---------- 標籤、分眾 ----------
        builder.Entity<FriendTagEntity>().HasIndex(x => new { x.AccountId, x.Name }).IsUnique();
        builder.Entity<FriendTagLinkEntity>().HasKey(x => new { x.FriendId, x.TagId });
        builder.Entity<FriendTagLinkEntity>().HasIndex(x => x.TagId);   // 「有這個標籤的人」
        builder.Entity<FriendTagLinkEntity>().HasOne(x => x.Friend).WithMany().HasForeignKey(x => x.FriendId).OnDelete(DeleteBehavior.Cascade);
        builder.Entity<FriendTagLinkEntity>().HasOne(x => x.Tag).WithMany().HasForeignKey(x => x.TagId).OnDelete(DeleteBehavior.Cascade);

        builder.Entity<TagRuleEntity>().Property(x => x.Trigger).HasConversion<string>();
        builder.Entity<TagRuleEntity>().Property(x => x.Match).HasConversion<string>();
        builder.Entity<TagRuleEntity>().HasIndex(x => new { x.AccountId, x.Trigger });
        builder.Entity<TagRuleEntity>().HasOne(x => x.Tag).WithMany().HasForeignKey(x => x.TagId).OnDelete(DeleteBehavior.Cascade);

        builder.Entity<SegmentEntity>().HasIndex(x => x.AccountId);
        builder.Entity<SegmentMenuRuleEntity>().HasIndex(x => new { x.AccountId, x.SegmentId }).IsUnique();
        builder.Entity<SegmentMenuRuleEntity>().HasOne(x => x.Segment).WithMany().HasForeignKey(x => x.SegmentId).OnDelete(DeleteBehavior.Cascade);
        builder.Entity<SegmentMenuRuleEntity>().HasOne(x => x.RichMenu).WithMany().HasForeignKey(x => x.RichMenuId).OnDelete(DeleteBehavior.Cascade);

        // 好友目前綁的分眾選單：選單刪掉就清空（LINE 那邊也會自動解除）
        builder.Entity<LineFriendEntity>().HasOne<RichMenuEntity>().WithMany().HasForeignKey(x => x.RichMenuId).OnDelete(DeleteBehavior.SetNull);
        builder.Entity<LineFriendEntity>().HasIndex(x => new { x.AccountId, x.RichMenuId });

        // 推播
        builder.Entity<BroadcastEntity>().Property(x => x.Status).HasConversion<string>();
        builder.Entity<BroadcastEntity>().Property(x => x.Audience).HasConversion<string>();
        builder.Entity<BroadcastEntity>().HasIndex(x => new { x.AccountId, x.CreatedAt });
        builder.Entity<BroadcastEntity>().HasIndex(x => new { x.AccountId, x.Status });
        builder.Entity<BroadcastEntity>().HasOne(x => x.Segment).WithMany().HasForeignKey(x => x.SegmentId).OnDelete(DeleteBehavior.SetNull);
        builder.Entity<BroadcastBatchEntity>().HasIndex(x => new { x.BroadcastId, x.Number }).IsUnique();
        builder.Entity<BroadcastBatchEntity>().HasOne(x => x.Broadcast).WithMany().HasForeignKey(x => x.BroadcastId).OnDelete(DeleteBehavior.Cascade);
        builder.Entity<TrackedLinkEntity>().HasIndex(x => x.Code).IsUnique();
        builder.Entity<TrackedLinkEntity>().HasIndex(x => x.BroadcastId);
        builder.Entity<TrackedLinkEntity>().HasOne(x => x.Broadcast).WithMany().HasForeignKey(x => x.BroadcastId).OnDelete(DeleteBehavior.Cascade);
        builder.Entity<BroadcastEntity>().HasOne(x => x.ClickTag).WithMany().HasForeignKey(x => x.ClickTagId).OnDelete(DeleteBehavior.SetNull);
        builder.Entity<TrackedLinkClickEntity>().HasIndex(x => new { x.LinkId, x.FriendId }).IsUnique();
        builder.Entity<TrackedLinkClickEntity>().HasIndex(x => new { x.BroadcastId, x.FriendId });
        builder.Entity<TrackedLinkClickEntity>().HasIndex(x => x.FriendId);
        builder.Entity<TrackedLinkClickEntity>().HasOne(x => x.Link).WithMany().HasForeignKey(x => x.LinkId).OnDelete(DeleteBehavior.Cascade);
        builder.Entity<TrackedLinkClickEntity>().HasOne<LineFriendEntity>().WithMany().HasForeignKey(x => x.FriendId).OnDelete(DeleteBehavior.Cascade);
        builder.Entity<MessageImageEntity>().HasIndex(x => x.AccountId);

        // 自動回覆
        builder.Entity<AutoReplySettingsEntity>().HasOne<FriendTagEntity>().WithMany().HasForeignKey(x => x.AiHandoffTagId).OnDelete(DeleteBehavior.SetNull);
        builder.Entity<AutoReplyRuleEntity>().Property(x => x.Match).HasConversion<string>();
        builder.Entity<AutoReplyRuleEntity>().HasIndex(x => new { x.AccountId, x.SortOrder });
        builder.Entity<AutoReplyLogEntity>().Property(x => x.Kind).HasConversion<string>();
        builder.Entity<AutoReplyLogEntity>().Property(x => x.Status).HasConversion<string>();
        builder.Entity<AutoReplyLogEntity>().HasIndex(x => new { x.AccountId, x.CreatedAt });
        builder.Entity<AutoReplyLogEntity>().HasIndex(x => new { x.FriendId, x.CreatedAt });
        builder.Entity<AutoReplyLogEntity>().HasIndex(x => new { x.Status, x.CreatedAt });   // 背景服務找排隊中的 AI 回覆
        builder.Entity<AutoReplyLogEntity>().HasOne<LineFriendEntity>().WithMany().HasForeignKey(x => x.FriendId).OnDelete(DeleteBehavior.SetNull);
    }
}

/// <summary>寫入：轉成 UTC（Unspecified 當成 UTC，不位移）；讀出：標成 UTC</summary>
internal sealed class UtcDateTimeConverter() : ValueConverter<DateTime, DateTime>(
    v => ToUtc(v),
    v => DateTime.SpecifyKind(v, DateTimeKind.Utc))
{
    internal static DateTime ToUtc(DateTime v) => v.Kind switch
    {
        DateTimeKind.Utc => v,
        DateTimeKind.Local => v.ToUniversalTime(),
        _ => DateTime.SpecifyKind(v, DateTimeKind.Utc)
    };
}

internal sealed class NullableUtcDateTimeConverter() : ValueConverter<DateTime?, DateTime?>(
    v => v.HasValue ? UtcDateTimeConverter.ToUtc(v.Value) : v,
    v => v.HasValue ? DateTime.SpecifyKind(v.Value, DateTimeKind.Utc) : v);
