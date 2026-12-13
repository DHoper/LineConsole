using LineConsole.Application.Broadcasts;
using LineConsole.Application.Tags;
using LineConsole.Infrastructure.Data;
using LineConsole.Infrastructure.Data.EfEntities.Broadcasts;
using LineConsole.Infrastructure.Data.EfEntities.Tags;
using LineConsole.Infrastructure.Media;
using LineConsole.Infrastructure.Tags;
using Microsoft.EntityFrameworkCore;

namespace LineConsole.Infrastructure.Broadcasts;

/// <summary>
/// 不用登入的兩個入口：LINE 來抓推播圖片（/media/{id}）、好友點追蹤連結（/r/{code}，個人連結是 /r/{code}/{token}）。
/// 圖片的 ID 是亂數，猜不到；連結代碼 10 碼，也猜不到；個人連結的 token 有簽章，改不出別人的。
/// </summary>
public sealed class BroadcastPublic : IBroadcastPublic
{
    /// <summary>
    /// 會自己去開網址的程式：LINE 產生連結預覽時會先抓一次（facebookexternalhit/line-poker），各種爬蟲也會。
    /// 這些不算好友點擊。
    /// </summary>
    private static readonly string[] BotMarkers = ["bot", "crawler", "spider", "facebookexternalhit", "line-poker", "preview", "curl", "wget", "python-requests"];

    private readonly ApplicationDbContext _db;
    private readonly IMediaStore _media;
    private readonly ISegmentMenuSync _menuSync;
    private readonly TimeProvider _time;

    public BroadcastPublic(ApplicationDbContext db, IMediaStore media, ISegmentMenuSync menuSync, TimeProvider time)
    {
        _db = db;
        _media = media;
        _menuSync = menuSync;
        _time = time;
    }

    public Task<(byte[] Data, string ContentType)?> GetImageAsync(Guid imageId, CancellationToken ct = default) => _media.GetAsync(imageId, ct);

    public async Task<string?> ClickAsync(string code, string? token, string? userAgent, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(code) || code.Length > 16)
            return null;
        var link = await _db.TrackedLinks.AsNoTracking().Where(l => l.Code == code)
            .Select(l => new { l.Id, l.Url, l.AccountId, l.BroadcastId }).FirstOrDefaultAsync(ct);
        if (link is null)
            return null;

        if (!IsBot(userAgent))
        {
            var now = _time.GetUtcNow().UtcDateTime;
            await _db.TrackedLinks.Where(l => l.Id == link.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(l => l.Clicks, l => l.Clicks + 1).SetProperty(l => l.LastClickedAt, now), ct);
            if (token is not null)
                await RecordClickerAsync(link.Id, link.AccountId, link.BroadcastId, token, now, ct);
        }
        return link.Url;   // token 不對也照樣轉過去：好友只是想看網頁
    }

    /// <summary>個人連結：記下是誰點的（同一人同一個連結只記一次），貼上推播設定的標籤</summary>
    private async Task RecordClickerAsync(Guid linkId, Guid accountId, Guid broadcastId, string token, DateTime now, CancellationToken ct)
    {
        var broadcast = await _db.Broadcasts.AsNoTracking().Where(b => b.Id == broadcastId)
            .Select(b => new { b.ClickSecret, b.ClickTagId }).FirstOrDefaultAsync(ct);
        if (broadcast?.ClickSecret is null || ClickToken.Verify(broadcast.ClickSecret, token) is not { } friendId)
            return;
        if (!await _db.LineFriends.AnyAsync(f => f.Id == friendId && f.AccountId == accountId, ct))
            return;

        if (!await _db.TrackedLinkClicks.AnyAsync(c => c.LinkId == linkId && c.FriendId == friendId, ct))
        {
            var click = new TrackedLinkClickEntity { Id = Guid.NewGuid(), BroadcastId = broadcastId, LinkId = linkId, FriendId = friendId, ClickedAt = now };
            _db.TrackedLinkClicks.Add(click);
            try
            {
                await _db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException)
            {
                // 同一個人連點兩下：另一個請求已經記了
            }
            _db.Entry(click).State = EntityState.Detached;
        }

        // 標籤可能已經被刪掉（外鍵會變空的）；已經有這個標籤的跳過
        if (broadcast.ClickTagId is { } tagId && await _db.FriendTags.AnyAsync(t => t.Id == tagId && t.AccountId == accountId, ct)
            && await FriendTagWriter.AddAsync(_db, [friendId], [tagId], FriendTagSources.Click, now, ct) > 0)
            await _menuSync.RequestIfNeededAsync(accountId, ct);
    }

    public static bool IsBot(string? userAgent) =>
        string.IsNullOrWhiteSpace(userAgent) || BotMarkers.Any(m => userAgent.Contains(m, StringComparison.OrdinalIgnoreCase));
}
