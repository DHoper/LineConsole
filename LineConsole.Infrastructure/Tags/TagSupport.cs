using System.Text.Json;
using LineConsole.Application.Common.Models;
using LineConsole.Application.Tags;
using LineConsole.Domain.Entities;
using LineConsole.Infrastructure.Data;
using LineConsole.Infrastructure.Data.EfEntities;
using LineConsole.Infrastructure.Data.EfEntities.Tags;
using Microsoft.EntityFrameworkCore;

namespace LineConsole.Infrastructure.Tags;

/// <summary>分眾條件 → 資料庫查詢；條件的檢查、存取、白話說明</summary>
public static class SegmentFilter
{
    public const int MaxTagsPerList = 20;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>符合條件、追蹤中的好友</summary>
    public static IQueryable<LineFriendEntity> Apply(ApplicationDbContext db, Guid accountId, SegmentConditions c, DateTime nowUtc)
    {
        var q = db.LineFriends.Where(f => f.AccountId == accountId && f.Status == LineFriendStatus.Following);
        var links = db.FriendTagLinks;

        if (c.AllOf.Count > 0)
        {
            var all = c.AllOf;
            var n = all.Count;
            q = q.Where(f => links.Count(l => l.FriendId == f.Id && all.Contains(l.TagId)) == n);
        }
        if (c.AnyOf.Count > 0)
        {
            var any = c.AnyOf;
            q = q.Where(f => links.Any(l => l.FriendId == f.Id && any.Contains(l.TagId)));
        }
        if (c.NoneOf.Count > 0)
        {
            var none = c.NoneOf;
            q = q.Where(f => !links.Any(l => l.FriendId == f.Id && none.Contains(l.TagId)));
        }
        if (c.FollowedWithinDays is > 0 and var days)
        {
            var since = nowUtc.AddDays(-days);
            q = q.Where(f => f.FollowedAt >= since);
        }
        return q;
    }

    /// <summary>整理使用者送來的條件：去掉重複、檢查標籤是這個帳號的、天數合理</summary>
    public static async Task<SegmentConditions> NormalizeAsync(ApplicationDbContext db, Guid accountId, SegmentConditions? input, CancellationToken ct)
    {
        input ??= new SegmentConditions();
        List<Guid> Clean(List<Guid>? ids, string label)
        {
            var list = (ids ?? []).Where(x => x != Guid.Empty).Distinct().ToList();
            if (list.Count > MaxTagsPerList)
                throw new AppException("SEGMENT_TOO_MANY_TAGS", $"「{label}」最多選 {MaxTagsPerList} 個標籤");
            return list;
        }

        var c = new SegmentConditions
        {
            AllOf = Clean(input.AllOf, "全部都要有"),
            AnyOf = Clean(input.AnyOf, "有其中一個"),
            NoneOf = Clean(input.NoneOf, "排除"),
            FollowedWithinDays = input.FollowedWithinDays is null or 0 ? null : input.FollowedWithinDays
        };
        if (c.FollowedWithinDays is < 1 or > 3650)
            throw new AppException("SEGMENT_INVALID_DAYS", "加入天數請填 1 到 3650");

        var used = c.AllOf.Concat(c.AnyOf).Concat(c.NoneOf).Distinct().ToList();
        if (used.Count > 0)
        {
            var found = await db.FriendTags.AsNoTracking().CountAsync(t => t.AccountId == accountId && used.Contains(t.Id), ct);
            if (found != used.Count)
                throw new AppException("TAG_NOT_FOUND", "有標籤已經被刪除，請重新選擇");
        }
        if (c.NoneOf.Intersect(c.AllOf.Concat(c.AnyOf)).Any())
            throw new AppException("SEGMENT_CONFLICT", "同一個標籤不能同時「要有」又「排除」");
        return c;
    }

    public static string Serialize(SegmentConditions c) => JsonSerializer.Serialize(c, Json);

    public static SegmentConditions Deserialize(string json) =>
        JsonSerializer.Deserialize<SegmentConditions>(json, Json) ?? new SegmentConditions();

    /// <summary>白話說明，例如「有「VIP」、沒有「已購買」、30 天內加入」</summary>
    public static string Describe(SegmentConditions c, IReadOnlyDictionary<Guid, string> tagNames)
    {
        string Names(IEnumerable<Guid> ids) => string.Join("、", ids.Select(id => $"「{tagNames.GetValueOrDefault(id, "（已刪除）")}」"));
        var parts = new List<string>();
        if (c.AllOf.Count == 1) parts.Add($"有{Names(c.AllOf)}");
        else if (c.AllOf.Count > 1) parts.Add($"{Names(c.AllOf)}都有");
        if (c.AnyOf.Count == 1) parts.Add($"有{Names(c.AnyOf)}");
        else if (c.AnyOf.Count > 1) parts.Add($"{Names(c.AnyOf)}至少有一個");
        if (c.NoneOf.Count > 0) parts.Add($"沒有{Names(c.NoneOf)}");
        if (c.FollowedWithinDays is { } d) parts.Add($"{d} 天內加入");
        return parts.Count == 0 ? "全部追蹤中的好友" : string.Join("，", parts);
    }

    public static async Task<Dictionary<Guid, string>> TagNamesAsync(ApplicationDbContext db, Guid accountId, CancellationToken ct) =>
        await db.FriendTags.AsNoTracking().Where(t => t.AccountId == accountId).ToDictionaryAsync(t => t.Id, t => t.Name, ct);
}

/// <summary>幫好友加標籤（已經有的跳過）</summary>
public static class FriendTagWriter
{
    /// <summary>回傳新加了幾筆（好友 × 標籤）</summary>
    public static async Task<int> AddAsync(ApplicationDbContext db, IReadOnlyCollection<Guid> friendIds, IReadOnlyCollection<Guid> tagIds,
        string source, DateTime nowUtc, CancellationToken ct)
    {
        if (friendIds.Count == 0 || tagIds.Count == 0) return 0;
        var added = 0;
        foreach (var chunk in friendIds.Distinct().Chunk(500))
        {
            var tags = tagIds.Distinct().ToList();
            var existing = await db.FriendTagLinks.AsNoTracking()
                .Where(l => chunk.Contains(l.FriendId) && tags.Contains(l.TagId))
                .Select(l => new { l.FriendId, l.TagId })
                .ToListAsync(ct);
            var have = existing.Select(x => (x.FriendId, x.TagId)).ToHashSet();
            var rows = (from f in chunk from t in tags where !have.Contains((f, t))
                        select new FriendTagLinkEntity { FriendId = f, TagId = t, Source = source, CreatedAt = nowUtc }).ToList();
            if (rows.Count == 0) continue;

            db.FriendTagLinks.AddRange(rows);
            try
            {
                await db.SaveChangesAsync(ct);
                added += rows.Count;
            }
            catch (DbUpdateException)
            {
                // 同時有別的請求也在貼同一個標籤：放掉這批，一筆一筆重來（已經有的跳過）
                foreach (var r in rows) db.Entry(r).State = EntityState.Detached;
                foreach (var r in rows)
                {
                    if (await db.FriendTagLinks.AnyAsync(l => l.FriendId == r.FriendId && l.TagId == r.TagId, ct)) continue;
                    db.FriendTagLinks.Add(r);
                    try { await db.SaveChangesAsync(ct); added++; }
                    catch (DbUpdateException) { }
                    db.Entry(r).State = EntityState.Detached;
                }
                continue;
            }
            foreach (var r in rows) db.Entry(r).State = EntityState.Detached;
        }
        return added;
    }
}

/// <summary>自動貼標規則怎麼比對</summary>
public static class TagRuleMatcher
{
    public const int MaxValueLength = 300;

    public static bool Matches(AutoTagTrigger trigger, string? ruleValue, KeywordMatch match, string? value) => trigger switch
    {
        AutoTagTrigger.Follow => true,
        AutoTagTrigger.Postback => value is not null && string.Equals(ruleValue, value, StringComparison.Ordinal),
        AutoTagTrigger.Keyword => value is not null && !string.IsNullOrWhiteSpace(ruleValue) && (match == KeywordMatch.Exact
            ? string.Equals(value.Trim(), ruleValue.Trim(), StringComparison.OrdinalIgnoreCase)
            : value.Contains(ruleValue.Trim(), StringComparison.OrdinalIgnoreCase)),
        _ => false
    };

    public static string Describe(AutoTagTrigger trigger, string? value, KeywordMatch match) => trigger switch
    {
        AutoTagTrigger.Follow => "加入好友（含解除封鎖）時",
        AutoTagTrigger.Postback => $"點了圖文選單上資料為「{value}」的區塊",
        AutoTagTrigger.Keyword => match == KeywordMatch.Exact ? $"傳了「{value}」" : $"傳的訊息裡有「{value}」",
        _ => trigger.ToString()
    };
}

/// <summary>讀好友身上的標籤（好友名單、分眾預覽用）</summary>
public static class FriendTagReader
{
    public static async Task<Dictionary<Guid, List<Application.Friends.TagChip>>> LoadAsync(ApplicationDbContext db, IReadOnlyCollection<Guid> friendIds,
        CancellationToken ct)
    {
        var result = new Dictionary<Guid, List<Application.Friends.TagChip>>();
        foreach (var chunk in friendIds.Distinct().Chunk(500))
        {
            var rows = await (from l in db.FriendTagLinks.AsNoTracking()
                              join t in db.FriendTags.AsNoTracking() on l.TagId equals t.Id
                              where chunk.Contains(l.FriendId)
                              select new { l.FriendId, t.Id, t.Name, t.Color }).ToListAsync(ct);
            foreach (var g in rows.GroupBy(r => r.FriendId))
                result[g.Key] = g.OrderBy(x => x.Name, StringComparer.Ordinal).Select(x => new Application.Friends.TagChip(x.Id, x.Name, x.Color)).ToList();
        }
        return result;
    }
}
