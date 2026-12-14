namespace LineConsole.Application.Audit;

/// <summary>寫操作紀錄。操作者、IP 自動從目前的請求帶入</summary>
public interface IAuditLog
{
    Task WriteAsync(Guid workspaceId, string action, string? target = null, string? detail = null, CancellationToken ct = default);

    /// <summary>目前工作區的紀錄（管理員以上），新的在前面</summary>
    Task<Friends.PagedResult<AuditLogView>> ListAsync(int page, int pageSize, CancellationToken ct = default);
}

public sealed record AuditLogView(Guid Id, string Action, string ActionName, string? Target, string? Detail, string? ActorEmail, string? IpAddress, DateTime CreatedAt);

/// <summary>操作紀錄的動作代碼與中文名稱</summary>
public static class AuditActions
{
    public const string WorkspaceRenamed = "workspace.renamed";
    public const string WorkspaceDisabled = "workspace.disabled";
    public const string WorkspaceEnabled = "workspace.enabled";
    public const string MemberInvited = "member.invited";
    public const string InvitationRevoked = "member.invitation_revoked";
    public const string MemberJoined = "member.joined";
    public const string MemberRoleChanged = "member.role_changed";
    public const string MemberRemoved = "member.removed";
    public const string MemberLeft = "member.left";
    public const string AccountAdded = "account.added";
    public const string AccountRemoved = "account.removed";
    public const string WebhookConfigured = "account.webhook_configured";
    public const string AccountSetupUpdated = "account.setup_updated";
    public const string FriendsImportStarted = "friends.import_started";
    public const string TagCreated = "tag.created";
    public const string TagUpdated = "tag.updated";
    public const string TagDeleted = "tag.deleted";
    public const string TagRuleChanged = "tag.rule_changed";
    public const string FriendTagsImported = "tag.csv_imported";
    public const string SegmentSaved = "segment.saved";
    public const string SegmentDeleted = "segment.deleted";
    public const string SegmentMenuChanged = "segment_menu.changed";
    public const string BroadcastScheduled = "broadcast.scheduled";
    public const string BroadcastCancelled = "broadcast.cancelled";
    public const string BroadcastDeleted = "broadcast.deleted";
    public const string BroadcastTestSent = "broadcast.test_sent";
    public const string AutoReplyChanged = "auto_reply.changed";

    private static readonly Dictionary<string, string> Names = new()
    {
        [WorkspaceRenamed] = "修改店家名稱",
        [WorkspaceDisabled] = "LineConsole 停用了這個店家",
        [WorkspaceEnabled] = "LineConsole 恢復了這個店家",
        [MemberInvited] = "邀請成員",
        [InvitationRevoked] = "取消邀請",
        [MemberJoined] = "成員加入",
        [MemberRoleChanged] = "變更成員角色",
        [MemberRemoved] = "移除成員",
        [MemberLeft] = "成員離開",
        [AccountAdded] = "綁定官方帳號",
        [AccountRemoved] = "解除綁定官方帳號",
        [WebhookConfigured] = "設定 Webhook",
        [AccountSetupUpdated] = "更改官方帳號設定（LINE 方案、自動回應）",
        [FriendsImportStarted] = "開始匯入好友",
        [TagCreated] = "新增標籤",
        [TagUpdated] = "修改標籤",
        [TagDeleted] = "刪除標籤",
        [TagRuleChanged] = "修改自動貼標規則",
        [FriendTagsImported] = "用 CSV 匯入標籤",
        [SegmentSaved] = "儲存分眾",
        [SegmentDeleted] = "刪除分眾",
        [SegmentMenuChanged] = "修改分眾圖文選單",
        [BroadcastScheduled] = "發送或預約推播",
        [BroadcastCancelled] = "取消預約推播",
        [BroadcastDeleted] = "刪除推播",
        [BroadcastTestSent] = "測試發送推播",
        [AutoReplyChanged] = "修改自動回覆",
    };

    /// <summary>其他模組（標籤、推播…）註冊自己的動作名稱</summary>
    public static void Register(string action, string name) => Names[action] = name;

    public static string NameOf(string action) => Names.TryGetValue(action, out var n) ? n : action;
}
