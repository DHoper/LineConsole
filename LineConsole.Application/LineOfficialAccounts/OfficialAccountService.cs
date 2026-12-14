using System.Net;
using LineConsole.Application.Audit;
using LineConsole.Application.Common.Interfaces;
using LineConsole.Application.Common.Models;
using LineConsole.Application.Exceptions;
using LineConsole.Application.Friends;
using LineConsole.Application.Infrastructure.Interfaces;
using LineConsole.Application.Jobs;
using LineConsole.Application.LineOfficialAccounts.Interfaces;
using LineConsole.Application.LineOfficialAccounts.Models;
using LineConsole.Application.Workspaces;
using LineConsole.Domain.Entities;
using Microsoft.Extensions.Logging;

namespace LineConsole.Application.LineOfficialAccounts;

public class OfficialAccountService : IOfficialAccountService
{
    private readonly ICurrentWorkspace _workspace;
    private readonly IOfficialAccountAccess _access;
    private readonly ILineOfficialAccountRepository _accounts;
    private readonly ILineClient _line;
    private readonly IAuditLog _audit;
    private readonly IJobQueue _jobs;
    private readonly IPublicUrl _url;
    private readonly TimeProvider _time;
    private readonly ILogger<OfficialAccountService> _logger;

    public OfficialAccountService(ICurrentWorkspace workspace, IOfficialAccountAccess access, ILineOfficialAccountRepository accounts, ILineClient line,
        IAuditLog audit, IJobQueue jobs, IPublicUrl url, TimeProvider time, ILogger<OfficialAccountService> logger)
    {
        _workspace = workspace;
        _access = access;
        _accounts = accounts;
        _line = line;
        _audit = audit;
        _jobs = jobs;
        _url = url;
        _time = time;
        _logger = logger;
    }

    public async Task<List<OfficialAccountSummary>> ListAsync(CancellationToken ct = default)
    {
        var ctx = await _workspace.GetAsync(ct);
        var accounts = await _accounts.ListByWorkspaceAsync(ctx.WorkspaceId, ct);
        return accounts.Select(ToSummary).ToList();
    }

    public async Task<OfficialAccountSummary> CreateAsync(CreateOfficialAccountInput input, CancellationToken ct = default)
    {
        var ctx = await _workspace.RequireAsync(WorkspaceRole.Admin, ct);

        var channelId = (input.ChannelId ?? "").Trim();
        var secret = (input.ChannelSecret ?? "").Trim();
        var token = (input.ChannelAccessToken ?? "").Trim();
        if (channelId.Length == 0 || secret.Length == 0 || token.Length == 0)
            throw new AppException("ACCOUNT_INVALID", "Channel ID、Channel Secret、Access Token 都要填");
        if (channelId.Length > 64 || !channelId.All(char.IsAsciiDigit))
            throw new AppException("ACCOUNT_INVALID", "Channel ID 是一串數字，在 LINE Developers 的 Basic settings 頁面可以找到");

        // 一個 LINE 頻道只能綁一次：LINE 一個頻道只有一個 Webhook 網址，綁兩次會互相搶
        if (await _accounts.ExistsChannelAsync(channelId, ct))
            throw new AppException("ACCOUNT_DUPLICATED", "這個官方帳號已經被綁定了。如果是你的帳號，請請對方先解除綁定，或請對方邀請你加入他的工作區。");

        var bot = await VerifyWithLineAsync(token, ct);

        var name = string.IsNullOrWhiteSpace(input.ChannelName) ? bot.DisplayName : input.ChannelName.Trim();
        if (name.Length > 100) name = name[..100];
        var account = LineOfficialAccount.Create(ctx.WorkspaceId, ctx.UserProfileId, channelId, secret, token, name);
        account.BasicId = string.IsNullOrWhiteSpace(bot.BasicId) ? null : bot.BasicId;
        await _accounts.AddAsync(account, ct);
        await _audit.WriteAsync(ctx.WorkspaceId, AuditActions.AccountAdded, name, account.BasicId, ct);

        await SetupWebhookAsync(account, token, ct);
        await ProbeCapabilitiesAsync(account, token, bot, ct);
        await EnqueueImportAsync(account.Id, ctx.WorkspaceId, ct);
        return ToSummary(account);
    }

    public async Task<OfficialAccountSummary> CheckCapabilitiesAsync(Guid lineOfficialAccountId, CancellationToken ct = default)
    {
        await _access.RequireAsync(lineOfficialAccountId, WorkspaceRole.Member, ct);
        var account = await _accounts.FindAsync(lineOfficialAccountId, ct)
                      ?? throw new NotFoundException(OfficialAccountAccess.NotFoundCode, "找不到這個 LINE 官方帳號");
        var token = await _accounts.GetAccessTokenAsync(lineOfficialAccountId, ct);
        var bot = await VerifyWithLineAsync(token, ct);
        await ProbeCapabilitiesAsync(account, token, bot, ct);
        return ToSummary(account);
    }

    public async Task<OfficialAccountSummary> UpdateSetupAsync(Guid lineOfficialAccountId, UpdateAccountSetupInput input, CancellationToken ct = default)
    {
        var membership = await _access.RequireAsync(lineOfficialAccountId, WorkspaceRole.Admin, ct);
        var account = await _accounts.FindAsync(lineOfficialAccountId, ct)
                      ?? throw new NotFoundException(OfficialAccountAccess.NotFoundCode, "找不到這個 LINE 官方帳號");
        if (input.Plan is { } plan)
        {
            if (!Enum.IsDefined(plan))
                throw new AppException("ACCOUNT_INVALID", "LINE 方案只能選輕用量、中用量、高用量或不確定");
            account.Plan = plan;
        }
        if (input.LineAutoReplyOffConfirmed is { } confirmed)
            account.LineAutoReplyOffConfirmed = confirmed;

        await _accounts.UpdateSetupAsync(account.Id, account.Plan, account.FollowersApiAvailable, account.LineAutoReplyOffConfirmed,
            account.CapabilitiesCheckedAt, null, ct);
        await _audit.WriteAsync(membership.WorkspaceId, AuditActions.AccountSetupUpdated, account.ChannelName,
            $"方案：{account.Plan}；已關 LINE 自動回應：{(account.LineAutoReplyOffConfirmed ? "是" : "否")}", ct);
        return ToSummary(account);
    }

    /// <summary>
    /// 問 LINE 這個帳號能用什麼：好友名單 API 只開放給認證帳號、進階帳號（一般帳號回 403）。
    /// 只拿 1 筆，不會真的匯入。LINE 暫時出錯就維持原本的結果，不擋住綁定。
    /// </summary>
    private async Task ProbeCapabilitiesAsync(LineOfficialAccount account, string token, LineBotInfo bot, CancellationToken ct)
    {
        bool? followers = account.FollowersApiAvailable;
        try
        {
            await _line.SendAsync(HttpMethod.Get, "/v2/bot/followers/ids?limit=1", token, ct: ct);
            followers = true;
        }
        catch (LineApiException ex) when (ex.StatusCode == HttpStatusCode.Forbidden)
        {
            followers = false;
        }
        catch (LineApiException ex)
        {
            _logger.LogWarning(ex, "檢查好友名單權限失敗：帳號 {AccountId}", account.Id);
        }

        account.FollowersApiAvailable = followers;
        account.CapabilitiesCheckedAt = _time.GetUtcNow().UtcDateTime;
        if (!string.IsNullOrWhiteSpace(bot.BasicId)) account.BasicId = bot.BasicId;
        await _accounts.UpdateSetupAsync(account.Id, account.Plan, followers, account.LineAutoReplyOffConfirmed,
            account.CapabilitiesCheckedAt, account.BasicId, ct);
    }

    public async Task DeleteAsync(Guid lineOfficialAccountId, CancellationToken ct = default)
    {
        var membership = await _access.RequireAsync(lineOfficialAccountId, WorkspaceRole.Admin, ct);
        var account = await _accounts.FindAsync(lineOfficialAccountId, ct);
        await _accounts.DeleteAsync(lineOfficialAccountId, ct);
        await _audit.WriteAsync(membership.WorkspaceId, AuditActions.AccountRemoved, account?.ChannelName, account?.BasicId, ct);
    }

    public async Task<OfficialAccountSummary> ConfigureWebhookAsync(Guid lineOfficialAccountId, CancellationToken ct = default)
    {
        var membership = await _access.RequireAsync(lineOfficialAccountId, WorkspaceRole.Admin, ct);
        var account = await _accounts.FindAsync(lineOfficialAccountId, ct)
                      ?? throw new NotFoundException(OfficialAccountAccess.NotFoundCode, "找不到這個 LINE 官方帳號");
        var token = await _accounts.GetAccessTokenAsync(lineOfficialAccountId, ct);
        await SetupWebhookAsync(account, token, ct);
        await _audit.WriteAsync(membership.WorkspaceId, AuditActions.WebhookConfigured, account.ChannelName, account.WebhookStatus.ToString(), ct);
        return ToSummary(account);
    }

    public async Task<FollowerImportStatus> StartFollowerImportAsync(Guid lineOfficialAccountId, CancellationToken ct = default)
    {
        var membership = await _access.RequireAsync(lineOfficialAccountId, WorkspaceRole.Admin, ct);
        var latest = await _jobs.GetLatestAsync(lineOfficialAccountId, FollowerImportJob.JobType, ct);
        if (latest is { Status: JobStatus.Pending or JobStatus.Running })
            return ToImportStatus(latest);

        var jobId = await EnqueueImportAsync(lineOfficialAccountId, membership.WorkspaceId, ct);
        return ToImportStatus(await _jobs.GetAsync(jobId, ct));
    }

    public async Task<FollowerImportStatus> GetFollowerImportAsync(Guid lineOfficialAccountId, CancellationToken ct = default)
    {
        await _access.RequireAsync(lineOfficialAccountId, WorkspaceRole.Member, ct);
        return ToImportStatus(await _jobs.GetLatestAsync(lineOfficialAccountId, FollowerImportJob.JobType, ct));
    }

    private static FollowerImportStatus ToImportStatus(JobView? job) =>
        new(job, FollowerImportJob.ParseProgress(job?.Result));

    private async Task<Guid> EnqueueImportAsync(Guid accountId, Guid workspaceId, CancellationToken ct)
    {
        var jobId = await _jobs.EnqueueAsync(FollowerImportJob.JobType, new { accountId }, workspaceId, accountId, maxAttempts: 3, ct: ct);
        await _audit.WriteAsync(workspaceId, AuditActions.FriendsImportStarted, accountId.ToString(), null, ct);
        return jobId;
    }

    /// <summary>
    /// 幫店家設定 Webhook：把網址告訴 LINE，再請 LINE 送一個測試請求過來。
    /// 失敗不擋住綁定（帳號已經可以管理圖文選單），把原因和下一步存起來顯示在畫面上。
    /// </summary>
    private async Task SetupWebhookAsync(LineOfficialAccount account, string token, CancellationToken ct)
    {
        var endpoint = WebhookUrlOf(account.Id);
        WebhookSetupStatus status;
        string? message;

        if (!_url.IsReachableFromInternet)
        {
            status = WebhookSetupStatus.Skipped;
            message = $"目前的網址 {_url.BaseUrl} LINE 連不到（本機或測試環境），所以沒有自動設定。正式上線後按「重新設定」即可。";
        }
        else
        {
            try
            {
                await _line.SendAsync(HttpMethod.Put, "/v2/bot/channel/webhook/endpoint", token, new { endpoint }, ct: ct);
                var info = (await _line.SendAsync(HttpMethod.Get, "/v2/bot/channel/webhook/endpoint", token, ct: ct)).ReadJson<WebhookEndpointInfo>();
                var test = (await _line.SendAsync(HttpMethod.Post, "/v2/bot/channel/webhook/test", token, new { endpoint }, ct: ct)).ReadJson<WebhookTestResult>();

                if (test?.Success != true)
                {
                    status = WebhookSetupStatus.Failed;
                    message = $"網址設定好了，但 LINE 測試連線失敗（{test?.StatusCode} {test?.Reason}）。請稍後按「重新設定」再試一次。";
                }
                else if (info is { Active: false })
                {
                    status = WebhookSetupStatus.Failed;
                    message = "網址設定好了，但還沒開啟 Webhook。請到 LINE Developers → Messaging API 頁面，把「Use webhook」打開，再按「重新設定」。";
                }
                else
                {
                    status = WebhookSetupStatus.Configured;
                    message = null;
                }
            }
            catch (LineApiException ex)
            {
                _logger.LogWarning(ex, "設定 Webhook 失敗：帳號 {AccountId}", account.Id);
                status = WebhookSetupStatus.Failed;
                message = ex.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden
                    ? "LINE 拒絕了這個 Access Token，請重新綁定"
                    : $"LINE 回應：{ex.ParsedMessage ?? ex.Message}。可以把下面的網址手動貼到 LINE Developers 的 Webhook URL。";
            }
        }

        var now = _time.GetUtcNow().UtcDateTime;
        account.WebhookStatus = status;
        account.WebhookMessage = message;
        account.WebhookCheckedAt = now;
        await _accounts.UpdateWebhookStatusAsync(account.Id, status, message, now, ct);
    }

    private string WebhookUrlOf(Guid accountId) => _url.Combine($"api/webhooks/line/{accountId}");

    /// <summary>用這個 token 呼叫 LINE 的 bot info：LINE 接受才代表 token 是真的、沒過期</summary>
    private async Task<LineBotInfo> VerifyWithLineAsync(string token, CancellationToken ct)
    {
        try
        {
            return await _line.GetJsonAsync<LineBotInfo>("/v2/bot/info", token, ct: ct)
                   ?? throw new AppException("LINE_VERIFY_FAILED", "LINE 沒有回傳官方帳號資訊");
        }
        catch (LineApiException ex) when (ex.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            throw new AppException("LINE_TOKEN_INVALID", "LINE 拒絕了這個 Access Token，請確認有沒有貼錯或已經過期");
        }
        catch (LineApiException ex)
        {
            throw new AppException("LINE_VERIFY_FAILED", $"向 LINE 驗證失敗：{ex.ParsedMessage ?? ex.Message}");
        }
    }

    private OfficialAccountSummary ToSummary(LineOfficialAccount a) =>
        new(a.Id, a.ChannelName, a.ChannelId, a.BasicId, DateTime.SpecifyKind(a.CreatedAt, DateTimeKind.Utc))
        {
            WebhookStatus = a.WebhookStatus,
            WebhookMessage = a.WebhookMessage,
            WebhookCheckedAt = a.WebhookCheckedAt is { } t ? DateTime.SpecifyKind(t, DateTimeKind.Utc) : null,
            WebhookUrl = WebhookUrlOf(a.Id),
            Plan = a.Plan,
            FollowersApiAvailable = a.FollowersApiAvailable,
            LineAutoReplyOffConfirmed = a.LineAutoReplyOffConfirmed,
            CapabilitiesCheckedAt = a.CapabilitiesCheckedAt is { } c ? DateTime.SpecifyKind(c, DateTimeKind.Utc) : null
        };

    private sealed record WebhookEndpointInfo
    {
        public string? Endpoint { get; init; }
        public bool Active { get; init; }
    }

    private sealed record WebhookTestResult
    {
        public bool Success { get; init; }
        public int StatusCode { get; init; }
        public string? Reason { get; init; }
        public string? Detail { get; init; }
    }
}
