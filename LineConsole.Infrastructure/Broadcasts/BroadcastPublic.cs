using LineConsole.Application.Broadcasts;
using LineConsole.Infrastructure.Data;
using LineConsole.Infrastructure.Media;
using Microsoft.EntityFrameworkCore;

namespace LineConsole.Infrastructure.Broadcasts;

/// <summary>
/// 不用登入的兩個入口：LINE 來抓推播圖片（/media/{id}）、好友點追蹤連結（/r/{code}）。
/// 圖片的 ID 是亂數，猜不到；連結代碼 10 碼，也猜不到。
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
    private readonly TimeProvider _time;

    public BroadcastPublic(ApplicationDbContext db, IMediaStore media, TimeProvider time)
    {
        _db = db;
        _media = media;
        _time = time;
    }

    public Task<(byte[] Data, string ContentType)?> GetImageAsync(Guid imageId, CancellationToken ct = default) => _media.GetAsync(imageId, ct);

    public async Task<string?> ClickAsync(string code, string? userAgent, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(code) || code.Length > 16)
            return null;
        var link = await _db.TrackedLinks.AsNoTracking().Where(l => l.Code == code).Select(l => new { l.Id, l.Url }).FirstOrDefaultAsync(ct);
        if (link is null)
            return null;

        if (!IsBot(userAgent))
        {
            var now = _time.GetUtcNow().UtcDateTime;
            await _db.TrackedLinks.Where(l => l.Id == link.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(l => l.Clicks, l => l.Clicks + 1).SetProperty(l => l.LastClickedAt, now), ct);
        }
        return link.Url;
    }

    public static bool IsBot(string? userAgent) =>
        string.IsNullOrWhiteSpace(userAgent) || BotMarkers.Any(m => userAgent.Contains(m, StringComparison.OrdinalIgnoreCase));
}
