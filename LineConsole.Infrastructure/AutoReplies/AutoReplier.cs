using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Channels;
using LineConsole.Application.AutoReplies;
using LineConsole.Application.Broadcasts;
using LineConsole.Application.Common.Interfaces;
using LineConsole.Application.Exceptions;
using LineConsole.Application.Friends;
using LineConsole.Application.Infrastructure.Interfaces;
using LineConsole.Application.LineOfficialAccounts.Interfaces;
using LineConsole.Application.Tags;
using LineConsole.Domain.Entities;
using LineConsole.Infrastructure.AutoReplies.Ai;
using LineConsole.Infrastructure.Broadcasts;
using LineConsole.Infrastructure.Data;
using LineConsole.Infrastructure.Data.EfEntities.AutoReplies;
using LineConsole.Infrastructure.Data.EfEntities.Tags;
using LineConsole.Infrastructure.Tags;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace LineConsole.Infrastructure.AutoReplies;

/// <summary>用 LINE 的回覆 API 回訊息（回覆不算 LINE 的訊息則數，免費）</summary>
public sealed class LineReplySender
{
    /// <summary>LINE 的回覆 token 大約 1 分鐘內有效；留一點餘裕</summary>
    public static readonly TimeSpan ReplyWindow = TimeSpan.FromSeconds(50);

    private readonly ILineClient _line;
    private readonly IPublicUrl _url;

    public LineReplySender(ILineClient line, IPublicUrl url)
    {
        _line = line;
        _url = url;
    }

    public JsonArray Build(List<MessageItem> messages) =>
        LineMessages.Build(messages, id => $"{_url.BaseUrl}/media/{id}", url => url);

    /// <summary>送出回覆；失敗回傳給店家看的原因（成功回傳 null）</summary>
    public async Task<string?> ReplyAsync(string accessToken, string replyToken, JsonArray messages, CancellationToken ct)
    {
        try
        {
            await _line.SendAsync(HttpMethod.Post, "/v2/bot/message/reply", accessToken, new JsonObject { ["replyToken"] = replyToken, ["messages"] = messages }, ct: ct);
            return null;
        }
        catch (LineApiException ex)
        {
            return ex.StatusCode switch
            {
                HttpStatusCode.BadRequest when (ex.ParsedMessage ?? ex.ResponseContent).Contains("reply token", StringComparison.OrdinalIgnoreCase)
                    => "LINE 的回覆期限（約 1 分鐘）已過或已經回過了",
                HttpStatusCode.Unauthorized => LineErrorText.TokenRejected,
                _ => $"LINE 不接受這則回覆：{LineErrorText.Of(ex)}"
            };
        }
    }

    /// <summary>讓好友看到「輸入中…」（AI 在想的時候）。失敗不影響回覆</summary>
    public async Task ShowLoadingAsync(string accessToken, string lineUserId, CancellationToken ct)
    {
        try
        {
            await _line.SendAsync(HttpMethod.Post, "/v2/bot/chat/loading/start", accessToken, new { chatId = lineUserId, loadingSeconds = 20 }, ct: ct);
        }
        catch (LineApiException)
        {
        }
    }
}

/// <summary>
/// 收到好友事件時決定怎麼回：
/// 1. 加入好友 → 歡迎訊息。
/// 2. 文字訊息 → 關鍵字回覆（由上到下第一條符合的；也可以順便貼標籤）。
/// 3. 沒有符合的關鍵字 → AI 客服（有開、有額度、這位客人沒有狂傳；可以設定只在營業時間外）：先排隊，背景服務去問 AI 再回覆。
/// 4. 都沒有 → 營業時間外回覆（同一位客人 3 小時內只回一次）。
/// LINE 重送的事件、太舊的事件（回覆 token 過期）都不回。
/// </summary>
public sealed class AutoReplier : IAutoReplier
{
    public static readonly TimeSpan AwayCooldown = TimeSpan.FromHours(3);

    private readonly ApplicationDbContext _db;
    private readonly ILineOfficialAccountRepository _accounts;
    private readonly LineReplySender _sender;
    private readonly ISegmentMenuSync _menuSync;
    private readonly IAiResponder _ai;
    private readonly AiQuota _quota;
    private readonly AiOptions _options;
    private readonly AiReplySignal _signal;
    private readonly TimeProvider _time;
    private readonly TimeZoneInfo _zone;
    private readonly ILogger<AutoReplier> _logger;

    public AutoReplier(ApplicationDbContext db, ILineOfficialAccountRepository accounts, LineReplySender sender, ISegmentMenuSync menuSync,
        IAiResponder ai, AiQuota quota, AiOptions options, AiReplySignal signal, TimeProvider time, ReportingTimeZone zone, ILogger<AutoReplier> logger)
    {
        _db = db;
        _accounts = accounts;
        _sender = sender;
        _menuSync = menuSync;
        _ai = ai;
        _quota = quota;
        _options = options;
        _signal = signal;
        _time = time;
        _zone = zone.Zone;
        _logger = logger;
    }

    private DateTime Now => _time.GetUtcNow().UtcDateTime;

    public async Task HandleAsync(LineWebhookEvent e, LineFriend friend, bool followChanged, CancellationToken ct = default)
    {
        if (e.EventType == "follow" && !followChanged) return;
        if (e.EventType is not ("follow" or "message")) return;
        // 平台管理員停用的店家：不自動回覆
        if (await _db.LineOfficialAccounts.AnyAsync(a => a.Id == e.LineOfficialAccountId
                && _db.Workspaces.Any(w => w.Id == a.WorkspaceId && w.DisabledAt != null), ct))
            return;

        using var doc = JsonDocument.Parse(e.Payload);
        var root = doc.RootElement;
        var replyToken = Str(root, "replyToken");
        if (string.IsNullOrEmpty(replyToken)) return;
        if (e.IsRedelivery || Now - e.OccurredAt > LineReplySender.ReplyWindow)
        {
            // 匯入歷史、當機後補處理的舊事件：回覆 token 已經不能用了
            _logger.LogDebug("事件 {EventId} 太舊或是重送，不自動回覆", e.WebhookEventId);
            return;
        }

        var settings = await _db.AutoReplySettings.AsNoTracking().FirstOrDefaultAsync(s => s.AccountId == e.LineOfficialAccountId, ct);

        if (e.EventType == "follow")
        {
            if (settings is { WelcomeEnabled: true })
                await SendAsync(e, friend, replyToken, AutoReplyKind.Welcome, AutoReplyService.Messages(settings.WelcomeMessages), null, null, ct);
            return;
        }

        string? text = null;
        if (root.TryGetProperty("message", out var message) && Str(message, "type") == "text")
            text = Str(message, "text");

        if (text is not null)
        {
            var rules = await _db.AutoReplyRules.AsNoTracking()
                .Where(r => r.AccountId == e.LineOfficialAccountId && r.Enabled)
                .OrderBy(r => r.SortOrder).ThenBy(r => r.CreatedAt)
                .ToListAsync(ct);
            var rule = rules.FirstOrDefault(r => KeywordMatcher.Matches(JsonSerializer.Deserialize<List<string>>(r.Keywords, LineMessages.Json) ?? [], r.Match, text));
            if (rule is not null)
            {
                await SendAsync(e, friend, replyToken, AutoReplyKind.Keyword, AutoReplyService.Messages(rule.Messages), rule, text, ct);
                await _db.AutoReplyRules.Where(r => r.Id == rule.Id)
                    .ExecuteUpdateAsync(s => s.SetProperty(r => r.HitCount, r => r.HitCount + 1).SetProperty(r => r.LastHitAt, Now), ct);
                await AddTagsAsync(e.LineOfficialAccountId, friend.Id, AutoReplyService.Ids(rule.TagIds), ct);
                return;
            }
        }
        if (settings is null) return;

        var hours = BusinessHoursRules.Deserialize(settings.BusinessHours);
        var open = BusinessHoursRules.IsOpen(hours, TimeZoneInfo.ConvertTimeFromUtc(Now, _zone));

        if (text is not null && settings.AiEnabled && _ai.IsAvailable && settings.AiKnowledge.Length > 0 && !(settings.AiOutsideHoursOnly && open)
            && await TryQueueAiAsync(e, friend, replyToken, text, ct))
            return;

        if (settings.AwayEnabled && !open && !await RecentlyAwayAsync(friend.Id, ct))
            await SendAsync(e, friend, replyToken, AutoReplyKind.Away, AutoReplyService.Messages(settings.AwayMessages), null, text, ct);
    }

    /// <summary>排進 AI 回覆佇列。額度用完、這位客人一小時內問太多次就不排（改走營業時間外回覆）</summary>
    private async Task<bool> TryQueueAiAsync(LineWebhookEvent e, LineFriend friend, string replyToken, string text, CancellationToken ct)
    {
        var workspaceId = await _db.LineOfficialAccounts.Where(a => a.Id == e.LineOfficialAccountId).Select(a => a.WorkspaceId).FirstAsync(ct);
        string? skip = null;
        if (!await _quota.HasRoomAsync(workspaceId, ct))
            skip = "這個月的 AI 回覆次數已經用完";
        else
        {
            var since = Now.AddHours(-1);
            var recent = await _db.AutoReplyLogs.CountAsync(l => l.FriendId == friend.Id && l.Kind == AutoReplyKind.Ai
                                                                 && l.Status != AutoReplyStatus.Skipped && l.CreatedAt >= since, ct);
            if (recent >= _options.PerFriendHourlyLimit)
                skip = $"同一位客人一小時內最多 AI 回覆 {_options.PerFriendHourlyLimit} 次";
        }

        _db.AutoReplyLogs.Add(new AutoReplyLogEntity
        {
            Id = Guid.NewGuid(),
            AccountId = e.LineOfficialAccountId,
            FriendId = friend.Id,
            Kind = AutoReplyKind.Ai,
            Status = skip is null ? AutoReplyStatus.Pending : AutoReplyStatus.Skipped,
            IncomingText = AutoReplyText.Truncate(text, 1000),
            Error = skip,
            ReplyToken = skip is null ? replyToken : null,
            EventAt = e.OccurredAt,
            CreatedAt = Now,
            CompletedAt = skip is null ? null : Now
        });
        await _db.SaveChangesAsync(ct);
        if (skip is not null) return false;
        _signal.Notify();
        return true;
    }

    private async Task<bool> RecentlyAwayAsync(Guid friendId, CancellationToken ct)
    {
        var since = Now - AwayCooldown;
        return await _db.AutoReplyLogs.AnyAsync(l => l.FriendId == friendId && l.Kind == AutoReplyKind.Away && l.Status == AutoReplyStatus.Sent && l.CreatedAt >= since, ct);
    }

    private async Task SendAsync(LineWebhookEvent e, LineFriend friend, string replyToken, AutoReplyKind kind, List<MessageItem> messages,
        AutoReplyRuleEntity? rule, string? incoming, CancellationToken ct)
    {
        if (messages.Count == 0) return;
        var personalized = AutoReplyText.Personalize(messages, friend.DisplayName);
        var token = await _accounts.GetAccessTokenAsync(e.LineOfficialAccountId, ct);
        var error = await _sender.ReplyAsync(token, replyToken, _sender.Build(personalized), ct);
        if (error is not null)
            _logger.LogWarning("自動回覆（{Kind}）失敗：{Error}", kind, error);

        _db.AutoReplyLogs.Add(new AutoReplyLogEntity
        {
            Id = Guid.NewGuid(),
            AccountId = e.LineOfficialAccountId,
            FriendId = friend.Id,
            Kind = kind,
            Status = error is null ? AutoReplyStatus.Sent : AutoReplyStatus.Failed,
            RuleId = rule?.Id,
            RuleName = rule?.Name,
            IncomingText = AutoReplyText.Truncate(incoming, 1000),
            ReplyText = AutoReplyText.Truncate(LineMessages.Preview(personalized), 2000),
            Error = AutoReplyText.Truncate(error, 500),
            EventAt = e.OccurredAt,
            CreatedAt = Now,
            CompletedAt = Now
        });
        await _db.SaveChangesAsync(ct);
    }

    private async Task AddTagsAsync(Guid accountId, Guid friendId, List<Guid> tagIds, CancellationToken ct)
    {
        if (tagIds.Count == 0) return;
        // 標籤可能已經被刪掉：只貼還在的
        var existing = await _db.FriendTags.AsNoTracking().Where(t => t.AccountId == accountId && tagIds.Contains(t.Id)).Select(t => t.Id).ToListAsync(ct);
        if (await FriendTagWriter.AddAsync(_db, [friendId], existing, FriendTagSources.Rule, Now, ct) > 0)
            await _menuSync.RequestIfNeededAsync(accountId, ct);
    }

    internal static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}

/// <summary>「有新的 AI 回覆在排隊」的訊號</summary>
public sealed class AiReplySignal
{
    private readonly Channel<bool> _signal = Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });

    public void Notify() => _signal.Writer.TryWrite(true);

    internal ChannelReader<bool> Reader => _signal.Reader;
}

/// <summary>
/// 處理排隊中的 AI 回覆：一筆一筆「領」（條件更新，不會兩邊同時做同一筆），每筆用自己的 DI scope，可以同時處理好幾筆。
/// </summary>
public sealed class AiReplyRunner : IAiReplyRunner
{
    /// <summary>做到一半當掉的（鎖超過 2 分鐘）可以重新領；那時候回覆 token 也早就過期了，會被標成沒有回</summary>
    private static readonly TimeSpan StaleLock = TimeSpan.FromMinutes(2);

    private readonly ApplicationDbContext _db;
    private readonly IServiceScopeFactory _scopes;
    private readonly TimeProvider _time;

    public AiReplyRunner(ApplicationDbContext db, IServiceScopeFactory scopes, TimeProvider time)
    {
        _db = db;
        _scopes = scopes;
        _time = time;
    }

    public async Task<int> RunPendingAsync(int max = 4, CancellationToken ct = default)
    {
        var claimed = new List<Guid>();
        while (claimed.Count < max && await ClaimAsync(ct) is { } id)
            claimed.Add(id);
        await Task.WhenAll(claimed.Select(id => ProcessAsync(_scopes, id, ct)));
        return claimed.Count;
    }

    /// <summary>領一筆排隊中的 AI 回覆；沒有就回傳 null</summary>
    public async Task<Guid?> ClaimAsync(CancellationToken ct)
    {
        for (var tries = 0; tries < 5; tries++)
        {
            var now = _time.GetUtcNow().UtcDateTime;
            var stale = now - StaleLock;
            var c = await _db.AutoReplyLogs.AsNoTracking()
                .Where(l => l.Kind == AutoReplyKind.Ai && (l.Status == AutoReplyStatus.Pending || (l.Status == AutoReplyStatus.Running && l.LockedAt < stale)))
                .OrderBy(l => l.CreatedAt)
                .Select(l => new { l.Id, l.Status, l.LockedAt })
                .FirstOrDefaultAsync(ct);
            if (c is null) return null;
            var updated = await _db.AutoReplyLogs
                .Where(l => l.Id == c.Id && l.Status == c.Status && l.LockedAt == c.LockedAt)
                .ExecuteUpdateAsync(s => s.SetProperty(l => l.Status, AutoReplyStatus.Running).SetProperty(l => l.LockedAt, now), ct);
            if (updated == 1) return c.Id;
        }
        return null;
    }

    public static async Task ProcessAsync(IServiceScopeFactory scopes, Guid logId, CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        await scope.ServiceProvider.GetRequiredService<AiReplyProcessor>().ProcessAsync(logId, ct);
    }
}

/// <summary>處理一筆 AI 回覆：問 AI → 用回覆 token 回給客人 → 需要真人就貼標籤 → 記下結果</summary>
public sealed class AiReplyProcessor
{
    private static readonly TimeSpan HistoryWindow = TimeSpan.FromMinutes(30);
    private const int HistoryTurns = 4;

    private readonly ApplicationDbContext _db;
    private readonly ILineOfficialAccountRepository _accounts;
    private readonly LineReplySender _sender;
    private readonly IAiResponder _ai;
    private readonly ISegmentMenuSync _menuSync;
    private readonly TimeProvider _time;
    private readonly TimeZoneInfo _zone;
    private readonly ILogger<AiReplyProcessor> _logger;

    public AiReplyProcessor(ApplicationDbContext db, ILineOfficialAccountRepository accounts, LineReplySender sender, IAiResponder ai,
        ISegmentMenuSync menuSync, TimeProvider time, ReportingTimeZone zone, ILogger<AiReplyProcessor> logger)
    {
        _db = db;
        _accounts = accounts;
        _sender = sender;
        _ai = ai;
        _menuSync = menuSync;
        _time = time;
        _zone = zone.Zone;
        _logger = logger;
    }

    private DateTime Now => _time.GetUtcNow().UtcDateTime;

    public async Task ProcessAsync(Guid logId, CancellationToken ct)
    {
        var log = await _db.AutoReplyLogs.FirstOrDefaultAsync(l => l.Id == logId, ct);
        if (log is null || log.Status != AutoReplyStatus.Running) return;
        try
        {
            await RunAsync(log, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "AI 回覆 {LogId} 失敗", logId);
            Finish(log, AutoReplyStatus.Failed, "處理時發生錯誤");
        }
        await _db.SaveChangesAsync(CancellationToken.None);
    }

    private async Task RunAsync(AutoReplyLogEntity log, CancellationToken ct)
    {
        if (Now - log.EventAt > LineReplySender.ReplyWindow || log.ReplyToken is null)
        {
            Finish(log, AutoReplyStatus.Skipped, "LINE 的回覆期限（約 1 分鐘）已過，沒有回覆");
            return;
        }
        var settings = await _db.AutoReplySettings.AsNoTracking().FirstOrDefaultAsync(s => s.AccountId == log.AccountId, ct);
        var friend = log.FriendId is { } fid ? await _db.LineFriends.AsNoTracking().FirstOrDefaultAsync(f => f.Id == fid, ct) : null;
        if (settings is not { AiEnabled: true } || friend is null)
        {
            Finish(log, AutoReplyStatus.Skipped, "AI 客服已關閉");
            return;
        }

        var token = await _accounts.GetAccessTokenAsync(log.AccountId, ct);
        await _sender.ShowLoadingAsync(token, friend.LineUserId, ct);

        var shopName = await _db.LineOfficialAccounts.Where(a => a.Id == log.AccountId).Select(a => a.ChannelName).FirstAsync(ct);
        var hours = BusinessHoursRules.Deserialize(settings.BusinessHours);
        var local = TimeZoneInfo.ConvertTimeFromUtc(Now, _zone);
        var since = Now - HistoryWindow;
        var history = (await _db.AutoReplyLogs.AsNoTracking()
                .Where(l => l.FriendId == friend.Id && l.Id != log.Id && l.Status == AutoReplyStatus.Sent && l.CreatedAt >= since
                            && l.IncomingText != null && l.ReplyText != null
                            && (l.Kind == AutoReplyKind.Ai || l.Kind == AutoReplyKind.Keyword || l.Kind == AutoReplyKind.Away))
                .OrderByDescending(l => l.CreatedAt).Take(HistoryTurns)
                .Select(l => new AiTurn(l.IncomingText!, l.ReplyText!))
                .ToListAsync(ct))
            .AsEnumerable().Reverse().ToList();

        AiAnswer answer;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(40));
            answer = await _ai.AnswerAsync(new AiQuestion(shopName, settings.AiKnowledge, BusinessHoursRules.Describe(hours), local,
                BusinessHoursRules.IsOpen(hours, local), friend.DisplayName, history, log.IncomingText ?? ""), timeout.Token);
        }
        catch (AiUnavailableException ex)
        {
            Finish(log, AutoReplyStatus.Failed, ex.Message);
            return;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            Finish(log, AutoReplyStatus.Failed, "AI 想太久了，沒有回覆");
            return;
        }

        log.InputTokens = answer.InputTokens;
        log.OutputTokens = answer.OutputTokens;
        log.ReplyText = AutoReplyText.Truncate(answer.Reply, 2000);
        log.Handoff = answer.NeedsHuman;

        var error = await _sender.ReplyAsync(token, log.ReplyToken, new JsonArray(new JsonObject { ["type"] = "text", ["text"] = answer.Reply }), ct);
        Finish(log, error is null ? AutoReplyStatus.Sent : AutoReplyStatus.Failed, error);

        if (answer.NeedsHuman && settings.AiHandoffTagId is { } tagId
            && await FriendTagWriter.AddAsync(_db, [friend.Id], [tagId], FriendTagSources.Rule, Now, ct) > 0)
            await _menuSync.RequestIfNeededAsync(log.AccountId, ct);
    }

    private void Finish(AutoReplyLogEntity log, AutoReplyStatus status, string? error)
    {
        log.Status = status;
        log.Error = AutoReplyText.Truncate(error, 500);
        log.ReplyToken = null;
        log.LockedAt = null;
        log.CompletedAt = Now;
    }
}

/// <summary>
/// 背景服務：AI 回覆最多同時處理 4 筆（一筆要等 AI 幾秒鐘，不能讓後面的人等太久）。
/// 有新的馬上處理；沒有訊號也每 3 秒看一次。LineConsole:Jobs:WorkerEnabled=false 時關掉（測試自己叫 RunPendingAsync）。
/// </summary>
public sealed class AiReplyWorker : BackgroundService
{
    private const int MaxConcurrency = 4;
    private static readonly TimeSpan Poll = TimeSpan.FromSeconds(3);

    private readonly AiReplySignal _signal;
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<AiReplyWorker> _logger;
    private readonly bool _enabled;
    private readonly SemaphoreSlim _slots = new(MaxConcurrency);

    public AiReplyWorker(AiReplySignal signal, IServiceScopeFactory scopes, IConfiguration configuration, ILogger<AiReplyWorker> logger)
    {
        _signal = signal;
        _scopes = scopes;
        _logger = logger;
        _enabled = configuration.GetValue("LineConsole:Jobs:WorkerEnabled", true);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_enabled) return;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await _slots.WaitAsync(stoppingToken);
                Guid? id;
                try
                {
                    using var scope = _scopes.CreateScope();
                    id = await scope.ServiceProvider.GetRequiredService<AiReplyRunner>().ClaimAsync(stoppingToken);
                }
                catch
                {
                    _slots.Release();
                    throw;
                }

                if (id is { } logId)
                {
                    _ = Task.Run(async () =>
                    {
                        try
                        {
                            await AiReplyRunner.ProcessAsync(_scopes, logId, stoppingToken);
                        }
                        catch (Exception ex) when (ex is not OperationCanceledException)
                        {
                            _logger.LogError(ex, "AI 回覆 {LogId} 處理失敗", logId);
                        }
                        finally
                        {
                            _slots.Release();
                        }
                    }, CancellationToken.None);
                    continue;
                }

                _slots.Release();
                using var wait = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                wait.CancelAfter(Poll);
                try
                {
                    await _signal.Reader.ReadAsync(wait.Token);
                }
                catch (OperationCanceledException) when (!stoppingToken.IsCancellationRequested)
                {
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "處理 AI 回覆佇列時發生錯誤");
                await Task.Delay(Poll, stoppingToken);
            }
        }
    }
}
