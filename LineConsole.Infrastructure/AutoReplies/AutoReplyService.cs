using System.Text.Json;
using LineConsole.Application.Audit;
using LineConsole.Application.AutoReplies;
using LineConsole.Application.Broadcasts;
using LineConsole.Application.Common.Models;
using LineConsole.Application.Friends;
using LineConsole.Application.LineOfficialAccounts.Interfaces;
using LineConsole.Domain.Entities;
using LineConsole.Infrastructure.AutoReplies.Ai;
using LineConsole.Infrastructure.Broadcasts;
using LineConsole.Infrastructure.Data;
using LineConsole.Infrastructure.Data.EfEntities.AutoReplies;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace LineConsole.Infrastructure.AutoReplies;

/// <summary>AI 回覆次數：每個工作區每月有上限（台灣時間的月初重算）</summary>
public sealed class AiQuota
{
    private readonly ApplicationDbContext _db;
    private readonly IAiResponder _ai;
    private readonly AiOptions _options;
    private readonly TimeProvider _time;
    private readonly TimeZoneInfo _zone;

    public AiQuota(ApplicationDbContext db, IAiResponder ai, AiOptions options, TimeProvider time, ReportingTimeZone zone)
    {
        _db = db;
        _ai = ai;
        _options = options;
        _time = time;
        _zone = zone.Zone;
    }

    public async Task<AiUsageView> GetAsync(Guid workspaceId, CancellationToken ct = default) =>
        new(_ai.IsAvailable, _ai.UnavailableReason, await UsedAsync(workspaceId, ct), _options.MonthlyLimit, _options.ProviderLabel);

    public async Task<bool> HasRoomAsync(Guid workspaceId, CancellationToken ct = default) =>
        await UsedAsync(workspaceId, ct) < _options.MonthlyLimit;

    /// <summary>
    /// 這個月用了幾次：真的問過 AI 的（有用到 token）、成功的、還在排隊或正在想的都算（避免同時湧進很多訊息時超用）
    /// </summary>
    private async Task<int> UsedAsync(Guid workspaceId, CancellationToken ct)
    {
        var local = TimeZoneInfo.ConvertTimeFromUtc(_time.GetUtcNow().UtcDateTime, _zone);
        var monthStart = TimeZoneInfo.ConvertTimeToUtc(new DateTime(local.Year, local.Month, 1), _zone);
        var accounts = _db.LineOfficialAccounts.Where(a => a.WorkspaceId == workspaceId).Select(a => a.Id);
        return await _db.AutoReplyLogs.AsNoTracking()
            .Where(l => accounts.Contains(l.AccountId) && l.CreatedAt >= monthStart
                        && (l.Kind == AutoReplyKind.Ai || l.Kind == AutoReplyKind.AiTest)
                        && (l.Status == AutoReplyStatus.Pending || l.Status == AutoReplyStatus.Running || l.Status == AutoReplyStatus.Sent || l.InputTokens > 0))
            .CountAsync(ct);
    }
}

/// <summary>
/// 後台的自動回覆設定：歡迎訊息、關鍵字回覆、營業時間外回覆、AI 客服、回覆紀錄。
/// 成員以上都可以改（日常工作）；改了寫操作紀錄。
/// </summary>
public sealed class AutoReplyService : IAutoReplyService
{
    public const int MaxRules = 100;
    public const int MaxRuleNameLength = 50;
    public const int MaxTagsPerRule = 5;
    public const int MaxKnowledgeLength = 8000;
    public const int MaxQuestionLength = 500;

    private readonly ApplicationDbContext _db;
    private readonly IOfficialAccountAccess _access;
    private readonly IAuditLog _audit;
    private readonly IAiResponder _ai;
    private readonly AiQuota _quota;
    private readonly TimeProvider _time;
    private readonly TimeZoneInfo _zone;
    private readonly ILogger<AutoReplyService> _logger;

    public AutoReplyService(ApplicationDbContext db, IOfficialAccountAccess access, IAuditLog audit, IAiResponder ai, AiQuota quota,
        TimeProvider time, ReportingTimeZone zone, ILogger<AutoReplyService> logger)
    {
        _db = db;
        _access = access;
        _audit = audit;
        _ai = ai;
        _quota = quota;
        _time = time;
        _zone = zone.Zone;
        _logger = logger;
    }

    private DateTime Now => _time.GetUtcNow().UtcDateTime;

    // ---------- 設定 ----------

    public async Task<AutoReplySettingsView> GetSettingsAsync(Guid accountId, CancellationToken ct = default)
    {
        var membership = await _access.RequireAsync(accountId, ct: ct);
        var s = await _db.AutoReplySettings.AsNoTracking().FirstOrDefaultAsync(x => x.AccountId == accountId, ct);
        return await ViewAsync(s ?? NewSettings(accountId), membership.WorkspaceId, s is null, ct);
    }

    public async Task<AutoReplySettingsView> SaveWelcomeAsync(Guid accountId, SaveWelcomeInput input, CancellationToken ct = default)
    {
        var membership = await _access.RequireAsync(accountId, ct: ct);
        var messages = LineMessages.Normalize(input.Messages, draft: !input.Enabled);
        await EnsureImagesAsync(accountId, messages, ct);

        var s = await LoadForUpdateAsync(accountId, ct);
        s.WelcomeEnabled = input.Enabled;
        s.WelcomeMessages = JsonSerializer.Serialize(messages, LineMessages.Json);
        return await SaveAsync(s, membership, $"歡迎訊息：{(input.Enabled ? "開啟" : "關閉")}", ct);
    }

    public async Task<AutoReplySettingsView> SaveAwayAsync(Guid accountId, SaveAwayInput input, CancellationToken ct = default)
    {
        var membership = await _access.RequireAsync(accountId, ct: ct);
        var messages = LineMessages.Normalize(input.Messages, draft: !input.Enabled);
        await EnsureImagesAsync(accountId, messages, ct);
        var hours = BusinessHoursRules.Normalize(input.Hours);

        var s = await LoadForUpdateAsync(accountId, ct);
        s.AwayEnabled = input.Enabled;
        s.AwayMessages = JsonSerializer.Serialize(messages, LineMessages.Json);
        s.BusinessHours = BusinessHoursRules.Serialize(hours);
        return await SaveAsync(s, membership, $"營業時間外回覆：{(input.Enabled ? "開啟" : "關閉")}，營業時間 {BusinessHoursRules.Describe(hours)}", ct);
    }

    public async Task<AutoReplySettingsView> SaveAiAsync(Guid accountId, SaveAiInput input, CancellationToken ct = default)
    {
        var membership = await _access.RequireAsync(accountId, ct: ct);
        var knowledge = (input.Knowledge ?? "").Trim().Replace("\r\n", "\n");
        if (knowledge.Length > MaxKnowledgeLength)
            throw new AppException("AI_KNOWLEDGE_TOO_LONG", $"店家資料最多 {MaxKnowledgeLength} 字");
        if (input.Enabled && knowledge.Length == 0)
            throw new AppException("AI_KNOWLEDGE_EMPTY", "要開啟 AI 客服，請先填店家資料（地址、菜單、價格、常見問題…），AI 只會照這些回答");
        if (input.Enabled && !_ai.IsAvailable)
            throw new AppException("AI_UNAVAILABLE", _ai.UnavailableReason ?? "AI 客服目前不能使用");
        if (input.HandoffTagId is { } tagId && !await _db.FriendTags.AnyAsync(t => t.Id == tagId && t.AccountId == accountId, ct))
            throw new AppException("TAG_NOT_FOUND", "找不到這個標籤，請重新選擇");

        var s = await LoadForUpdateAsync(accountId, ct);
        s.AiEnabled = input.Enabled;
        s.AiOutsideHoursOnly = input.OutsideHoursOnly;
        s.AiKnowledge = knowledge;
        s.AiHandoffTagId = input.HandoffTagId;
        return await SaveAsync(s, membership, $"AI 客服：{(input.Enabled ? input.OutsideHoursOnly ? "開啟（只在營業時間外）" : "開啟" : "關閉")}", ct);
    }

    public async Task<AiTestResult> TestAiAsync(Guid accountId, AiTestInput input, CancellationToken ct = default)
    {
        var membership = await _access.RequireAsync(accountId, ct: ct);
        var question = (input.Question ?? "").Trim();
        if (question.Length == 0)
            throw new AppException("AI_QUESTION_EMPTY", "請輸入想問的問題");
        if (question.Length > MaxQuestionLength)
            throw new AppException("AI_QUESTION_TOO_LONG", $"問題最多 {MaxQuestionLength} 字");
        if (!_ai.IsAvailable)
            throw new AppException("AI_UNAVAILABLE", _ai.UnavailableReason ?? "AI 客服目前不能使用");

        var s = await _db.AutoReplySettings.AsNoTracking().FirstOrDefaultAsync(x => x.AccountId == accountId, ct);
        if (s is null || s.AiKnowledge.Length == 0)
            throw new AppException("AI_KNOWLEDGE_EMPTY", "請先填好並儲存店家資料，再試問 AI");
        if (!await _quota.HasRoomAsync(membership.WorkspaceId, ct))
            throw new AppException("AI_QUOTA_EXCEEDED", "這個月的 AI 回覆次數已經用完了，下個月 1 號會重算");

        var shopName = await _db.LineOfficialAccounts.Where(a => a.Id == accountId).Select(a => a.ChannelName).FirstAsync(ct);
        var hours = BusinessHoursRules.Deserialize(s.BusinessHours);
        var local = TimeZoneInfo.ConvertTimeFromUtc(Now, _zone);
        var log = new AutoReplyLogEntity
        {
            Id = Guid.NewGuid(), AccountId = accountId, Kind = AutoReplyKind.AiTest, Status = AutoReplyStatus.Running,
            IncomingText = AutoReplyText.Truncate(question, 1000), EventAt = Now, CreatedAt = Now, LockedAt = Now
        };
        _db.AutoReplyLogs.Add(log);
        await _db.SaveChangesAsync(ct);

        try
        {
            var answer = await _ai.AnswerAsync(new AiQuestion(shopName, s.AiKnowledge, BusinessHoursRules.Describe(hours), local,
                BusinessHoursRules.IsOpen(hours, local), null, [], question), ct);
            log.Status = AutoReplyStatus.Sent;
            log.ReplyText = AutoReplyText.Truncate(answer.Reply, 2000);
            log.Handoff = answer.NeedsHuman;
            log.InputTokens = answer.InputTokens;
            log.OutputTokens = answer.OutputTokens;
            log.CompletedAt = Now;
            log.LockedAt = null;
            await _db.SaveChangesAsync(ct);
            return new AiTestResult(answer.Reply, answer.NeedsHuman, await _quota.GetAsync(membership.WorkspaceId, ct));
        }
        catch (AiUnavailableException ex)
        {
            log.Status = AutoReplyStatus.Failed;
            log.Error = AutoReplyText.Truncate(ex.Message, 500);
            log.CompletedAt = Now;
            log.LockedAt = null;
            await _db.SaveChangesAsync(CancellationToken.None);
            throw new AppException("AI_UNAVAILABLE", ex.Message);
        }
    }

    // ---------- 關鍵字回覆 ----------

    public async Task<List<AutoReplyRuleView>> ListRulesAsync(Guid accountId, CancellationToken ct = default)
    {
        await _access.RequireAsync(accountId, ct: ct);
        return await RuleViewsAsync(accountId, ct);
    }

    public async Task<AutoReplyRuleView> CreateRuleAsync(Guid accountId, SaveAutoReplyRuleInput input, CancellationToken ct = default)
    {
        var membership = await _access.RequireAsync(accountId, ct: ct);
        if (await _db.AutoReplyRules.CountAsync(r => r.AccountId == accountId, ct) >= MaxRules)
            throw new AppException("RULE_TOO_MANY", $"每個帳號最多 {MaxRules} 條關鍵字回覆");
        var maxOrder = await _db.AutoReplyRules.Where(r => r.AccountId == accountId).MaxAsync(r => (int?)r.SortOrder, ct) ?? 0;
        var entity = new AutoReplyRuleEntity { Id = Guid.NewGuid(), AccountId = accountId, SortOrder = maxOrder + 1, CreatedAt = Now };
        await ApplyAsync(entity, input, ct);
        _db.AutoReplyRules.Add(entity);
        await _db.SaveChangesAsync(ct);
        await _audit.WriteAsync(membership.WorkspaceId, AuditActions.AutoReplyChanged, entity.Name, "新增關鍵字回覆", ct);
        return (await RuleViewsAsync(accountId, ct)).First(r => r.Id == entity.Id);
    }

    public async Task<AutoReplyRuleView> UpdateRuleAsync(Guid accountId, Guid ruleId, SaveAutoReplyRuleInput input, CancellationToken ct = default)
    {
        var membership = await _access.RequireAsync(accountId, ct: ct);
        var entity = await _db.AutoReplyRules.FirstOrDefaultAsync(r => r.Id == ruleId && r.AccountId == accountId, ct)
                     ?? throw new NotFoundException("RULE_NOT_FOUND", "找不到這條關鍵字回覆");
        await ApplyAsync(entity, input, ct);
        await _db.SaveChangesAsync(ct);
        await _audit.WriteAsync(membership.WorkspaceId, AuditActions.AutoReplyChanged, entity.Name, "修改關鍵字回覆", ct);
        return (await RuleViewsAsync(accountId, ct)).First(r => r.Id == entity.Id);
    }

    public async Task DeleteRuleAsync(Guid accountId, Guid ruleId, CancellationToken ct = default)
    {
        var membership = await _access.RequireAsync(accountId, ct: ct);
        var entity = await _db.AutoReplyRules.FirstOrDefaultAsync(r => r.Id == ruleId && r.AccountId == accountId, ct)
                     ?? throw new NotFoundException("RULE_NOT_FOUND", "找不到這條關鍵字回覆");
        _db.AutoReplyRules.Remove(entity);
        await _db.SaveChangesAsync(ct);
        await _audit.WriteAsync(membership.WorkspaceId, AuditActions.AutoReplyChanged, entity.Name, "刪除關鍵字回覆", ct);
    }

    public async Task<List<AutoReplyRuleView>> ReorderRulesAsync(Guid accountId, ReorderRulesInput input, CancellationToken ct = default)
    {
        await _access.RequireAsync(accountId, ct: ct);
        var ids = (input.RuleIds ?? []).Distinct().ToList();
        var rules = await _db.AutoReplyRules.Where(r => r.AccountId == accountId).ToListAsync(ct);
        if (ids.Count != rules.Count || rules.Any(r => !ids.Contains(r.Id)))
            throw new AppException("RULE_ORDER_INVALID", "規則清單已經變了，請重新整理頁面再排一次");
        for (var i = 0; i < ids.Count; i++)
            rules.First(r => r.Id == ids[i]).SortOrder = i + 1;
        await _db.SaveChangesAsync(ct);
        return await RuleViewsAsync(accountId, ct);
    }

    // ---------- 回覆紀錄 ----------

    public async Task<PagedResult<AutoReplyLogView>> ListLogsAsync(Guid accountId, AutoReplyKind? kind, int page, int pageSize, CancellationToken ct = default)
    {
        await _access.RequireAsync(accountId, ct: ct);
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var query = _db.AutoReplyLogs.AsNoTracking().Where(l => l.AccountId == accountId);
        if (kind is { } k) query = query.Where(l => l.Kind == k);
        var total = await query.CountAsync(ct);
        var rows = await (from l in query
                          join f in _db.LineFriends.AsNoTracking() on l.FriendId equals f.Id into fj
                          from f in fj.DefaultIfEmpty()
                          orderby l.CreatedAt descending, l.Id
                          select new { Log = l, Name = f == null ? null : f.DisplayName, Picture = f == null ? null : f.PictureUrl })
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        var items = rows.Select(r => new AutoReplyLogView(r.Log.Id, r.Log.Kind, r.Log.Status, r.Log.FriendId, r.Name, r.Picture, r.Log.RuleName,
            r.Log.IncomingText, r.Log.ReplyText, r.Log.Handoff, r.Log.Error, r.Log.CreatedAt)).ToList();
        return new PagedResult<AutoReplyLogView>(items, total, page, pageSize);
    }

    // ---------- 內部 ----------

    private static AutoReplySettingsEntity NewSettings(Guid accountId) => new()
    {
        AccountId = accountId,
        BusinessHours = BusinessHoursRules.Serialize(BusinessHoursRules.Default())
    };

    private async Task<AutoReplySettingsEntity> LoadForUpdateAsync(Guid accountId, CancellationToken ct)
    {
        var s = await _db.AutoReplySettings.FirstOrDefaultAsync(x => x.AccountId == accountId, ct);
        if (s is not null) return s;
        s = NewSettings(accountId);
        _db.AutoReplySettings.Add(s);
        return s;
    }

    private async Task<AutoReplySettingsView> SaveAsync(AutoReplySettingsEntity s, AccountMembership membership, string detail, CancellationToken ct)
    {
        s.UpdatedAt = Now;
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (_db.Entry(s).State == EntityState.Added)
        {
            // 兩個人同時第一次儲存：另一個人已經建好了，請重試
            _logger.LogInformation(ex, "自動回覆設定同時建立");
            throw new AppException("AUTO_REPLY_CONFLICT", "設定剛被別人改過，請重新整理再存一次");
        }
        await _audit.WriteAsync(membership.WorkspaceId, AuditActions.AutoReplyChanged, null, detail, ct);
        return await ViewAsync(s, membership.WorkspaceId, isNew: false, ct);
    }

    private async Task<AutoReplySettingsView> ViewAsync(AutoReplySettingsEntity s, Guid workspaceId, bool isNew, CancellationToken ct)
    {
        var hours = BusinessHoursRules.Deserialize(s.BusinessHours);
        var local = TimeZoneInfo.ConvertTimeFromUtc(Now, _zone);
        return new AutoReplySettingsView(
            s.WelcomeEnabled, Messages(s.WelcomeMessages),
            s.AwayEnabled, Messages(s.AwayMessages), hours, BusinessHoursRules.Describe(hours), BusinessHoursRules.IsOpen(hours, local),
            s.AiEnabled, s.AiOutsideHoursOnly, s.AiKnowledge, s.AiHandoffTagId,
            await _quota.GetAsync(workspaceId, ct),
            isNew ? null : s.UpdatedAt);
    }

    internal static List<MessageItem> Messages(string json) =>
        JsonSerializer.Deserialize<List<MessageItem>>(json, LineMessages.Json) ?? [];

    internal static List<Guid> Ids(string json) =>
        JsonSerializer.Deserialize<List<Guid>>(json, LineMessages.Json) ?? [];

    private async Task ApplyAsync(AutoReplyRuleEntity entity, SaveAutoReplyRuleInput input, CancellationToken ct)
    {
        var keywords = KeywordMatcher.Clean(input.Keywords);
        var messages = LineMessages.Normalize(input.Messages);
        await EnsureImagesAsync(entity.AccountId, messages, ct);

        var name = (input.Name ?? "").Trim();
        if (name.Length > MaxRuleNameLength)
            throw new AppException("RULE_NAME_TOO_LONG", $"名稱最多 {MaxRuleNameLength} 字");
        var tagIds = (input.TagIds ?? []).Where(x => x != Guid.Empty).Distinct().ToList();
        if (tagIds.Count > MaxTagsPerRule)
            throw new AppException("RULE_TOO_MANY_TAGS", $"一條規則最多貼 {MaxTagsPerRule} 個標籤");
        if (tagIds.Count > 0 && await _db.FriendTags.CountAsync(t => t.AccountId == entity.AccountId && tagIds.Contains(t.Id), ct) != tagIds.Count)
            throw new AppException("TAG_NOT_FOUND", "有標籤已經被刪除，請重新選擇");

        entity.Name = name.Length == 0 ? keywords[0] : name;
        if (entity.Name.Length > MaxRuleNameLength) entity.Name = entity.Name[..MaxRuleNameLength];
        entity.Keywords = JsonSerializer.Serialize(keywords, LineMessages.Json);
        entity.Match = Enum.IsDefined(input.Match) ? input.Match : Application.Tags.KeywordMatch.Exact;
        entity.Messages = JsonSerializer.Serialize(messages, LineMessages.Json);
        entity.TagIds = JsonSerializer.Serialize(tagIds, LineMessages.Json);
        entity.Enabled = input.Enabled;
        entity.UpdatedAt = Now;
    }

    private async Task<List<AutoReplyRuleView>> RuleViewsAsync(Guid accountId, CancellationToken ct)
    {
        var rules = await _db.AutoReplyRules.AsNoTracking().Where(r => r.AccountId == accountId)
            .OrderBy(r => r.SortOrder).ThenBy(r => r.CreatedAt).ToListAsync(ct);
        var tags = await _db.FriendTags.AsNoTracking().Where(t => t.AccountId == accountId)
            .ToDictionaryAsync(t => t.Id, t => new TagChip(t.Id, t.Name, t.Color), ct);
        return rules.Select(r => new AutoReplyRuleView(r.Id, r.Name,
            JsonSerializer.Deserialize<List<string>>(r.Keywords, LineMessages.Json) ?? [], r.Match, Messages(r.Messages),
            Ids(r.TagIds).Where(tags.ContainsKey).Select(id => tags[id]).ToList(),
            r.Enabled, r.SortOrder, r.HitCount, r.LastHitAt, r.CreatedAt, r.UpdatedAt)).ToList();
    }

    private async Task EnsureImagesAsync(Guid accountId, List<MessageItem> messages, CancellationToken ct)
    {
        var ids = LineMessages.ImageIds(messages).ToList();
        if (ids.Count == 0) return;
        var found = await _db.MessageImages.AsNoTracking().CountAsync(i => i.AccountId == accountId && ids.Contains(i.Id), ct);
        if (found != ids.Count)
            throw new AppException("IMAGE_NOT_FOUND", "有圖片找不到了，請重新上傳");
    }
}
