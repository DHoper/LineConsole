using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using LineConsole.Domain.Entities;

namespace LineConsole.Infrastructure.Data.EfEntities.Saas;

/// <summary>工作區：一個店家（付費單位）。官方帳號、成員、方案都掛在工作區底下</summary>
[Table("workspaces")]
public class WorkspaceEntity
{
    [Key, Column("id")] public Guid Id { get; set; }

    [Required, MaxLength(100), Column("name")]
    public string Name { get; set; } = string.Empty;

    [Column("created_at")] public DateTime CreatedAt { get; set; }
    [Column("updated_at")] public DateTime UpdatedAt { get; set; }

    public List<WorkspaceMemberEntity> Members { get; set; } = [];
}

/// <summary>工作區成員：誰在哪個工作區、什麼角色</summary>
[Table("workspace_members")]
public class WorkspaceMemberEntity
{
    [Key, Column("id")] public Guid Id { get; set; }
    [Column("workspace_id")] public Guid WorkspaceId { get; set; }
    [Column("user_profile_id")] public Guid UserProfileId { get; set; }

    [Column("role"), MaxLength(20)]
    public WorkspaceRole Role { get; set; }

    [Column("created_at")] public DateTime CreatedAt { get; set; }

    [ForeignKey(nameof(WorkspaceId))] public WorkspaceEntity? Workspace { get; set; }
    [ForeignKey(nameof(UserProfileId))] public UserProfileEntity? UserProfile { get; set; }
}

/// <summary>
/// 邀請：寄到 Email 的連結帶一次性的邀請碼。資料庫只存邀請碼的雜湊（SHA-256），資料外洩也拿不到可用的連結。
/// </summary>
[Table("workspace_invitations")]
public class WorkspaceInvitationEntity
{
    [Key, Column("id")] public Guid Id { get; set; }
    [Column("workspace_id")] public Guid WorkspaceId { get; set; }

    [Required, MaxLength(256), Column("email")]
    public string Email { get; set; } = string.Empty;

    [Column("role"), MaxLength(20)]
    public WorkspaceRole Role { get; set; }

    [Required, MaxLength(64), Column("token_hash")]
    public string TokenHash { get; set; } = string.Empty;

    [Column("invited_by_profile_id")] public Guid? InvitedByProfileId { get; set; }
    [Column("created_at")] public DateTime CreatedAt { get; set; }
    [Column("expires_at")] public DateTime ExpiresAt { get; set; }
    [Column("accepted_at")] public DateTime? AcceptedAt { get; set; }
    [Column("revoked_at")] public DateTime? RevokedAt { get; set; }

    [ForeignKey(nameof(WorkspaceId))] public WorkspaceEntity? Workspace { get; set; }
}

/// <summary>操作紀錄：誰、什麼時候、從哪裡、做了什麼（給店家查「是誰改的」）</summary>
[Table("audit_logs")]
public class AuditLogEntity
{
    [Key, Column("id")] public Guid Id { get; set; }
    [Column("workspace_id")] public Guid WorkspaceId { get; set; }
    [Column("actor_profile_id")] public Guid? ActorProfileId { get; set; }

    [MaxLength(256), Column("actor_email")]
    public string? ActorEmail { get; set; }

    [Required, MaxLength(64), Column("action")]
    public string Action { get; set; } = string.Empty;

    [MaxLength(200), Column("target")]
    public string? Target { get; set; }

    [MaxLength(2000), Column("detail")]
    public string? Detail { get; set; }

    [MaxLength(64), Column("ip_address")]
    public string? IpAddress { get; set; }

    [Column("created_at")] public DateTime CreatedAt { get; set; }
}

public enum BackgroundJobStatus
{
    Pending = 0,
    Running = 1,
    Succeeded = 2,
    Failed = 3
}

/// <summary>
/// 背景工作佇列（存在資料庫：重開機不會掉）。例如匯入好友、分眾綁定圖文選單、推播。
/// 失敗會等一段時間重試，超過次數標成失敗並留下原因。
/// </summary>
[Table("background_jobs")]
public class BackgroundJobEntity
{
    [Key, Column("id")] public Guid Id { get; set; }

    [Required, MaxLength(64), Column("type")]
    public string Type { get; set; } = string.Empty;

    [Required, Column("payload")]
    public string Payload { get; set; } = "{}";

    [Column("workspace_id")] public Guid? WorkspaceId { get; set; }
    [Column("account_id")] public Guid? AccountId { get; set; }

    [Column("status")] public BackgroundJobStatus Status { get; set; }
    [Column("attempts")] public int Attempts { get; set; }
    [Column("max_attempts")] public int MaxAttempts { get; set; } = 5;
    [Column("run_after")] public DateTime RunAfter { get; set; }

    /// <summary>領走工作的時間：程式當掉沒做完，過一段時間會被重新領走</summary>
    [Column("locked_at")] public DateTime? LockedAt { get; set; }

    /// <summary>進度或結果（JSON），給前端顯示</summary>
    [Column("result")] public string? Result { get; set; }

    [MaxLength(2000), Column("last_error")]
    public string? LastError { get; set; }

    [Column("created_at")] public DateTime CreatedAt { get; set; }
    [Column("completed_at")] public DateTime? CompletedAt { get; set; }
}
