using System.Globalization;
using System.Text;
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

/// <summary>標籤、手動貼標、自動貼標規則、CSV 匯入匯出。成員以上都可以操作（日常工作）</summary>
public sealed class TagService : ITagService
{
    public const int MaxTags = 200;
    public const int MaxRules = 100;
    public const int MaxFriendsPerChange = 1000;
    public const int MaxCsvRows = 20_000;
    public const int MaxCsvBytes = 5 * 1024 * 1024;
    public const int MaxKeywordLength = 100;

    private readonly ApplicationDbContext _db;
    private readonly IOfficialAccountAccess _access;
    private readonly IAuditLog _audit;
    private readonly ISegmentMenuSync _sync;
    private readonly TimeProvider _time;
    private readonly TimeZoneInfo _zone;

    public TagService(ApplicationDbContext db, IOfficialAccountAccess access, IAuditLog audit, ISegmentMenuSync sync, TimeProvider time, ReportingTimeZone zone)
    {
        _db = db;
        _access = access;
        _audit = audit;
        _sync = sync;
        _time = time;
        _zone = zone.Zone;
    }

    private DateTime Now => _time.GetUtcNow().UtcDateTime;

    // ---------- 標籤 ----------

    public async Task<List<TagView>> ListAsync(Guid accountId, CancellationToken ct = default)
    {
        await _access.RequireAsync(accountId, ct: ct);
        return await ViewsAsync(accountId, null, ct);
    }

    private async Task<List<TagView>> ViewsAsync(Guid accountId, Guid? onlyTagId, CancellationToken ct)
    {
        var tags = await _db.FriendTags.AsNoTracking()
            .Where(t => t.AccountId == accountId && (onlyTagId == null || t.Id == onlyTagId))
            .OrderBy(t => t.CreatedAt).ToListAsync(ct);
        var ids = tags.Select(t => t.Id).ToList();
        var friendCounts = await (from l in _db.FriendTagLinks.AsNoTracking()
                                  join f in _db.LineFriends.AsNoTracking() on l.FriendId equals f.Id
                                  where ids.Contains(l.TagId) && f.Status == LineFriendStatus.Following
                                  group l by l.TagId into g
                                  select new { TagId = g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.TagId, x => x.Count, ct);
        var ruleCounts = await _db.TagRules.AsNoTracking().Where(r => ids.Contains(r.TagId))
            .GroupBy(r => r.TagId).Select(g => new { TagId = g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.TagId, x => x.Count, ct);
        return tags.Select(t => new TagView(t.Id, t.Name, t.Color, friendCounts.GetValueOrDefault(t.Id), ruleCounts.GetValueOrDefault(t.Id), t.CreatedAt)).ToList();
    }

    public async Task<TagView> CreateAsync(Guid accountId, SaveTagInput input, CancellationToken ct = default)
    {
        var membership = await _access.RequireAsync(accountId, ct: ct);
        var name = ValidateName(input.Name);
        var count = await _db.FriendTags.CountAsync(t => t.AccountId == accountId, ct);
        if (count >= MaxTags)
            throw new AppException("TAG_LIMIT", $"一個官方帳號最多 {MaxTags} 個標籤");
        await EnsureUniqueAsync(accountId, name, null, ct);

        var tag = new FriendTagEntity
        {
            Id = Guid.NewGuid(), AccountId = accountId, Name = name, Color = TagColors.Normalize(input.Color, count), CreatedAt = Now
        };
        _db.FriendTags.Add(tag);
        await SaveUniqueAsync(name, ct);

        await _audit.WriteAsync(membership.WorkspaceId, AuditActions.TagCreated, name, null, ct);
        return (await ViewsAsync(accountId, tag.Id, ct))[0];
    }

    public async Task<TagView> UpdateAsync(Guid accountId, Guid tagId, SaveTagInput input, CancellationToken ct = default)
    {
        var membership = await _access.RequireAsync(accountId, ct: ct);
        var tag = await FindTagAsync(accountId, tagId, ct);
        var name = ValidateName(input.Name);
        await EnsureUniqueAsync(accountId, name, tagId, ct);

        var before = tag.Name;
        tag.Name = name;
        tag.Color = TagColors.Normalize(input.Color ?? tag.Color, 0);
        await SaveUniqueAsync(name, ct);

        await _audit.WriteAsync(membership.WorkspaceId, AuditActions.TagUpdated, name, before == name ? null : $"原本叫「{before}」", ct);
        return (await ViewsAsync(accountId, tag.Id, ct))[0];
    }

    public async Task DeleteAsync(Guid accountId, Guid tagId, CancellationToken ct = default)
    {
        var membership = await _access.RequireAsync(accountId, ct: ct);
        var tag = await FindTagAsync(accountId, tagId, ct);

        // 分眾條件用到的標籤不能刪：刪了分眾的意思就變了
        var segments = await _db.Segments.AsNoTracking().Where(s => s.AccountId == accountId).ToListAsync(ct);
        var usedBy = segments.Where(s =>
        {
            var c = SegmentFilter.Deserialize(s.Conditions);
            return c.AllOf.Contains(tagId) || c.AnyOf.Contains(tagId) || c.NoneOf.Contains(tagId);
        }).Select(s => $"「{s.Name}」").ToList();
        if (usedBy.Count > 0)
            throw new AppException("TAG_IN_USE", $"分眾 {string.Join("、", usedBy)} 用到這個標籤，請先修改或刪除分眾");

        var tagged = await _db.FriendTagLinks.CountAsync(l => l.TagId == tagId, ct);
        await _db.FriendTagLinks.Where(l => l.TagId == tagId).ExecuteDeleteAsync(ct);
        await _db.TagRules.Where(r => r.TagId == tagId).ExecuteDeleteAsync(ct);
        _db.FriendTags.Remove(tag);
        await _db.SaveChangesAsync(ct);

        await _audit.WriteAsync(membership.WorkspaceId, AuditActions.TagDeleted, tag.Name, $"原本有 {tagged} 位好友", ct);
    }

    private static string ValidateName(string? name)
    {
        var n = (name ?? "").Trim();
        if (n.Length == 0)
            throw new AppException("TAG_NAME_REQUIRED", "請輸入標籤名稱");
        if (n.Length > 30)
            throw new AppException("TAG_NAME_TOO_LONG", "標籤名稱最多 30 個字");
        if (n.Any(char.IsControl))
            throw new AppException("TAG_NAME_INVALID", "標籤名稱不能有換行或特殊控制字元");
        return n;
    }

    private async Task EnsureUniqueAsync(Guid accountId, string name, Guid? exceptId, CancellationToken ct)
    {
        if (await _db.FriendTags.AnyAsync(t => t.AccountId == accountId && t.Name == name && t.Id != exceptId, ct))
            throw new AppException("TAG_DUPLICATED", $"已經有「{name}」這個標籤");
    }

    /// <summary>兩個人同時新增同名標籤：資料庫唯一索引擋下來，回一樣的錯誤訊息</summary>
    private async Task SaveUniqueAsync(string name, CancellationToken ct)
    {
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            _db.ChangeTracker.Clear();
            throw new AppException("TAG_DUPLICATED", $"已經有「{name}」這個標籤");
        }
    }

    private async Task<FriendTagEntity> FindTagAsync(Guid accountId, Guid tagId, CancellationToken ct) =>
        await _db.FriendTags.FirstOrDefaultAsync(t => t.Id == tagId && t.AccountId == accountId, ct)
        ?? throw new NotFoundException("TAG_NOT_FOUND", "找不到這個標籤");

    private async Task<List<Guid>> OwnTagIdsAsync(Guid accountId, IEnumerable<Guid>? ids, CancellationToken ct)
    {
        var list = (ids ?? []).Distinct().ToList();
        if (list.Count == 0) return list;
        var found = await _db.FriendTags.AsNoTracking().Where(t => t.AccountId == accountId && list.Contains(t.Id)).Select(t => t.Id).ToListAsync(ct);
        if (found.Count != list.Count)
            throw new NotFoundException("TAG_NOT_FOUND", "有標籤已經被刪除，請重新整理頁面");
        return found;
    }

    // ---------- 手動貼標 ----------

    public async Task<ChangeFriendTagsResult> ChangeFriendTagsAsync(Guid accountId, ChangeFriendTagsInput input, CancellationToken ct = default)
    {
        await _access.RequireAsync(accountId, ct: ct);
        var requested = (input.FriendIds ?? []).Distinct().ToList();
        if (requested.Count == 0)
            throw new AppException("FRIENDS_REQUIRED", "請先勾選好友");
        if (requested.Count > MaxFriendsPerChange)
            throw new AppException("TOO_MANY_FRIENDS", $"一次最多 {MaxFriendsPerChange} 位好友");

        var add = await OwnTagIdsAsync(accountId, input.AddTagIds, ct);
        var remove = await OwnTagIdsAsync(accountId, input.RemoveTagIds, ct);
        if (add.Count == 0 && remove.Count == 0)
            throw new AppException("TAGS_REQUIRED", "請選擇要貼上或移除的標籤");

        var friendIds = new List<Guid>();
        foreach (var chunk in requested.Chunk(500))
            friendIds.AddRange(await _db.LineFriends.AsNoTracking().Where(f => f.AccountId == accountId && chunk.Contains(f.Id)).Select(f => f.Id).ToListAsync(ct));

        var added = await FriendTagWriter.AddAsync(_db, friendIds, add, FriendTagSources.Manual, Now, ct);
        var removed = 0;
        if (remove.Count > 0)
            foreach (var chunk in friendIds.Chunk(500))
                removed += await _db.FriendTagLinks.Where(l => chunk.Contains(l.FriendId) && remove.Contains(l.TagId)).ExecuteDeleteAsync(ct);

        if (added + removed > 0)
            await _sync.RequestIfNeededAsync(accountId, ct);
        return new ChangeFriendTagsResult(friendIds.Count, added, removed);
    }

    // ---------- 自動貼標規則 ----------

    public async Task<List<TagRuleView>> ListRulesAsync(Guid accountId, CancellationToken ct = default)
    {
        await _access.RequireAsync(accountId, ct: ct);
        return await RuleViewsAsync(accountId, null, ct);
    }

    private async Task<List<TagRuleView>> RuleViewsAsync(Guid accountId, Guid? onlyRuleId, CancellationToken ct) =>
        (await (from r in _db.TagRules.AsNoTracking()
                join t in _db.FriendTags.AsNoTracking() on r.TagId equals t.Id
                where r.AccountId == accountId && (onlyRuleId == null || r.Id == onlyRuleId)
                orderby r.CreatedAt
                select new { r, t.Name, t.Color }).ToListAsync(ct))
        .Select(x => new TagRuleView(x.r.Id, x.r.TagId, x.Name, x.Color, x.r.Trigger, x.r.Value, x.r.Match, x.r.Enabled,
            TagRuleMatcher.Describe(x.r.Trigger, x.r.Value, x.r.Match), x.r.CreatedAt))
        .ToList();

    public async Task<TagRuleView> CreateRuleAsync(Guid accountId, SaveTagRuleInput input, CancellationToken ct = default)
    {
        var membership = await _access.RequireAsync(accountId, ct: ct);
        if (await _db.TagRules.CountAsync(r => r.AccountId == accountId, ct) >= MaxRules)
            throw new AppException("TAG_RULE_LIMIT", $"最多 {MaxRules} 條自動貼標規則");

        var rule = new TagRuleEntity { Id = Guid.NewGuid(), AccountId = accountId, CreatedAt = Now };
        var tagName = await ApplyRuleInputAsync(accountId, rule, input, ct);
        _db.TagRules.Add(rule);
        await _db.SaveChangesAsync(ct);

        await _audit.WriteAsync(membership.WorkspaceId, AuditActions.TagRuleChanged, tagName,
            $"新增：{TagRuleMatcher.Describe(rule.Trigger, rule.Value, rule.Match)} → 貼「{tagName}」", ct);
        return (await RuleViewsAsync(accountId, rule.Id, ct))[0];
    }

    public async Task<TagRuleView> UpdateRuleAsync(Guid accountId, Guid ruleId, SaveTagRuleInput input, CancellationToken ct = default)
    {
        var membership = await _access.RequireAsync(accountId, ct: ct);
        var rule = await _db.TagRules.FirstOrDefaultAsync(r => r.Id == ruleId && r.AccountId == accountId, ct)
                   ?? throw new NotFoundException("TAG_RULE_NOT_FOUND", "找不到這條規則");
        var tagName = await ApplyRuleInputAsync(accountId, rule, input, ct);
        await _db.SaveChangesAsync(ct);

        await _audit.WriteAsync(membership.WorkspaceId, AuditActions.TagRuleChanged, tagName,
            $"修改：{TagRuleMatcher.Describe(rule.Trigger, rule.Value, rule.Match)} → 貼「{tagName}」{(rule.Enabled ? "" : "（停用）")}", ct);
        return (await RuleViewsAsync(accountId, rule.Id, ct))[0];
    }

    public async Task DeleteRuleAsync(Guid accountId, Guid ruleId, CancellationToken ct = default)
    {
        var membership = await _access.RequireAsync(accountId, ct: ct);
        var rule = await _db.TagRules.Include(r => r.Tag).FirstOrDefaultAsync(r => r.Id == ruleId && r.AccountId == accountId, ct)
                   ?? throw new NotFoundException("TAG_RULE_NOT_FOUND", "找不到這條規則");
        _db.TagRules.Remove(rule);
        await _db.SaveChangesAsync(ct);

        await _audit.WriteAsync(membership.WorkspaceId, AuditActions.TagRuleChanged, rule.Tag?.Name,
            $"刪除：{TagRuleMatcher.Describe(rule.Trigger, rule.Value, rule.Match)}", ct);
    }

    /// <summary>檢查並套用規則內容，回傳標籤名稱</summary>
    private async Task<string> ApplyRuleInputAsync(Guid accountId, TagRuleEntity rule, SaveTagRuleInput input, CancellationToken ct)
    {
        var tag = await _db.FriendTags.AsNoTracking().FirstOrDefaultAsync(t => t.Id == input.TagId && t.AccountId == accountId, ct)
                  ?? throw new NotFoundException("TAG_NOT_FOUND", "找不到這個標籤");
        if (!Enum.IsDefined(input.Trigger))
            throw new AppException("TAG_RULE_INVALID", "不支援的貼標時機");

        var value = input.Value?.Trim();
        switch (input.Trigger)
        {
            case AutoTagTrigger.Follow:
                value = null;
                break;
            case AutoTagTrigger.Postback:
                if (string.IsNullOrEmpty(value))
                    throw new AppException("TAG_RULE_VALUE_REQUIRED", "請選擇或輸入圖文選單區塊的資料（postback data）");
                if (value.Length > TagRuleMatcher.MaxValueLength)
                    throw new AppException("TAG_RULE_VALUE_TOO_LONG", "postback data 最多 300 個字");
                break;
            case AutoTagTrigger.Keyword:
                if (string.IsNullOrEmpty(value))
                    throw new AppException("TAG_RULE_VALUE_REQUIRED", "請輸入關鍵字");
                if (value.Length > MaxKeywordLength)
                    throw new AppException("TAG_RULE_VALUE_TOO_LONG", $"關鍵字最多 {MaxKeywordLength} 個字");
                break;
        }
        var match = input.Trigger == AutoTagTrigger.Keyword && Enum.IsDefined(input.Match) ? input.Match : KeywordMatch.Exact;

        var duplicated = await _db.TagRules.AnyAsync(r => r.AccountId == accountId && r.Id != rule.Id && r.TagId == tag.Id
                                                          && r.Trigger == input.Trigger && r.Value == value && r.Match == match, ct);
        if (duplicated)
            throw new AppException("TAG_RULE_DUPLICATED", "已經有一樣的規則了");

        rule.TagId = tag.Id;
        rule.Trigger = input.Trigger;
        rule.Value = value;
        rule.Match = match;
        rule.Enabled = input.Enabled;
        return tag.Name;
    }

    public async Task<List<PostbackOption>> ListPostbackOptionsAsync(Guid accountId, CancellationToken ct = default)
    {
        await _access.RequireAsync(accountId, ct: ct);
        var areas = await (from a in _db.RichMenuAreas.AsNoTracking()
                           join m in _db.RichMenus.AsNoTracking() on a.RichMenuId equals m.Id
                           where m.LineOfficialAccountId == accountId
                           select new { MenuId = m.Id, MenuName = m.Name, m.CreatedAt, a.X, a.Y, a.ActionType, a.ActionData }).ToListAsync(ct);

        // 區塊編號跟編輯器一樣：由上到下、由左到右
        return areas.GroupBy(a => new { a.MenuId, a.MenuName, a.CreatedAt })
            .OrderBy(g => g.Key.CreatedAt)
            .SelectMany(g => g.OrderBy(a => a.Y).ThenBy(a => a.X).Select((a, i) => new { a, No = i + 1 })
                .Where(x => x.a.ActionType == "postback" && !string.IsNullOrWhiteSpace(x.a.ActionData))
                .Select(x => new PostbackOption(x.a.ActionData!, g.Key.MenuName, x.No)))
            .ToList();
    }

    // ---------- CSV ----------

    public async Task<TagImportResult> ImportCsvAsync(Guid accountId, Stream csv, CancellationToken ct = default)
    {
        var membership = await _access.RequireAsync(accountId, ct: ct);

        using var buffer = new MemoryStream();
        await csv.CopyToAsync(buffer, ct);
        if (buffer.Length > MaxCsvBytes)
            throw new AppException("CSV_TOO_LARGE", "檔案太大，最多 5 MB");
        var rows = Csv.Parse(Csv.Decode(buffer.ToArray()));
        if (rows.Count == 0)
            throw new AppException("CSV_EMPTY", "檔案是空的");

        // 有標題列就照標題找欄位（可以直接匯入我們匯出的檔案）；沒有的話第一欄是 LINE userId、第二欄是標籤
        var userCol = 0;
        var tagCol = 1;
        var header = rows[0];
        var headerUser = header.FindIndex(c => c.Replace(" ", "").Contains("userid", StringComparison.OrdinalIgnoreCase));
        if (headerUser >= 0)
        {
            userCol = headerUser;
            tagCol = header.FindIndex(c => c.Trim() is "標籤" or "tags" or "Tags" or "tag" or "Tag");
            if (tagCol < 0)
                throw new AppException("CSV_NO_TAG_COLUMN", "找不到「標籤」欄，請在標題列加一欄「標籤」");
            rows.RemoveAt(0);
        }
        if (rows.Count > MaxCsvRows)
            throw new AppException("CSV_TOO_MANY_ROWS", $"一次最多 {MaxCsvRows:N0} 列");

        var errors = new List<string>();
        var wanted = new List<(int Line, string UserId, List<string> Tags)>();
        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            var lineNo = i + (headerUser >= 0 ? 2 : 1);
            var userId = row.ElementAtOrDefault(userCol)?.Trim() ?? "";
            var tags = (row.ElementAtOrDefault(tagCol) ?? "").Split([';', '；', '|', '、', '，'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Distinct().ToList();
            if (userId.Length == 0 && tags.Count == 0) continue;   // 空白列
            if (!IsLineUserId(userId))
            {
                if (errors.Count < 20) errors.Add($"第 {lineNo} 列：「{Truncate(userId, 40)}」不是 LINE userId（U 開頭、33 個字）");
                continue;
            }
            var bad = tags.FirstOrDefault(t => t.Length > 30 || t.Any(char.IsControl));
            if (bad is not null)
            {
                if (errors.Count < 20) errors.Add($"第 {lineNo} 列：標籤「{Truncate(bad, 40)}」太長（最多 30 字）");
                continue;
            }
            if (tags.Count > 0) wanted.Add((lineNo, userId, tags));
        }

        // 沒看過的標籤名稱自動建立
        var existingTags = await _db.FriendTags.Where(t => t.AccountId == accountId).ToDictionaryAsync(t => t.Name, t => t.Id, ct);
        var newNames = wanted.SelectMany(w => w.Tags).Distinct().Where(n => !existingTags.ContainsKey(n)).ToList();
        if (existingTags.Count + newNames.Count > MaxTags)
            throw new AppException("TAG_LIMIT", $"匯入後會有 {existingTags.Count + newNames.Count} 個標籤，超過上限 {MaxTags} 個");
        var now = Now;
        foreach (var name in newNames)
        {
            var tag = new FriendTagEntity { Id = Guid.NewGuid(), AccountId = accountId, Name = name, Color = TagColors.Normalize(null, existingTags.Count), CreatedAt = now };
            _db.FriendTags.Add(tag);
            existingTags[name] = tag.Id;
        }
        if (newNames.Count > 0) await _db.SaveChangesAsync(ct);

        // 對應到好友
        var friendIds = new Dictionary<string, Guid>(StringComparer.Ordinal);
        foreach (var chunk in wanted.Select(w => w.UserId).Distinct().Chunk(500))
        {
            var found = await _db.LineFriends.AsNoTracking().Where(f => f.AccountId == accountId && chunk.Contains(f.LineUserId))
                .Select(f => new { f.LineUserId, f.Id }).ToListAsync(ct);
            foreach (var f in found) friendIds[f.LineUserId] = f.Id;
        }
        var unknown = wanted.Select(w => w.UserId).Distinct().Where(u => !friendIds.ContainsKey(u)).ToList();

        var added = 0;
        foreach (var group in wanted.Where(w => friendIds.ContainsKey(w.UserId))
                     .SelectMany(w => w.Tags.Select(t => (Friend: friendIds[w.UserId], Tag: existingTags[t])))
                     .GroupBy(x => x.Tag))
            added += await FriendTagWriter.AddAsync(_db, group.Select(x => x.Friend).ToList(), [group.Key], FriendTagSources.Csv, now, ct);

        var matched = wanted.Select(w => w.UserId).Distinct().Count(friendIds.ContainsKey);
        await _audit.WriteAsync(membership.WorkspaceId, AuditActions.FriendTagsImported, null,
            $"{matched} 位好友、新貼 {added} 個標籤{(newNames.Count > 0 ? $"、新建標籤 {string.Join("、", newNames.Take(10))}" : "")}", ct);
        if (added > 0)
            await _sync.RequestIfNeededAsync(accountId, ct);

        return new TagImportResult(rows.Count, matched, added, newNames, unknown.Count, unknown.Take(10).ToList(), errors);
    }

    public async Task<CsvFile> ExportCsvAsync(Guid accountId, CancellationToken ct = default)
    {
        await _access.RequireAsync(accountId, ct: ct);
        var friends = await _db.LineFriends.AsNoTracking().Where(f => f.AccountId == accountId)
            .OrderByDescending(f => f.FollowedAt).ThenBy(f => f.Id)
            .Select(f => new { f.Id, f.LineUserId, f.DisplayName, f.Status, f.FollowedAt }).ToListAsync(ct);
        var tags = await FriendTagReader.LoadAsync(_db, friends.Select(f => f.Id).ToList(), ct);

        var sb = new StringBuilder();
        sb.AppendLine("LINE userId,顯示名稱,狀態,加入時間,標籤");
        foreach (var f in friends)
        {
            var followed = TimeZoneInfo.ConvertTimeFromUtc(f.FollowedAt, _zone).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
            var names = string.Join(";", tags.GetValueOrDefault(f.Id)?.Select(t => t.Name) ?? []);
            sb.Append(Csv.Escape(f.LineUserId)).Append(',')
              .Append(Csv.Escape(f.DisplayName ?? "")).Append(',')
              .Append(f.Status == LineFriendStatus.Following ? "追蹤中" : "已封鎖").Append(',')
              .Append(followed).Append(',')
              .Append(Csv.Escape(names)).Append("\r\n");
        }

        // 加 BOM：Excel 才知道是 UTF-8，中文不會變亂碼
        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
        var date = TimeZoneInfo.ConvertTimeFromUtc(Now, _zone).ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        return new CsvFile($"friends-{date}.csv", bytes);
    }

    private static bool IsLineUserId(string s) =>
        s.Length == 33 && s[0] == 'U' && s.Skip(1).All(Uri.IsHexDigit);

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max] + "…";
}

/// <summary>簡單的 CSV 讀寫（RFC 4180：雙引號包起來的欄位可以有逗號、換行，"" 代表一個雙引號）</summary>
public static class Csv
{
    /// <summary>UTF-8（含 BOM）讀不出來的話，當成 Big5（Excel 繁中版預設存的編碼）</summary>
    public static string Decode(byte[] bytes)
    {
        try
        {
            var text = new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes);
            return text.TrimStart('﻿');
        }
        catch (DecoderFallbackException)
        {
            try
            {
                Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
                return Encoding.GetEncoding(950).GetString(bytes);
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException)
            {
                throw new AppException("CSV_ENCODING", "看不懂檔案的編碼，請存成「CSV UTF-8」再上傳");
            }
        }
    }

    public static List<List<string>> Parse(string text)
    {
        var rows = new List<List<string>>();
        var row = new List<string>();
        var cell = new StringBuilder();
        var quoted = false;
        var delimiter = DetectDelimiter(text);

        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; }
                else if (c == '"') quoted = false;
                else cell.Append(c);
                continue;
            }
            if (c == '"' && cell.Length == 0) { quoted = true; continue; }
            if (c == delimiter) { row.Add(cell.ToString()); cell.Clear(); continue; }
            if (c is '\r' or '\n')
            {
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                row.Add(cell.ToString());
                cell.Clear();
                if (row.Any(x => x.Length > 0)) rows.Add(row);
                row = [];
                continue;
            }
            cell.Append(c);
        }
        row.Add(cell.ToString());
        if (row.Any(x => x.Length > 0)) rows.Add(row);
        return rows;
    }

    /// <summary>第一行有 Tab 沒逗號就當成 Tab 分隔（從 Excel 複製貼上的常見情況）</summary>
    private static char DetectDelimiter(string text)
    {
        var end = text.IndexOfAny(['\r', '\n']);
        var first = end < 0 ? text : text[..end];
        return first.Contains('\t') && !first.Contains(',') ? '\t' : ',';
    }

    /// <summary>需要的話加雙引號；開頭是 = + - @ 的加一個單引號，避免 Excel 當成公式執行（CSV injection）</summary>
    public static string Escape(string value)
    {
        if (value.Length > 0 && value[0] is '=' or '+' or '-' or '@' or '\t' or '\r')
            value = "'" + value;
        return value.IndexOfAny([',', '"', '\r', '\n']) >= 0 ? "\"" + value.Replace("\"", "\"\"") + "\"" : value;
    }
}
