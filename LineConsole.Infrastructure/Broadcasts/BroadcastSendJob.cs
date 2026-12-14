using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using LineConsole.Application.Broadcasts;
using LineConsole.Application.Common.Interfaces;
using LineConsole.Application.Common.Models;
using LineConsole.Application.Exceptions;
using LineConsole.Application.Infrastructure.Interfaces;
using LineConsole.Application.Jobs;
using LineConsole.Application.LineOfficialAccounts.Interfaces;
using LineConsole.Domain.Entities;
using LineConsole.Infrastructure.Data;
using LineConsole.Infrastructure.Data.EfEntities.Broadcasts;
using LineConsole.Infrastructure.Tags;
using Microsoft.EntityFrameworkCore;

namespace LineConsole.Infrastructure.Broadcasts;

/// <summary>
/// 發送一則推播（預約時間到了由背景工作佇列叫起來）：
/// 1. 第一次執行：把網址換成追蹤連結、算出收件人（發送當下符合分眾的追蹤中好友），切成每批 500 人，每批一把重試金鑰，全部存起來。
/// 2. 一批一批送：成功（或 LINE 回 409「這把金鑰送過了」）就記下來；暫時失敗（429 太頻繁、5xx、連不上）丟例外，佇列稍後重試，
///    已經送出的批次不會再送，沒送出的批次用同一把金鑰重送，好友不會收到兩次。
/// 3. LINE 說「本月則數用完」或訊息格式錯：剩下的批次都標失敗，不再重試。
/// 有設定「點了連結貼標籤」時改成一位一位發（push），每個人的連結帶自己的簽章，才知道是誰點的；則數跟 multicast 一樣。
/// </summary>
public sealed class BroadcastSendJob : IJobHandler
{
    public const string JobType = "broadcast.send";
    public const int BatchSize = 500;

    /// <summary>個人連結一位一位發：每批 100 人，進度存得比較勤</summary>
    public const int PersonalBatchSize = 100;

    /// <summary>重試間隔 30 秒起每次加倍（最多 1 小時），8 次大約 1 小時內，在 LINE 重試金鑰的 24 小時有效期內</summary>
    public const int MaxAttempts = 8;

    public sealed record Payload(Guid BroadcastId, Guid Token);

    private readonly ApplicationDbContext _db;
    private readonly ILineOfficialAccountRepository _accounts;
    private readonly ILineClient _line;
    private readonly IPublicUrl _url;
    private readonly TimeProvider _time;

    public BroadcastSendJob(ApplicationDbContext db, ILineOfficialAccountRepository accounts, ILineClient line, IPublicUrl url, TimeProvider time)
    {
        _db = db;
        _accounts = accounts;
        _line = line;
        _url = url;
        _time = time;
    }

    public string Type => JobType;

    private DateTime Now => _time.GetUtcNow().UtcDateTime;

    public async Task HandleAsync(JobContext context, CancellationToken ct)
    {
        var payload = JsonSerializer.Deserialize<Payload>(context.Payload, LineMessages.Json)
                      ?? throw new PermanentJobException("工作內容不正確");
        var b = await _db.Broadcasts.FirstOrDefaultAsync(x => x.Id == payload.BroadcastId, ct);
        // 刪掉了、取消了、改了預約時間（金鑰換了）：這個工作作廢
        if (b is null || b.ScheduleToken != payload.Token)
            return;

        if (b.Status == BroadcastStatus.Scheduled)
        {
            // 條件更新：跟「取消預約」同時發生時只有一邊會成功
            var claimed = await _db.Broadcasts
                .Where(x => x.Id == b.Id && x.Status == BroadcastStatus.Scheduled && x.ScheduleToken == payload.Token)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, BroadcastStatus.Sending).SetProperty(x => x.StartedAt, Now), ct);
            if (claimed == 0)
                return;
            await _db.Entry(b).ReloadAsync(ct);
        }
        else if (b.Status != BroadcastStatus.Sending)
        {
            return;   // 已經發完
        }

        if (!await _db.LineOfficialAccounts.AnyAsync(a => a.Id == b.AccountId, ct))
            throw new PermanentJobException("官方帳號已經解除綁定");
        // 平台管理員停用的店家：還沒開始發的不發；發到一半的停在這裡，沒發出去的算失敗
        if (await _db.LineOfficialAccounts.AnyAsync(a => a.Id == b.AccountId && _db.Workspaces.Any(w => w.Id == a.WorkspaceId && w.DisabledAt != null), ct))
        {
            await _db.BroadcastBatches.Where(x => x.BroadcastId == b.Id && x.Status == BroadcastBatchStatus.Pending)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, BroadcastBatchStatus.Failed).SetProperty(x => x.Error, "店家已被暫停使用"), ct);
            await FinishAsync(b, "店家已被 LineConsole 暫停使用，這則推播沒有發出", ct);
            return;
        }
        var token = await _accounts.GetAccessTokenAsync(b.AccountId, ct);

        if (!await _db.BroadcastBatches.AnyAsync(x => x.BroadcastId == b.Id, ct))
        {
            var failure = await PrepareAsync(b, ct);
            if (failure is not null)
            {
                await FinishAsync(b, failure, ct);
                return;
            }
        }

        var endpoint = b.Audience == BroadcastAudience.All ? "/v2/bot/message/broadcast" : "/v2/bot/message/multicast";
        var messages = JsonDocument.Parse(b.LinePayload!).RootElement;
        var batches = await _db.BroadcastBatches.Where(x => x.BroadcastId == b.Id && x.Status == BroadcastBatchStatus.Pending)
            .OrderBy(x => x.Number).ToListAsync(ct);

        foreach (var batch in batches)
        {
            var sent = batch.RecipientCount;
            try
            {
                // LINE 回 409（這把重試金鑰已經收過：上次其實送出去了，只是沒收到回應）不會丟例外，直接算成功
                if (b.PersonalLinks)
                {
                    var (done, failure) = await SendPersonalAsync(b, batch, token, ct);
                    if (done == 0 && failure is not null)
                    {
                        // 這批一個都送不出去：多半是訊息本身的問題，後面也不用試了
                        await FailRemainingAsync(b, failure, ct);
                        await FinishAsync(b, failure, ct);
                        throw new PermanentJobException(failure);
                    }
                    sent = done;
                    batch.Error = failure;
                }
                else
                {
                    object body = b.Audience == BroadcastAudience.All
                        ? new { messages }
                        : new { to = JsonSerializer.Deserialize<string[]>(batch.UserIds), messages };
                    await _line.SendAsync(HttpMethod.Post, endpoint, token, body, RetryHeader(batch.RetryKey), ct: ct);
                }
            }
            catch (LineApiException ex) when (IsPermanent(ex, out var reason))
            {
                await FailRemainingAsync(b, reason, ct);
                await FinishAsync(b, reason, ct);
                if (ex.StatusCode == HttpStatusCode.TooManyRequests)
                    return;   // 則數用完是店家方案的問題，工作本身沒壞，不用標成失敗
                throw new PermanentJobException(reason);
            }
            catch (Exception ex) when (ex is LineApiException or HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
            {
                // 暫時性的錯誤：最後一次也失敗的話，剩下的標失敗，讓店家知道
                if (context.IsLastAttempt)
                {
                    var reason = "LINE 一直沒有回應，重試多次仍然失敗：" + (ex is LineApiException le ? LineErrorText.Of(le) : ex.Message);
                    await FailRemainingAsync(b, reason, ct);
                    await FinishAsync(b, reason, ct);
                }
                else
                {
                    b.LastError = "暫時無法發送，稍後自動重試";
                    await _db.SaveChangesAsync(ct);
                }
                throw;
            }

            // 已經送到 LINE 了，接下來的事不要被取消打斷（不然重開機後會以為沒送，雖然金鑰會擋，但數字會錯）
            batch.Status = BroadcastBatchStatus.Sent;
            batch.SentAt = Now;
            b.SentCount += sent;
            b.LastError = null;
            await _db.SaveChangesAsync(CancellationToken.None);
        }

        await FinishAsync(b, null, ct);
    }

    private static Dictionary<string, string> RetryHeader(Guid key) => new() { ["X-Line-Retry-Key"] = key.ToString() };

    /// <summary>
    /// 個人連結：這批的人一位一位發，連結換成各自的。
    /// 某個人送不到（LINE 回 400，例如已經封鎖）就跳過，繼續送下一位；回傳送出幾位、最後一個送不到的原因。
    /// 暫時性的錯誤直接丟出去，整批稍後重送（送過的人 LINE 認得金鑰，不會收到兩次）。
    /// </summary>
    private async Task<(int Done, string? Failure)> SendPersonalAsync(BroadcastEntity b, BroadcastBatchEntity batch, string token, CancellationToken ct)
    {
        var users = JsonSerializer.Deserialize<string[]>(batch.UserIds) ?? [];
        var friendIds = await _db.LineFriends.AsNoTracking()
            .Where(f => f.AccountId == b.AccountId && users.Contains(f.LineUserId))
            .ToDictionaryAsync(f => f.LineUserId, f => f.Id, ct);
        int done = 0, skipped = 0;
        string? failure = null;
        foreach (var userId in users)
        {
            var link = friendIds.TryGetValue(userId, out var friendId) ? "/" + ClickToken.Create(b.ClickSecret!, friendId) : "";
            using var messages = JsonDocument.Parse(b.LinePayload!.Replace(ClickToken.Placeholder, link, StringComparison.Ordinal));
            try
            {
                await _line.SendAsync(HttpMethod.Post, "/v2/bot/message/push", token, new { to = userId, messages = messages.RootElement },
                    RetryHeader(ClickToken.RetryKey(batch.RetryKey, userId)), ct: ct);
                done++;
            }
            catch (LineApiException ex) when (ex.StatusCode == HttpStatusCode.BadRequest)
            {
                skipped++;
                failure = $"{skipped} 位沒送到：" + LineErrorText.Of(ex);
            }
        }
        return (done, failure is null ? null : failure.Length > 500 ? failure[..500] : failure);
    }

    /// <summary>產生追蹤連結、送給 LINE 的訊息、收件人批次。回傳錯誤原因代表發不出去</summary>
    private async Task<string?> PrepareAsync(BroadcastEntity b, CancellationToken ct)
    {
        var items = BroadcastService.Read(b.Messages);
        List<MessageItem> messages;
        try
        {
            messages = LineMessages.Normalize(items);
        }
        catch (AppException ex)
        {
            return ex.Message;
        }

        var links = new Dictionary<string, string>(StringComparer.Ordinal);
        var urls = b.TrackClicks ? LineMessages.Urls(messages).Where(u => u.Length <= 1000).ToList() : [];
        // 要知道誰點了：訊息裡有網址才需要一位一位發
        b.PersonalLinks = b.ClickTagId is not null && urls.Count > 0;
        if (b.PersonalLinks)
            b.ClickSecret = ClickToken.NewSecret();
        if (b.TrackClicks)
        {
            foreach (var url in urls)
            {
                var code = NewCode();
                _db.TrackedLinks.Add(new TrackedLinkEntity
                {
                    Id = Guid.NewGuid(), AccountId = b.AccountId, BroadcastId = b.Id, Code = code, Url = url, CreatedAt = Now
                });
                links[url] = $"{_url.BaseUrl}/r/{code}" + (b.PersonalLinks ? ClickToken.Placeholder : "");
            }
        }
        b.LinePayload = LineMessages.Build(messages, id => $"{_url.BaseUrl}/media/{id}", url => links.GetValueOrDefault(url, url))
            .ToJsonString(LineMessages.Json);

        if (b.PersonalLinks)
        {
            // 一位一位發：全部好友＝名單上追蹤中的好友（LINE 上還沒匯入的人收不到）
            List<string> users;
            if (b.Audience == BroadcastAudience.All)
            {
                users = await _db.LineFriends.AsNoTracking().Where(f => f.AccountId == b.AccountId && f.Status == LineFriendStatus.Following)
                    .OrderBy(f => f.Id).Select(f => f.LineUserId).ToListAsync(ct);
            }
            else
            {
                var segment = b.SegmentId is null ? null : await _db.Segments.AsNoTracking().FirstOrDefaultAsync(s => s.Id == b.SegmentId, ct);
                if (segment is null)
                    return "要發送的分眾已經被刪除";
                users = await SegmentFilter.Apply(_db, b.AccountId, SegmentFilter.Deserialize(segment.Conditions), Now)
                    .OrderBy(f => f.Id).Select(f => f.LineUserId).ToListAsync(ct);
            }
            if (users.Count == 0)
                return b.Audience == BroadcastAudience.All ? "名單上沒有追蹤中的好友" : "發送時沒有符合這個分眾的好友";
            AddBatches(b, users, PersonalBatchSize);
        }
        else if (b.Audience == BroadcastAudience.All)
        {
            // 發給全部好友：一次請 LINE 廣播；人數用我們名單上追蹤中的好友估計
            b.RecipientCount = await _db.LineFriends.CountAsync(f => f.AccountId == b.AccountId && f.Status == LineFriendStatus.Following, ct);
            _db.BroadcastBatches.Add(new BroadcastBatchEntity
            {
                Id = Guid.NewGuid(), BroadcastId = b.Id, Number = 1, RecipientCount = b.RecipientCount, RetryKey = Guid.NewGuid()
            });
        }
        else
        {
            var segment = b.SegmentId is null ? null : await _db.Segments.AsNoTracking().FirstOrDefaultAsync(s => s.Id == b.SegmentId, ct);
            if (segment is null)
                return "要發送的分眾已經被刪除";
            var users = await SegmentFilter.Apply(_db, b.AccountId, SegmentFilter.Deserialize(segment.Conditions), Now)
                .OrderBy(f => f.Id).Select(f => f.LineUserId).ToListAsync(ct);
            if (users.Count == 0)
                return "發送時沒有符合這個分眾的好友";
            AddBatches(b, users, BatchSize);
        }

        await _db.SaveChangesAsync(ct);
        return null;
    }

    private void AddBatches(BroadcastEntity b, List<string> users, int size)
    {
        b.RecipientCount = users.Count;
        var number = 0;
        foreach (var chunk in users.Chunk(size))
        {
            _db.BroadcastBatches.Add(new BroadcastBatchEntity
            {
                Id = Guid.NewGuid(), BroadcastId = b.Id, Number = ++number, UserIds = JsonSerializer.Serialize(chunk),
                RecipientCount = chunk.Length, RetryKey = Guid.NewGuid()
            });
        }
    }

    private async Task FailRemainingAsync(BroadcastEntity b, string reason, CancellationToken ct)
    {
        var error = reason.Length > 500 ? reason[..500] : reason;
        await _db.BroadcastBatches.Where(x => x.BroadcastId == b.Id && x.Status == BroadcastBatchStatus.Pending)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, BroadcastBatchStatus.Failed).SetProperty(x => x.Error, error), CancellationToken.None);
    }

    private async Task FinishAsync(BroadcastEntity b, string? error, CancellationToken ct)
    {
        // 每一批不是送出就是標失敗了：沒送到的＝收件人－送出（一位一位發時，個別送不到的也算進來）
        b.FailedCount = Math.Max(0, b.RecipientCount - b.SentCount);
        if (error is null && b.FailedCount > 0 && b.PersonalLinks)
            error = await _db.BroadcastBatches.AsNoTracking().Where(x => x.BroadcastId == b.Id && x.Error != null)
                .OrderByDescending(x => x.Number).Select(x => x.Error).FirstOrDefaultAsync(CancellationToken.None);
        b.Status = b.SentCount > 0 ? BroadcastStatus.Sent : BroadcastStatus.Failed;
        b.CompletedAt = Now;
        b.LastError = error is null ? null : error.Length > 500 ? error[..500] : error;
        b.UpdatedAt = Now;
        await _db.SaveChangesAsync(CancellationToken.None);
    }

    /// <summary>重試也不會成功的錯誤：訊息格式錯、token 失效、沒有權限、本月則數用完</summary>
    private static bool IsPermanent(LineApiException ex, out string reason)
    {
        reason = ex.StatusCode switch
        {
            HttpStatusCode.BadRequest => "LINE 不接受這則訊息：" + LineErrorText.Of(ex),
            HttpStatusCode.Unauthorized => LineErrorText.TokenRejected,
            HttpStatusCode.Forbidden => "這個官方帳號沒有權限發送：" + LineErrorText.Of(ex),
            HttpStatusCode.TooManyRequests when LineErrorText.IsMonthlyLimit(ex) => "本月 LINE 的訊息則數用完了，沒送出的部分請下個月再發，或到 LINE 官方帳號後台升級方案",
            _ => ""
        };
        return reason.Length > 0;
    }

    /// <summary>短網址代碼：10 碼英數（大約 59 位元，猜不到）</summary>
    private static string NewCode()
    {
        const string chars = "abcdefghijkmnopqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        return string.Create(10, 0, (span, _) =>
        {
            for (var i = 0; i < span.Length; i++) span[i] = chars[RandomNumberGenerator.GetInt32(chars.Length)];
        });
    }
}
