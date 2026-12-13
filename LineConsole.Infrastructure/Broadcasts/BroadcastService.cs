using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using LineConsole.Application.Audit;
using LineConsole.Application.Broadcasts;
using LineConsole.Application.Common.Interfaces;
using LineConsole.Application.Common.Models;
using LineConsole.Application.Exceptions;
using LineConsole.Application.Friends;
using LineConsole.Application.Infrastructure.Interfaces;
using LineConsole.Application.Jobs;
using LineConsole.Application.LineOfficialAccounts.Interfaces;
using LineConsole.Domain.Entities;
using LineConsole.Infrastructure.Data;
using LineConsole.Infrastructure.Data.EfEntities.Broadcasts;
using LineConsole.Infrastructure.Media;
using LineConsole.Infrastructure.Tags;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace LineConsole.Infrastructure.Broadcasts;

/// <summary>
/// 推播：草稿、預約、立即發送、測試發送、剩餘則數、圖片上傳。
/// 真正的發送在背景工作 <see cref="BroadcastSendJob"/>：這裡只負責檢查、排進佇列。成員以上都可以操作（日常工作）。
/// </summary>
public sealed class BroadcastService : IBroadcastService
{
    public const int MaxImageBytes = 1024 * 1024;
    public const int MaxImagesPerAccount = 1000;
    public const int MaxTestRecipients = 10;
    public const int MaxNameLength = 100;
    public static readonly TimeSpan MaxScheduleAhead = TimeSpan.FromDays(90);

    private readonly ApplicationDbContext _db;
    private readonly IOfficialAccountAccess _access;
    private readonly ILineClient _line;
    private readonly IJobQueue _jobs;
    private readonly IAuditLog _audit;
    private readonly IPublicUrl _url;
    private readonly IMediaStore _media;
    private readonly TimeProvider _time;
    private readonly TimeZoneInfo _zone;
    private readonly ILogger<BroadcastService> _logger;

    public BroadcastService(ApplicationDbContext db, IOfficialAccountAccess access, ILineClient line, IJobQueue jobs, IAuditLog audit,
        IPublicUrl url, IMediaStore media, TimeProvider time, ReportingTimeZone zone, ILogger<BroadcastService> logger)
    {
        _db = db;
        _access = access;
        _line = line;
        _jobs = jobs;
        _audit = audit;
        _url = url;
        _media = media;
        _time = time;
        _zone = zone.Zone;
        _logger = logger;
    }

    private DateTime Now => _time.GetUtcNow().UtcDateTime;

    // ---------- 查詢 ----------

    public async Task<PagedResult<BroadcastView>> ListAsync(Guid accountId, int page, int pageSize, CancellationToken ct = default)
    {
        await _access.RequireAsync(accountId, ct: ct);
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 50);
        var query = _db.Broadcasts.AsNoTracking().Where(b => b.AccountId == accountId);
        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(b => b.CreatedAt).ThenBy(b => b.Id)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        return new PagedResult<BroadcastView>(await ViewsAsync(items, ct), total, page, pageSize);
    }

    public async Task<BroadcastDetail> GetAsync(Guid accountId, Guid broadcastId, CancellationToken ct = default)
    {
        await _access.RequireAsync(accountId, ct: ct);
        var b = await FindAsync(accountId, broadcastId, ct);
        var links = await _db.TrackedLinks.AsNoTracking().Where(l => l.BroadcastId == broadcastId)
            .OrderByDescending(l => l.Clicks).ThenBy(l => l.CreatedAt).ToListAsync(ct);
        var clickers = await _db.TrackedLinkClicks.AsNoTracking().Where(c => c.BroadcastId == broadcastId)
            .GroupBy(c => c.LinkId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        var batches = await _db.BroadcastBatches.AsNoTracking().Where(x => x.BroadcastId == broadcastId)
            .GroupBy(x => x.Status).Select(g => new { Status = g.Key, Count = g.Count() }).ToListAsync(ct);
        return new BroadcastDetail(
            (await ViewsAsync([b], ct))[0],
            links.Select(l => new TrackedLinkView(l.Url, ShortUrl(l.Code), l.Clicks, l.LastClickedAt, clickers.GetValueOrDefault(l.Id))).ToList(),
            batches.Sum(x => x.Count),
            batches.Where(x => x.Status != BroadcastBatchStatus.Pending).Sum(x => x.Count));
    }

    // ---------- 草稿 ----------

    public async Task<BroadcastView> CreateAsync(Guid accountId, SaveBroadcastInput input, CancellationToken ct = default)
    {
        var membership = await _access.RequireAsync(accountId, ct: ct);
        var entity = new BroadcastEntity
        {
            Id = Guid.NewGuid(),
            AccountId = accountId,
            Status = BroadcastStatus.Draft,
            CreatedBy = membership.UserProfileId,
            CreatedAt = Now
        };
        await ApplyAsync(entity, input, ct);
        _db.Broadcasts.Add(entity);
        await _db.SaveChangesAsync(ct);
        return (await ViewsAsync([entity], ct))[0];
    }

    public async Task<BroadcastView> UpdateAsync(Guid accountId, Guid broadcastId, SaveBroadcastInput input, CancellationToken ct = default)
    {
        await _access.RequireAsync(accountId, ct: ct);
        var entity = await FindAsync(accountId, broadcastId, ct, tracked: true);
        if (entity.Status != BroadcastStatus.Draft)
            throw new AppException("BROADCAST_NOT_DRAFT", entity.Status == BroadcastStatus.Scheduled
                ? "已經預約了，要修改請先「取消預約」"
                : "已經發出的推播不能修改；要再發一次請用「複製」");
        await ApplyAsync(entity, input, ct);
        await _db.SaveChangesAsync(ct);
        return (await ViewsAsync([entity], ct))[0];
    }

    public async Task DeleteAsync(Guid accountId, Guid broadcastId, CancellationToken ct = default)
    {
        var membership = await _access.RequireAsync(accountId, ct: ct);
        var entity = await FindAsync(accountId, broadcastId, ct, tracked: true);
        if (entity.Status is BroadcastStatus.Scheduled or BroadcastStatus.Sending)
            throw new AppException("BROADCAST_ACTIVE", entity.Status == BroadcastStatus.Scheduled ? "已經預約了，請先「取消預約」再刪除" : "正在發送，不能刪除");
        _db.Broadcasts.Remove(entity);
        await _db.SaveChangesAsync(ct);
        if (entity.Status != BroadcastStatus.Draft)
            await _audit.WriteAsync(membership.WorkspaceId, AuditActions.BroadcastDeleted, entity.Name, null, ct);
    }

    public async Task<BroadcastView> DuplicateAsync(Guid accountId, Guid broadcastId, CancellationToken ct = default)
    {
        var membership = await _access.RequireAsync(accountId, ct: ct);
        var source = await FindAsync(accountId, broadcastId, ct);
        var name = source.Name + "（複製）";
        var copy = new BroadcastEntity
        {
            Id = Guid.NewGuid(),
            AccountId = accountId,
            Name = name.Length > MaxNameLength ? name[..MaxNameLength] : name,
            Status = BroadcastStatus.Draft,
            Audience = source.Audience,
            SegmentId = source.SegmentId,
            SegmentName = source.SegmentId is null ? null : source.SegmentName,
            Messages = source.Messages,
            TrackClicks = source.TrackClicks,
            ClickTagId = source.ClickTagId,
            CreatedBy = membership.UserProfileId,
            CreatedAt = Now,
            UpdatedAt = Now
        };
        _db.Broadcasts.Add(copy);
        await _db.SaveChangesAsync(ct);
        return (await ViewsAsync([copy], ct))[0];
    }

    private async Task ApplyAsync(BroadcastEntity entity, SaveBroadcastInput input, CancellationToken ct)
    {
        var name = (input.Name ?? "").Trim();
        if (name.Length > MaxNameLength)
            throw new AppException("BROADCAST_NAME_TOO_LONG", $"名稱最多 {MaxNameLength} 字");
        var messages = LineMessages.Normalize(input.Messages, draft: true);
        await EnsureImagesAsync(entity.AccountId, messages, ct);

        entity.Name = name.Length == 0 ? "未命名推播" : name;
        entity.Audience = input.Audience;
        entity.SegmentId = null;
        entity.SegmentName = null;
        if (input.Audience == BroadcastAudience.Segment && input.SegmentId is { } segmentId)
        {
            var segment = await _db.Segments.AsNoTracking().FirstOrDefaultAsync(s => s.Id == segmentId && s.AccountId == entity.AccountId, ct)
                          ?? throw new AppException("SEGMENT_NOT_FOUND", "找不到這個分眾，請重新選擇");
            entity.SegmentId = segment.Id;
            entity.SegmentName = segment.Name;
        }
        entity.Messages = JsonSerializer.Serialize(messages, LineMessages.Json);
        entity.TrackClicks = input.TrackClicks;
        entity.ClickTagId = null;
        if (input.ClickTagId is { } tagId)
        {
            if (!input.TrackClicks)
                throw new AppException("CLICK_TAG_NEEDS_TRACKING", "要知道誰點了連結，請打開「追蹤點擊」");
            if (!await _db.FriendTags.AnyAsync(t => t.Id == tagId && t.AccountId == entity.AccountId, ct))
                throw new AppException("TAG_NOT_FOUND", "找不到這個標籤，請重新選擇");
            entity.ClickTagId = tagId;
        }
        entity.UpdatedAt = Now;
    }

    // ---------- 發送 ----------

    public async Task<BroadcastView> ScheduleAsync(Guid accountId, Guid broadcastId, ScheduleBroadcastInput input, CancellationToken ct = default)
    {
        var membership = await _access.RequireAsync(accountId, ct: ct);
        var entity = await FindAsync(accountId, broadcastId, ct, tracked: true);
        if (entity.Status != BroadcastStatus.Draft)
            throw new AppException("BROADCAST_NOT_DRAFT", "只有草稿可以發送；要再發一次請用「複製」");

        var messages = LineMessages.Normalize(Read(entity.Messages));
        await EnsureImagesAsync(accountId, messages, ct);
        if (entity.Audience == BroadcastAudience.Segment)
        {
            var segment = entity.SegmentId is null ? null
                : await _db.Segments.AsNoTracking().FirstOrDefaultAsync(s => s.Id == entity.SegmentId && s.AccountId == accountId, ct);
            if (segment is null)
                throw new AppException("SEGMENT_NOT_FOUND", "請選擇要發給哪個分眾");
            entity.SegmentName = segment.Name;
        }

        var now = Now;
        var at = input.ScheduledAt is { } requested ? ToUtc(requested) : now;
        if (input.ScheduledAt is not null)
        {
            if (at <= now)
                throw new AppException("SCHEDULE_IN_PAST", "預約時間要在現在之後");
            if (at > now + MaxScheduleAhead)
                throw new AppException("SCHEDULE_TOO_FAR", $"最多只能預約 {MaxScheduleAhead.TotalDays:0} 天內");
        }

        // 先請 LINE 檢查格式（網址、字數…），不要等到發送時才失敗
        var token = await _access.GetAccessTokenAsync(accountId, ct);
        await ValidateWithLineAsync(token, LineMessages.Build(messages, ImageUrl, url => url), entity.Audience, ct);

        entity.Status = BroadcastStatus.Scheduled;
        entity.ScheduledAt = at;
        entity.ScheduleToken = Guid.NewGuid();
        entity.LastError = null;
        entity.UpdatedAt = now;
        await _db.SaveChangesAsync(ct);

        await _jobs.EnqueueAsync(BroadcastSendJob.JobType, new BroadcastSendJob.Payload(entity.Id, entity.ScheduleToken.Value),
            membership.WorkspaceId, accountId, runAfter: at, maxAttempts: BroadcastSendJob.MaxAttempts, ct: ct);

        var when = input.ScheduledAt is null ? "立即發送" : "預約 " + TimeZoneInfo.ConvertTimeFromUtc(at, _zone).ToString("yyyy-MM-dd HH:mm");
        var audience = entity.Audience == BroadcastAudience.All ? "全部好友" : $"分眾「{entity.SegmentName}」";
        await _audit.WriteAsync(membership.WorkspaceId, AuditActions.BroadcastScheduled, entity.Name, $"{when}，發給{audience}", ct);
        return (await ViewsAsync([entity], ct))[0];
    }

    public async Task<BroadcastView> CancelAsync(Guid accountId, Guid broadcastId, CancellationToken ct = default)
    {
        var membership = await _access.RequireAsync(accountId, ct: ct);
        var entity = await FindAsync(accountId, broadcastId, ct, tracked: true);
        if (entity.Status != BroadcastStatus.Scheduled)
            throw new AppException("BROADCAST_NOT_SCHEDULED", entity.Status == BroadcastStatus.Sending ? "已經開始發送，不能取消" : "這則推播沒有在預約中");

        // 條件更新：背景工作剛好同時開始發送的話，只有一邊會成功
        var token = entity.ScheduleToken;
        var changed = await _db.Broadcasts
            .Where(b => b.Id == broadcastId && b.Status == BroadcastStatus.Scheduled && b.ScheduleToken == token)
            .ExecuteUpdateAsync(s => s.SetProperty(b => b.Status, BroadcastStatus.Draft)
                .SetProperty(b => b.ScheduleToken, (Guid?)null)
                .SetProperty(b => b.ScheduledAt, (DateTime?)null)
                .SetProperty(b => b.UpdatedAt, Now), ct);
        if (changed == 0)
            throw new AppException("BROADCAST_NOT_SCHEDULED", "已經開始發送，不能取消");

        await _audit.WriteAsync(membership.WorkspaceId, AuditActions.BroadcastCancelled, entity.Name, null, ct);
        return (await ViewsAsync([await FindAsync(accountId, broadcastId, ct)], ct))[0];
    }

    public async Task<AudienceEstimate> EstimateAsync(Guid accountId, EstimateAudienceInput input, CancellationToken ct = default)
    {
        await _access.RequireAsync(accountId, ct: ct);
        if (input.Audience == BroadcastAudience.All)
        {
            var following = await _db.LineFriends.CountAsync(f => f.AccountId == accountId && f.Status == LineFriendStatus.Following, ct);
            return new AudienceEstimate(following, true, "全部好友");
        }

        var segment = input.SegmentId is null ? null
            : await _db.Segments.AsNoTracking().FirstOrDefaultAsync(s => s.Id == input.SegmentId && s.AccountId == accountId, ct);
        if (segment is null)
            return new AudienceEstimate(0, false, "還沒選分眾");
        var conditions = SegmentFilter.Deserialize(segment.Conditions);
        var count = await SegmentFilter.Apply(_db, accountId, conditions, Now).CountAsync(ct);
        var names = await SegmentFilter.TagNamesAsync(_db, accountId, ct);
        return new AudienceEstimate(count, false, $"{segment.Name}：{SegmentFilter.Describe(conditions, names)}");
    }

    public async Task<MessageQuotaView> QuotaAsync(Guid accountId, CancellationToken ct = default)
    {
        var token = await _access.GetAccessTokenAsync(accountId, ct);
        try
        {
            var quota = (await _line.SendAsync(HttpMethod.Get, "/v2/bot/message/quota", token, ct: ct)).ReadJson<QuotaResponse>();
            var used = (await _line.SendAsync(HttpMethod.Get, "/v2/bot/message/quota/consumption", token, ct: ct)).ReadJson<ConsumptionResponse>()?.TotalUsage ?? 0;
            if (quota?.Type == "limited")
                return new MessageQuotaView(true, quota.Value, used, Math.Max(0, quota.Value - used));
            return new MessageQuotaView(true, null, used, null);
        }
        catch (Exception ex) when (ex is LineApiException or HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "查詢官方帳號 {AccountId} 的訊息則數失敗", accountId);
            return new MessageQuotaView(false, null, 0, null);
        }
    }

    public async Task<TestSendResult> TestSendAsync(Guid accountId, TestSendInput input, CancellationToken ct = default)
    {
        var membership = await _access.RequireAsync(accountId, ct: ct);
        var messages = LineMessages.Normalize(input.Messages);
        await EnsureImagesAsync(accountId, messages, ct);
        var ids = (input.FriendIds ?? []).Distinct().ToList();
        if (ids.Count == 0)
            throw new AppException("TEST_NO_RECIPIENT", "請選擇要收測試訊息的好友");
        if (ids.Count > MaxTestRecipients)
            throw new AppException("TEST_TOO_MANY", $"測試發送最多 {MaxTestRecipients} 位");
        var users = await _db.LineFriends.AsNoTracking()
            .Where(f => f.AccountId == accountId && ids.Contains(f.Id) && f.Status == LineFriendStatus.Following)
            .Select(f => f.LineUserId).ToListAsync(ct);
        if (users.Count != ids.Count)
            throw new AppException("TEST_RECIPIENT_INVALID", "有好友已經封鎖或不在名單上，請重新選擇");

        var token = await _access.GetAccessTokenAsync(accountId, ct);
        var payload = LineMessages.Build(messages, ImageUrl, url => url);
        try
        {
            await _line.SendAsync(HttpMethod.Post, "/v2/bot/message/multicast", token, new { to = users, messages = payload },
                new Dictionary<string, string> { ["X-Line-Retry-Key"] = Guid.NewGuid().ToString() }, ct: ct);
        }
        catch (LineApiException ex)
        {
            throw ex.StatusCode switch
            {
                HttpStatusCode.BadRequest => new AppException("MESSAGE_INVALID", "LINE 不接受這則訊息：" + LineErrorText.Of(ex)),
                HttpStatusCode.Unauthorized => new AppException("LINE_TOKEN_INVALID", LineErrorText.TokenRejected),
                HttpStatusCode.TooManyRequests when LineErrorText.IsMonthlyLimit(ex) =>
                    new AppException("QUOTA_EXHAUSTED", "本月 LINE 的訊息則數已經用完，測試訊息也發不出去"),
                _ => new AppException("LINE_UNAVAILABLE", "LINE 暫時無法發送，請稍後再試")
            };
        }

        await _audit.WriteAsync(membership.WorkspaceId, AuditActions.BroadcastTestSent, Truncate(LineMessages.Preview(messages), 50),
            $"發給 {users.Count} 位", ct);
        return new TestSendResult(users.Count);
    }

    // ---------- 圖片 ----------

    public async Task<MessageImageView> UploadImageAsync(Guid accountId, Stream content, CancellationToken ct = default)
    {
        await _access.RequireAsync(accountId, ct: ct);
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await content.ReadAsync(chunk, ct)) > 0)
        {
            buffer.Write(chunk, 0, read);
            if (buffer.Length > MaxImageBytes)
                throw new AppException("IMAGE_TOO_LARGE", "圖片最大 1 MB，請先縮小");
        }
        var bytes = buffer.ToArray();
        var type = DetectImageType(bytes) ?? throw new AppException("IMAGE_TYPE", "只支援 JPG、PNG 圖片");
        if (await _db.MessageImages.CountAsync(i => i.AccountId == accountId, ct) >= MaxImagesPerAccount)
            throw new AppException("IMAGE_LIMIT", $"每個官方帳號最多 {MaxImagesPerAccount} 張推播圖片");

        // 先存檔案再記一筆：反過來的話，檔案存失敗會留下一筆找不到圖的紀錄
        var image = new MessageImageEntity { Id = Guid.NewGuid(), AccountId = accountId, ContentType = type, Size = bytes.Length, CreatedAt = Now };
        await _media.SaveAsync(image.Id, bytes, type, ct);
        _db.MessageImages.Add(image);
        await _db.SaveChangesAsync(ct);
        return new MessageImageView(image.Id, ImageUrl(image.Id), image.Size);
    }

    public static string? DetectImageType(byte[] b) =>
        b.Length > 8 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF ? "image/jpeg"
        : b.Length > 8 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47 && b[4] == 0x0D && b[5] == 0x0A && b[6] == 0x1A && b[7] == 0x0A ? "image/png"
        : null;

    // ---------- 共用 ----------

    private string ImageUrl(Guid id) => $"{_url.BaseUrl}/media/{id}";
    private string ShortUrl(string code) => $"{_url.BaseUrl}/r/{code}";

    private async Task ValidateWithLineAsync(string token, JsonArray messages, BroadcastAudience audience, CancellationToken ct)
    {
        var endpoint = audience == BroadcastAudience.All ? "/v2/bot/message/validate/broadcast" : "/v2/bot/message/validate/multicast";
        try
        {
            await _line.SendAsync(HttpMethod.Post, endpoint, token, new { messages }, ct: ct);
        }
        catch (LineApiException ex) when (ex.StatusCode == HttpStatusCode.BadRequest)
        {
            throw new AppException("MESSAGE_INVALID", "LINE 不接受這則訊息：" + LineErrorText.Of(ex));
        }
        catch (LineApiException ex) when (ex.StatusCode == HttpStatusCode.Unauthorized)
        {
            throw new AppException("LINE_TOKEN_INVALID", LineErrorText.TokenRejected);
        }
        catch (Exception ex) when (ex is LineApiException or HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            // LINE 暫時連不上：先排進去，發送時還會再檢查一次
            _logger.LogWarning(ex, "LINE 訊息格式檢查失敗，略過");
        }
    }

    private async Task EnsureImagesAsync(Guid accountId, List<MessageItem> messages, CancellationToken ct)
    {
        var ids = LineMessages.ImageIds(messages).ToList();
        if (ids.Count == 0) return;
        var found = await _db.MessageImages.AsNoTracking().CountAsync(i => i.AccountId == accountId && ids.Contains(i.Id), ct);
        if (found != ids.Count)
            throw new AppException("IMAGE_NOT_FOUND", "有圖片找不到了，請重新上傳");
    }

    private async Task<BroadcastEntity> FindAsync(Guid accountId, Guid broadcastId, CancellationToken ct, bool tracked = false)
    {
        var query = tracked ? _db.Broadcasts : _db.Broadcasts.AsNoTracking();
        return await query.FirstOrDefaultAsync(b => b.Id == broadcastId && b.AccountId == accountId, ct)
               ?? throw new NotFoundException("BROADCAST_NOT_FOUND", "找不到這則推播");
    }

    private async Task<List<BroadcastView>> ViewsAsync(List<BroadcastEntity> items, CancellationToken ct)
    {
        var ids = items.Select(b => b.Id).ToList();
        var clicks = await _db.TrackedLinks.AsNoTracking().Where(l => ids.Contains(l.BroadcastId))
            .GroupBy(l => l.BroadcastId).Select(g => new { Id = g.Key, Clicks = g.Sum(l => l.Clicks) })
            .ToDictionaryAsync(x => x.Id, x => x.Clicks, ct);
        var clickers = await _db.TrackedLinkClicks.AsNoTracking().Where(c => ids.Contains(c.BroadcastId))
            .GroupBy(c => c.BroadcastId).Select(g => new { Id = g.Key, Count = g.Select(c => c.FriendId).Distinct().Count() })
            .ToDictionaryAsync(x => x.Id, x => x.Count, ct);
        var tagIds = items.Where(b => b.ClickTagId is not null).Select(b => b.ClickTagId!.Value).Distinct().ToList();
        var tags = await _db.FriendTags.AsNoTracking().Where(t => tagIds.Contains(t.Id))
            .ToDictionaryAsync(t => t.Id, t => new TagChip(t.Id, t.Name, t.Color), ct);
        var profileIds = items.Where(b => b.CreatedBy is not null).Select(b => b.CreatedBy!.Value).Distinct().ToList();
        var names = await _db.UserProfiles.AsNoTracking().Where(p => profileIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => p.DisplayName, ct);
        return items.Select(b => new BroadcastView(
            b.Id, b.Name, b.Status, b.Audience, b.SegmentId, b.SegmentName, Read(b.Messages), b.TrackClicks,
            b.ScheduledAt, b.StartedAt, b.CompletedAt, b.RecipientCount, b.SentCount, b.FailedCount, b.LastError,
            clicks.GetValueOrDefault(b.Id), b.CreatedBy is { } p ? names.GetValueOrDefault(p) : null, b.CreatedAt, b.UpdatedAt,
            b.ClickTagId is { } t ? tags.GetValueOrDefault(t) : null, clickers.GetValueOrDefault(b.Id))).ToList();
    }

    public static List<MessageItem> Read(string json)
    {
        try { return JsonSerializer.Deserialize<List<MessageItem>>(json, LineMessages.Json) ?? []; }
        catch (JsonException) { return []; }
    }

    private static DateTime ToUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
    };

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max] + "…";

    private sealed record QuotaResponse(string? Type, int Value);
    private sealed record ConsumptionResponse(int TotalUsage);
}

/// <summary>把 LINE 的錯誤翻成店家看得懂的話</summary>
public static class LineErrorText
{
    public const string TokenRejected = "LINE 拒絕了這個官方帳號的 Access Token，請到「官方帳號」重新綁定";

    /// <summary>LINE 的「本月則數用完」：429 加上 monthly limit 的訊息（一般的太頻繁也是 429，要分開）</summary>
    public static bool IsMonthlyLimit(LineApiException ex) =>
        ex.StatusCode == HttpStatusCode.TooManyRequests
        && (ex.ParsedMessage ?? ex.ResponseContent).Contains("monthly limit", StringComparison.OrdinalIgnoreCase);

    /// <summary>LINE 回的 message，加上第一個 details（哪個欄位錯了）</summary>
    public static string Of(LineApiException ex)
    {
        var text = ex.ParsedMessage ?? "格式不正確";
        try
        {
            using var doc = JsonDocument.Parse(ex.ResponseContent);
            if (doc.RootElement.TryGetProperty("details", out var details) && details.ValueKind == JsonValueKind.Array && details.GetArrayLength() > 0)
            {
                var d = details[0];
                var message = d.TryGetProperty("message", out var m) ? m.GetString() : null;
                var property = d.TryGetProperty("property", out var p) ? p.GetString() : null;
                if (message is not null)
                    text += $"（{(property is null ? "" : property + "：")}{message}）";
            }
        }
        catch (JsonException)
        {
        }
        return text.Length > 300 ? text[..300] : text;
    }
}
