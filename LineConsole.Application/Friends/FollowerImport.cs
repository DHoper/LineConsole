using System.Net;
using System.Text.Json;
using LineConsole.Application.Exceptions;
using LineConsole.Application.Infrastructure.Interfaces;
using LineConsole.Application.Jobs;
using LineConsole.Application.LineOfficialAccounts.Interfaces;
using LineConsole.Application.Webhooks;
using LineConsole.Domain.Entities;

namespace LineConsole.Application.Friends;

/// <summary>匯入進度／結果（存在背景工作的 result 欄位）</summary>
public sealed record FollowerImportProgress(int Fetched, int Added, int Skipped, int ProfilesFailed, bool Done);

/// <summary>LINE 的 GET /v2/bot/followers/ids 回應</summary>
public sealed record LineFollowerIdsResponse
{
    public List<string> UserIds { get; init; } = [];
    public string? Next { get; init; }
}

/// <summary>
/// 背景工作：把綁定之前就加好友的人匯入好友名單。
/// LINE 只開放「認證帳號、進階帳號」用好友名單 API（一般帳號回 403），所以這是選用功能：
/// 沒辦法匯入的帳號，之後有人互動（加好友、傳訊息）也會自動進名單。
/// 已經在名單裡的人跳過，所以重跑不會重複（程式中途重開，從頭再跑一次也沒關係）。
/// </summary>
public sealed class FollowerImportJob : IJobHandler
{
    public const string JobType = "friends.import";
    private const int PageSize = 1000;

    private readonly ILineOfficialAccountRepository _accounts;
    private readonly IFriendRepository _friends;
    private readonly ILineClient _line;
    private readonly TimeProvider _time;

    public FollowerImportJob(ILineOfficialAccountRepository accounts, IFriendRepository friends, ILineClient line, TimeProvider time)
    {
        _accounts = accounts;
        _friends = friends;
        _line = line;
        _time = time;
    }

    public string Type => JobType;

    public async Task HandleAsync(JobContext context, CancellationToken ct)
    {
        var accountId = context.AccountId ?? throw new PermanentJobException("缺少官方帳號");
        if (await _accounts.FindAsync(accountId, ct) is null)
            throw new PermanentJobException("官方帳號已經解除綁定");
        var token = await _accounts.GetAccessTokenAsync(accountId, ct);

        int fetched = 0, added = 0, skipped = 0, profilesFailed = 0;
        string? next = null;
        do
        {
            var url = $"/v2/bot/followers/ids?limit={PageSize}" + (next is null ? "" : $"&start={Uri.EscapeDataString(next)}");
            LineFollowerIdsResponse page;
            try
            {
                page = (await _line.SendAsync(HttpMethod.Get, url, token, ct: ct)).ReadJson<LineFollowerIdsResponse>() ?? new LineFollowerIdsResponse();
            }
            catch (LineApiException ex) when (ex.StatusCode == HttpStatusCode.Forbidden)
            {
                throw new PermanentJobException("LINE 只開放認證帳號或進階帳號匯入好友名單。沒關係：之後有人加好友或傳訊息，會自動出現在名單裡。");
            }
            catch (LineApiException ex) when (ex.StatusCode == HttpStatusCode.Unauthorized)
            {
                throw new PermanentJobException("LINE 拒絕了這個 Access Token，請重新綁定官方帳號");
            }

            fetched += page.UserIds.Count;
            var existing = await _friends.FindExistingAsync(accountId, page.UserIds, ct);
            var now = _time.GetUtcNow().UtcDateTime;
            var newcomers = new List<LineFriend>();
            foreach (var userId in page.UserIds.Distinct())
            {
                if (existing.Contains(userId)) { skipped++; continue; }
                var friend = LineFriend.Imported(accountId, userId, now);
                try
                {
                    var profile = await _line.GetJsonAsync<LineUserProfile>($"/v2/bot/profile/{userId}", token, ct: ct);
                    friend.DisplayName = Truncate(profile?.DisplayName, 100);
                    friend.PictureUrl = Truncate(profile?.PictureUrl, 500);
                }
                catch (LineApiException)
                {
                    profilesFailed++;   // 拿不到名字（例如對方剛封鎖）：先匯入，名字之後互動時補上
                }
                newcomers.Add(friend);
            }
            await _friends.AddRangeAsync(newcomers, ct);
            added += newcomers.Count;

            next = string.IsNullOrEmpty(page.Next) ? null : page.Next;
            await context.ReportAsync(new FollowerImportProgress(fetched, added, skipped, profilesFailed, next is null));
        }
        while (next is not null);
    }

    private static string? Truncate(string? s, int max) => s is { Length: > 0 } && s.Length > max ? s[..max] : s;

    public static FollowerImportProgress? ParseProgress(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try { return JsonSerializer.Deserialize<FollowerImportProgress>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web)); }
        catch (JsonException) { return null; }
    }
}
