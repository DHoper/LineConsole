using System.Text.Json;
using LineConsole.Application.Audit;
using LineConsole.Application.Common.Models;
using LineConsole.Application.Friends;
using LineConsole.Application.LineOfficialAccounts.Interfaces;
using LineConsole.Application.Tags;
using LineConsole.Domain.Entities;
using LineConsole.Infrastructure.Data;
using LineConsole.Infrastructure.Data.EfEntities.Tags;
using Microsoft.EntityFrameworkCore;

namespace LineConsole.Infrastructure.Tags;

/// <summary>分眾：存一組標籤條件，隨時算出符合的好友（推播、分眾選單都用這個）</summary>
public sealed class SegmentService : ISegmentService
{
    public const int MaxSegments = 50;
    public const int SampleSize = 5;

    private readonly ApplicationDbContext _db;
    private readonly IOfficialAccountAccess _access;
    private readonly IAuditLog _audit;
    private readonly ISegmentMenuSync _sync;
    private readonly TimeProvider _time;

    public SegmentService(ApplicationDbContext db, IOfficialAccountAccess access, IAuditLog audit, ISegmentMenuSync sync, TimeProvider time)
    {
        _db = db;
        _access = access;
        _audit = audit;
        _sync = sync;
        _time = time;
    }

    private DateTime Now => _time.GetUtcNow().UtcDateTime;

    public async Task<List<SegmentView>> ListAsync(Guid accountId, CancellationToken ct = default)
    {
        await _access.RequireAsync(accountId, ct: ct);
        var segments = await _db.Segments.AsNoTracking().Where(s => s.AccountId == accountId).OrderBy(s => s.CreatedAt).ToListAsync(ct);
        var names = await SegmentFilter.TagNamesAsync(_db, accountId, ct);
        var used = await _db.SegmentMenuRules.AsNoTracking().Where(r => r.AccountId == accountId).Select(r => r.SegmentId).ToListAsync(ct);

        var views = new List<SegmentView>();
        foreach (var s in segments)
            views.Add(await ViewAsync(s, names, used.Contains(s.Id), ct));
        return views;
    }

    private async Task<SegmentView> ViewAsync(SegmentEntity s, IReadOnlyDictionary<Guid, string> names, bool used, CancellationToken ct)
    {
        var c = SegmentFilter.Deserialize(s.Conditions);
        var count = await SegmentFilter.Apply(_db, s.AccountId, c, Now).CountAsync(ct);
        return new SegmentView(s.Id, s.Name, c, SegmentFilter.Describe(c, names), count, used, s.UpdatedAt);
    }

    public async Task<SegmentView> CreateAsync(Guid accountId, SaveSegmentInput input, CancellationToken ct = default)
    {
        var membership = await _access.RequireAsync(accountId, ct: ct);
        if (await _db.Segments.CountAsync(s => s.AccountId == accountId, ct) >= MaxSegments)
            throw new AppException("SEGMENT_LIMIT", $"最多 {MaxSegments} 個分眾");
        var name = await ValidateNameAsync(accountId, input.Name, null, ct);
        var conditions = await SegmentFilter.NormalizeAsync(_db, accountId, input.Conditions, ct);

        var segment = new SegmentEntity
        {
            Id = Guid.NewGuid(), AccountId = accountId, Name = name, Conditions = SegmentFilter.Serialize(conditions), CreatedAt = Now, UpdatedAt = Now
        };
        _db.Segments.Add(segment);
        await _db.SaveChangesAsync(ct);

        var names = await SegmentFilter.TagNamesAsync(_db, accountId, ct);
        await _audit.WriteAsync(membership.WorkspaceId, AuditActions.SegmentSaved, name, SegmentFilter.Describe(conditions, names), ct);
        return await ViewAsync(segment, names, false, ct);
    }

    public async Task<SegmentView> UpdateAsync(Guid accountId, Guid segmentId, SaveSegmentInput input, CancellationToken ct = default)
    {
        var membership = await _access.RequireAsync(accountId, ct: ct);
        var segment = await FindAsync(accountId, segmentId, ct);
        segment.Name = await ValidateNameAsync(accountId, input.Name, segmentId, ct);
        var conditions = await SegmentFilter.NormalizeAsync(_db, accountId, input.Conditions, ct);
        var changed = SegmentFilter.Serialize(conditions) != segment.Conditions;
        segment.Conditions = SegmentFilter.Serialize(conditions);
        segment.UpdatedAt = Now;
        await _db.SaveChangesAsync(ct);

        var names = await SegmentFilter.TagNamesAsync(_db, accountId, ct);
        await _audit.WriteAsync(membership.WorkspaceId, AuditActions.SegmentSaved, segment.Name, SegmentFilter.Describe(conditions, names), ct);

        // 分眾選單用到這個分眾，條件改了就重新套用
        var used = await _db.SegmentMenuRules.AnyAsync(r => r.SegmentId == segmentId, ct);
        if (used && changed)
            await _sync.RequestAsync(accountId, ct);
        return await ViewAsync(segment, names, used, ct);
    }

    public async Task DeleteAsync(Guid accountId, Guid segmentId, CancellationToken ct = default)
    {
        var membership = await _access.RequireAsync(accountId, ct: ct);
        var segment = await FindAsync(accountId, segmentId, ct);
        if (await _db.SegmentMenuRules.AnyAsync(r => r.SegmentId == segmentId, ct))
            throw new AppException("SEGMENT_IN_USE", "這個分眾正用在分眾圖文選單，請先移除那條規則");
        if (await _db.Broadcasts.AnyAsync(b => b.SegmentId == segmentId
                && (b.Status == Application.Broadcasts.BroadcastStatus.Scheduled || b.Status == Application.Broadcasts.BroadcastStatus.Sending), ct))
            throw new AppException("SEGMENT_IN_USE", "有預約中的推播要發給這個分眾，請先取消那則推播");

        _db.Segments.Remove(segment);
        await _db.SaveChangesAsync(ct);
        await _audit.WriteAsync(membership.WorkspaceId, AuditActions.SegmentDeleted, segment.Name, null, ct);
    }

    public async Task<SegmentPreview> PreviewAsync(Guid accountId, SegmentConditions conditions, CancellationToken ct = default)
    {
        await _access.RequireAsync(accountId, ct: ct);
        var c = await SegmentFilter.NormalizeAsync(_db, accountId, conditions, ct);
        var q = SegmentFilter.Apply(_db, accountId, c, Now).AsNoTracking();
        var count = await q.CountAsync(ct);
        var sample = await q.OrderByDescending(f => f.FollowedAt).ThenBy(f => f.Id).Take(SampleSize).ToListAsync(ct);
        var tags = await FriendTagReader.LoadAsync(_db, sample.Select(f => f.Id).ToList(), ct);
        var names = await SegmentFilter.TagNamesAsync(_db, accountId, ct);

        return new SegmentPreview(count, SegmentFilter.Describe(c, names), sample.Select(f => new FriendItem(f.Id, f.LineUserId, f.DisplayName, f.PictureUrl,
            f.Status.ToString(), f.FollowedAt, f.BlockedAt, f.LastMessageAt, tags.GetValueOrDefault(f.Id) ?? [])).ToList());
    }

    private async Task<string> ValidateNameAsync(Guid accountId, string? name, Guid? exceptId, CancellationToken ct)
    {
        var n = (name ?? "").Trim();
        if (n.Length == 0)
            throw new AppException("SEGMENT_NAME_REQUIRED", "請輸入分眾名稱");
        if (n.Length > 50)
            throw new AppException("SEGMENT_NAME_TOO_LONG", "分眾名稱最多 50 個字");
        if (await _db.Segments.AnyAsync(s => s.AccountId == accountId && s.Name == n && s.Id != exceptId, ct))
            throw new AppException("SEGMENT_DUPLICATED", $"已經有叫「{n}」的分眾");
        return n;
    }

    private async Task<SegmentEntity> FindAsync(Guid accountId, Guid segmentId, CancellationToken ct) =>
        await _db.Segments.FirstOrDefaultAsync(s => s.Id == segmentId && s.AccountId == accountId, ct)
        ?? throw new NotFoundException("SEGMENT_NOT_FOUND", "找不到這個分眾");
}

/// <summary>
/// Webhook 事件處理時自動貼標籤：
/// follow（真的變成好友時）→「加入好友」規則；postback → 比對 data；文字訊息 → 比對關鍵字。
/// 有貼上新標籤（或有人加好友）就請分眾選單重新套用。
/// </summary>
public sealed class AutoTagger : IAutoTagger
{
    private readonly ApplicationDbContext _db;
    private readonly ISegmentMenuSync _sync;
    private readonly TimeProvider _time;

    public AutoTagger(ApplicationDbContext db, ISegmentMenuSync sync, TimeProvider time)
    {
        _db = db;
        _sync = sync;
        _time = time;
    }

    public async Task<int> ApplyAsync(LineWebhookEvent e, Guid friendId, bool followChanged, CancellationToken ct = default)
    {
        AutoTagTrigger trigger;
        string? value = null;
        switch (e.EventType)
        {
            case "follow" when followChanged:
                trigger = AutoTagTrigger.Follow;
                break;
            case "postback":
                trigger = AutoTagTrigger.Postback;
                value = Read(e.Payload, "postback", "data");
                break;
            case "message" when Read(e.Payload, "message", "type") == "text":
                trigger = AutoTagTrigger.Keyword;
                value = Read(e.Payload, "message", "text");
                break;
            default:
                return 0;
        }

        var rules = await _db.TagRules.AsNoTracking()
            .Where(r => r.AccountId == e.LineOfficialAccountId && r.Enabled && r.Trigger == trigger)
            .ToListAsync(ct);
        var tagIds = rules.Where(r => TagRuleMatcher.Matches(r.Trigger, r.Value, r.Match, value)).Select(r => r.TagId).Distinct().ToList();
        var added = await FriendTagWriter.AddAsync(_db, [friendId], tagIds, FriendTagSources.Rule, _time.GetUtcNow().UtcDateTime, ct);

        // 新好友也要套用分眾選單（例如「30 天內加入」的分眾）
        if (added > 0 || trigger == AutoTagTrigger.Follow)
            await _sync.RequestIfNeededAsync(e.LineOfficialAccountId, ct);
        return added;
    }

    private static string? Read(string payload, string obj, string prop)
    {
        try
        {
            using var doc = JsonDocument.Parse(payload);
            return doc.RootElement.TryGetProperty(obj, out var o) && o.ValueKind == JsonValueKind.Object
                   && o.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String
                ? v.GetString()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
