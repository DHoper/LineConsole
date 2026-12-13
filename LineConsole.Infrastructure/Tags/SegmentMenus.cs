using System.Net;
using System.Text.Json;
using LineConsole.Application.Audit;
using LineConsole.Application.Common.Models;
using LineConsole.Application.Exceptions;
using LineConsole.Application.Infrastructure.Interfaces;
using LineConsole.Application.Jobs;
using LineConsole.Application.LineOfficialAccounts.Interfaces;
using LineConsole.Application.RichMenus.Interfaces;
using LineConsole.Application.Tags;
using LineConsole.Domain.Entities;
using LineConsole.Infrastructure.Data;
using LineConsole.Infrastructure.Data.EfEntities.Tags;
using Microsoft.EntityFrameworkCore;

namespace LineConsole.Infrastructure.Tags;

/// <summary>
/// 依分眾顯示不同圖文選單。
/// 規則依優先順序比對：好友符合第一條規則的分眾，就綁那條規則的選單；都不符合就解除綁定（看回預設選單）。
/// 實際綁定由背景工作 <see cref="SegmentMenuSyncJob"/> 做（每次最多 500 人，LINE 的上限）。
/// </summary>
public sealed class SegmentMenuService : ISegmentMenuService
{
    public const int MaxRules = 10;

    private readonly ApplicationDbContext _db;
    private readonly IOfficialAccountAccess _access;
    private readonly IAuditLog _audit;
    private readonly IJobQueue _jobs;
    private readonly ISegmentMenuSync _sync;
    private readonly TimeProvider _time;

    public SegmentMenuService(ApplicationDbContext db, IOfficialAccountAccess access, IAuditLog audit, IJobQueue jobs, ISegmentMenuSync sync, TimeProvider time)
    {
        _db = db;
        _access = access;
        _audit = audit;
        _jobs = jobs;
        _sync = sync;
        _time = time;
    }

    private DateTime Now => _time.GetUtcNow().UtcDateTime;

    public async Task<SegmentMenuStatus> GetAsync(Guid accountId, CancellationToken ct = default)
    {
        await _access.RequireAsync(accountId, ct: ct);
        return await StatusAsync(accountId, ct);
    }

    private async Task<SegmentMenuStatus> StatusAsync(Guid accountId, CancellationToken ct)
    {
        var rules = await (from r in _db.SegmentMenuRules.AsNoTracking()
                           join s in _db.Segments.AsNoTracking() on r.SegmentId equals s.Id
                           join m in _db.RichMenus.AsNoTracking() on r.RichMenuId equals m.Id
                           where r.AccountId == accountId
                           orderby r.Priority, r.CreatedAt
                           select new { r.Id, r.Priority, r.SegmentId, SegmentName = s.Name, s.Conditions, r.RichMenuId, m.LineRichMenuId, MenuName = m.Name })
                          .ToListAsync(ct);

        var applied = await _db.LineFriends.AsNoTracking()
            .Where(f => f.AccountId == accountId && f.Status == LineFriendStatus.Following && f.RichMenuId != null)
            .GroupBy(f => f.RichMenuId)
            .Select(g => new { MenuId = g.Key!.Value, Count = g.Count() })
            .ToDictionaryAsync(x => x.MenuId, x => x.Count, ct);

        var views = new List<SegmentMenuRuleView>();
        var order = 1;
        foreach (var r in rules)
        {
            var count = await SegmentFilter.Apply(_db, accountId, SegmentFilter.Deserialize(r.Conditions), Now).CountAsync(ct);
            views.Add(new SegmentMenuRuleView(r.Id, order++, r.SegmentId, r.SegmentName, count, r.LineRichMenuId, r.MenuName,
                applied.GetValueOrDefault(r.RichMenuId)));
        }

        var job = await _jobs.GetLatestAsync(accountId, SegmentMenuSyncJob.JobType, ct);
        return new SegmentMenuStatus(views, job, SegmentMenuSyncJob.ParseProgress(job?.Result));
    }

    public async Task<SegmentMenuRuleView> CreateRuleAsync(Guid accountId, SaveSegmentMenuRuleInput input, CancellationToken ct = default)
    {
        var membership = await _access.RequireAsync(accountId, ct: ct);

        var segment = await _db.Segments.AsNoTracking().FirstOrDefaultAsync(s => s.Id == input.SegmentId && s.AccountId == accountId, ct)
                      ?? throw new NotFoundException("SEGMENT_NOT_FOUND", "找不到這個分眾");
        var lineMenuId = input.RichMenuId?.Trim();
        var menu = string.IsNullOrEmpty(lineMenuId) ? null
            : await _db.RichMenus.AsNoTracking().FirstOrDefaultAsync(m => m.LineOfficialAccountId == accountId && m.LineRichMenuId == lineMenuId, ct);
        if (menu is null)
            throw new NotFoundException("RICHMENU_NOT_FOUND", "找不到這個圖文選單");

        var existing = await _db.SegmentMenuRules.Where(r => r.AccountId == accountId).ToListAsync(ct);
        if (existing.Any(r => r.SegmentId == segment.Id))
            throw new AppException("SEGMENT_MENU_DUPLICATED", $"「{segment.Name}」已經設定過選單，要換選單請先刪掉原本的規則");
        if (existing.Count >= MaxRules)
            throw new AppException("SEGMENT_MENU_LIMIT", $"最多設定 {MaxRules} 條分眾選單規則");

        var rule = new SegmentMenuRuleEntity
        {
            Id = Guid.NewGuid(),
            AccountId = accountId,
            SegmentId = segment.Id,
            RichMenuId = menu.Id,
            Priority = existing.Count == 0 ? 1 : existing.Max(r => r.Priority) + 1,
            CreatedAt = Now
        };
        _db.SegmentMenuRules.Add(rule);
        await _db.SaveChangesAsync(ct);

        await _audit.WriteAsync(membership.WorkspaceId, AuditActions.SegmentMenuChanged, menu.Name, $"新增：「{segment.Name}」看「{menu.Name}」", ct);
        await _sync.RequestAsync(accountId, ct);

        var status = await StatusAsync(accountId, ct);
        return status.Rules.First(r => r.Id == rule.Id);
    }

    public async Task DeleteRuleAsync(Guid accountId, Guid ruleId, CancellationToken ct = default)
    {
        var membership = await _access.RequireAsync(accountId, ct: ct);
        var rule = await _db.SegmentMenuRules.Include(r => r.Segment).Include(r => r.RichMenu)
                       .FirstOrDefaultAsync(r => r.Id == ruleId && r.AccountId == accountId, ct)
                   ?? throw new NotFoundException("SEGMENT_MENU_RULE_NOT_FOUND", "找不到這條規則");
        _db.SegmentMenuRules.Remove(rule);
        await _db.SaveChangesAsync(ct);

        await _audit.WriteAsync(membership.WorkspaceId, AuditActions.SegmentMenuChanged, rule.RichMenu?.Name,
            $"刪除：「{rule.Segment?.Name}」看「{rule.RichMenu?.Name}」", ct);
        await _sync.RequestAsync(accountId, ct);
    }

    public async Task<SegmentMenuStatus> ReorderAsync(Guid accountId, List<Guid> ruleIds, CancellationToken ct = default)
    {
        var membership = await _access.RequireAsync(accountId, ct: ct);
        var rules = await _db.SegmentMenuRules.Where(r => r.AccountId == accountId).ToListAsync(ct);
        if (ruleIds.Count != rules.Count || !rules.All(r => ruleIds.Contains(r.Id)))
            throw new AppException("SEGMENT_MENU_ORDER_INVALID", "規則清單已經變了，請重新整理頁面");

        for (var i = 0; i < ruleIds.Count; i++)
            rules.First(r => r.Id == ruleIds[i]).Priority = i + 1;
        await _db.SaveChangesAsync(ct);

        await _audit.WriteAsync(membership.WorkspaceId, AuditActions.SegmentMenuChanged, null, "調整優先順序", ct);
        await _sync.RequestAsync(accountId, ct);
        return await StatusAsync(accountId, ct);
    }

    public async Task<SegmentMenuStatus> SyncNowAsync(Guid accountId, CancellationToken ct = default)
    {
        await _access.RequireAsync(accountId, ct: ct);
        await _sync.RequestAsync(accountId, ct);
        return await StatusAsync(accountId, ct);
    }
}

/// <summary>排「重新套用分眾選單」的背景工作</summary>
public sealed class SegmentMenuSync : ISegmentMenuSync
{
    private readonly ApplicationDbContext _db;
    private readonly IJobQueue _jobs;

    public SegmentMenuSync(ApplicationDbContext db, IJobQueue jobs)
    {
        _db = db;
        _jobs = jobs;
    }

    public async Task RequestIfNeededAsync(Guid accountId, CancellationToken ct = default)
    {
        var needed = await _db.SegmentMenuRules.AnyAsync(r => r.AccountId == accountId, ct)
                     || await _db.LineFriends.AnyAsync(f => f.AccountId == accountId && f.RichMenuId != null, ct);
        if (needed)
            await RequestAsync(accountId, ct);
    }

    public Task RequestAsync(Guid accountId, CancellationToken ct = default) =>
        _jobs.EnqueueOnceAsync(SegmentMenuSyncJob.JobType, accountId, new { }, maxAttempts: 5, ct);
}

/// <summary>
/// 算出每位追蹤中的好友該看哪個選單，跟目前綁的不一樣才呼叫 LINE：
/// POST /v2/bot/richmenu/bulk/link（綁定）、/bulk/unlink（解除），每次最多 500 人。
/// 每批成功就記下來，中途失敗重試時不會重做已經完成的批次。
/// </summary>
public sealed class SegmentMenuSyncJob : IJobHandler
{
    public const string JobType = "richmenu.segments.sync";
    public const int BatchSize = 500;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly ApplicationDbContext _db;
    private readonly ILineOfficialAccountRepository _accounts;
    private readonly ILineClient _line;
    private readonly TimeProvider _time;

    public SegmentMenuSyncJob(ApplicationDbContext db, ILineOfficialAccountRepository accounts, ILineClient line, TimeProvider time)
    {
        _db = db;
        _accounts = accounts;
        _line = line;
        _time = time;
    }

    public string Type => JobType;

    public static SegmentMenuSyncProgress? ParseProgress(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try { return JsonSerializer.Deserialize<SegmentMenuSyncProgress>(json, Json); }
        catch (JsonException) { return null; }
    }

    public async Task HandleAsync(JobContext context, CancellationToken ct)
    {
        var accountId = context.AccountId ?? throw new PermanentJobException("缺少官方帳號");
        if (!await _db.LineOfficialAccounts.AnyAsync(a => a.Id == accountId, ct))
            throw new PermanentJobException("官方帳號已經解除綁定");
        var token = await _accounts.GetAccessTokenAsync(accountId, ct);
        var now = _time.GetUtcNow().UtcDateTime;

        var menus = await _db.RichMenus.AsNoTracking().Where(m => m.LineOfficialAccountId == accountId)
            .ToDictionaryAsync(m => m.Id, m => m.LineRichMenuId, ct);
        var rules = await (from r in _db.SegmentMenuRules.AsNoTracking()
                           join s in _db.Segments.AsNoTracking() on r.SegmentId equals s.Id
                           where r.AccountId == accountId
                           orderby r.Priority, r.CreatedAt
                           select new { r.RichMenuId, s.Conditions }).ToListAsync(ct);

        // 每位好友的目標選單：符合的第一條規則
        var target = new Dictionary<Guid, Guid>();
        foreach (var rule in rules.Where(r => menus.ContainsKey(r.RichMenuId)))
        {
            var ids = await SegmentFilter.Apply(_db, accountId, SegmentFilter.Deserialize(rule.Conditions), now).Select(f => f.Id).ToListAsync(ct);
            foreach (var id in ids) target.TryAdd(id, rule.RichMenuId);
        }

        var friends = await _db.LineFriends.AsNoTracking()
            .Where(f => f.AccountId == accountId && f.Status == LineFriendStatus.Following)
            .Select(f => new { f.Id, f.LineUserId, f.RichMenuId })
            .ToListAsync(ct);

        var toLink = friends
            .Where(f => target.TryGetValue(f.Id, out var m) && f.RichMenuId != m)
            .GroupBy(f => target[f.Id])
            .ToList();
        var toUnlink = friends.Where(f => f.RichMenuId is not null && !target.ContainsKey(f.Id)).ToList();
        var progress = new SegmentMenuSyncProgress(friends.Count, 0, 0, friends.Count - toLink.Sum(g => g.Count()) - toUnlink.Count, false);
        await context.ReportAsync(progress);

        foreach (var group in toLink)
        {
            foreach (var batch in group.Chunk(BatchSize))
            {
                await CallLineAsync("/v2/bot/richmenu/bulk/link", token,
                    new { richMenuId = menus[group.Key], userIds = batch.Select(f => f.LineUserId).ToArray() }, ct);
                var ids = batch.Select(f => f.Id).ToList();
                var menuId = group.Key;
                await _db.LineFriends.Where(f => ids.Contains(f.Id)).ExecuteUpdateAsync(s => s.SetProperty(f => f.RichMenuId, menuId), ct);
                progress = progress with { Linked = progress.Linked + batch.Length };
                await context.ReportAsync(progress);
            }
        }

        foreach (var batch in toUnlink.Chunk(BatchSize))
        {
            await CallLineAsync("/v2/bot/richmenu/bulk/unlink", token, new { userIds = batch.Select(f => f.LineUserId).ToArray() }, ct);
            var ids = batch.Select(f => f.Id).ToList();
            await _db.LineFriends.Where(f => ids.Contains(f.Id)).ExecuteUpdateAsync(s => s.SetProperty(f => f.RichMenuId, (Guid?)null), ct);
            progress = progress with { Unlinked = progress.Unlinked + batch.Length };
            await context.ReportAsync(progress);
        }

        await context.ReportAsync(progress with { Done = true });
    }

    private async Task CallLineAsync(string endpoint, string token, object body, CancellationToken ct)
    {
        try
        {
            await _line.SendAsync(HttpMethod.Post, endpoint, token, body, ct: ct);
        }
        catch (LineApiException ex) when (ex.StatusCode == HttpStatusCode.Unauthorized)
        {
            throw new PermanentJobException("LINE 拒絕了這個 Access Token，請重新綁定官方帳號");
        }
        catch (LineApiException ex) when (ex.StatusCode == HttpStatusCode.BadRequest)
        {
            // 通常是選單在 LINE 上被刪掉了
            throw new PermanentJobException($"LINE 不接受這次綁定：{ex.ParsedMessage ?? ex.Message}。請確認圖文選單還在，再按「重新套用」");
        }
    }
}

/// <summary>刪除圖文選單前檢查：被分眾選單規則用到的不能刪</summary>
public sealed class RichMenuUsage : IRichMenuUsage
{
    private readonly ApplicationDbContext _db;

    public RichMenuUsage(ApplicationDbContext db) => _db = db;

    public async Task<string?> FindUsageAsync(Guid accountId, string lineRichMenuId, CancellationToken ct = default)
    {
        var segments = await (from r in _db.SegmentMenuRules.AsNoTracking()
                              join m in _db.RichMenus.AsNoTracking() on r.RichMenuId equals m.Id
                              join s in _db.Segments.AsNoTracking() on r.SegmentId equals s.Id
                              where r.AccountId == accountId && m.LineRichMenuId == lineRichMenuId
                              select s.Name).ToListAsync(ct);
        return segments.Count == 0 ? null
            : $"這個選單正用在分眾圖文選單（{string.Join("、", segments.Select(n => $"「{n}」"))}），請先到「分眾」頁移除那條規則";
    }
}
