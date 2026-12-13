using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using LineConsole.Domain.Entities;
using LineConsole.Infrastructure.Broadcasts;
using LineConsole.Infrastructure.Data;
using LineConsole.Infrastructure.Data.EfEntities.Saas;
using LineConsole.Infrastructure.Data.EfEntities.Broadcasts;
using LineConsole.Infrastructure.Demo.FakeLine;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LineConsole.Tests.Saas;

/// <summary>
/// M8 推播：草稿、發給全部好友／分眾、分批與重試（不重複發送）、本月則數用完、預約與取消、測試發送、點擊追蹤、圖片。
/// 發送走正式的背景工作佇列，LINE 用模擬的（會記下收到的每一次發送、可以指定失敗）。
/// </summary>
public sealed class BroadcastTests(SaasTestApp app) : IClassFixture<SaasTestApp>
{
    private readonly Api _anon = new(app.CreateApiClient());
    private FakeLineStore Line => app.Services.GetRequiredService<FakeLineStore>();
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private const string Phone = "Mozilla/5.0 (iPhone; CPU iPhone OS 18_0 like Mac OS X) AppleWebKit/605.1.15 Line/14.0.0";

    // ---------- 草稿 ----------

    [Fact]
    public async Task 草稿_還沒寫完也能存_發送時才嚴格檢查_別的店家看不到()
    {
        var shop = await NewShopAsync(3);
        var draft = await shop.Owner.OkAsync(shop.Owner.PostAsync($"/api/accounts/{shop.Id}/broadcasts",
            new { name = "  ", audience = "All", messages = new[] { Text("") } }));
        Assert.Equal("未命名推播", draft.GetProperty("name").GetString());
        Assert.Equal("Draft", draft.GetProperty("status").GetString());
        var id = draft.GetProperty("id").GetString();

        var (status, body) = await shop.Owner.PostAsync($"/api/accounts/{shop.Id}/broadcasts/{id}/schedule", new { });
        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Equal("MESSAGE_INVALID", ErrorCode(body));
        Assert.Contains("第 1 則", body.GetProperty("error").GetProperty("message").GetString());

        // 長度、則數一樣要對
        (status, body) = await shop.Owner.PutAsync($"/api/accounts/{shop.Id}/broadcasts/{id}",
            new { name = "太多則", audience = "All", messages = Enumerable.Range(0, 6).Select(i => Text("hi " + i)) });
        Assert.Equal("MESSAGE_TOO_MANY", ErrorCode(body));
        (status, body) = await shop.Owner.PutAsync($"/api/accounts/{shop.Id}/broadcasts/{id}", new
        {
            name = "按鈕網址錯",
            audience = "All",
            messages = new[] { new { type = "buttons", text = "說明", buttons = new[] { new { label = "看看", action = "uri", value = "javascript:alert(1)" } } } }
        });
        Assert.Equal("MESSAGE_INVALID", ErrorCode(body));

        var updated = await shop.Owner.OkAsync(shop.Owner.PutAsync($"/api/accounts/{shop.Id}/broadcasts/{id}",
            new { name = "週末優惠", audience = "All", messages = new[] { Text("  週末全品項 9 折  ") } }));
        Assert.Equal("週末全品項 9 折", updated.GetProperty("messages")[0].GetProperty("text").GetString());

        var list = await shop.Owner.OkAsync(shop.Owner.GetAsync($"/api/accounts/{shop.Id}/broadcasts"));
        Assert.Equal(1, list.GetProperty("total").GetInt32());

        var stranger = await _anon.SignUpAsync(Api.NewEmail("stranger"));
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync($"/api/accounts/{shop.Id}/broadcasts")).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync($"/api/accounts/{shop.Id}/broadcasts/{id}")).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.PostAsync($"/api/accounts/{shop.Id}/broadcasts/{id}/schedule")).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.DeleteAsync($"/api/accounts/{shop.Id}/broadcasts/{id}")).Status);

        await shop.Owner.OkAsync(shop.Owner.DeleteAsync($"/api/accounts/{shop.Id}/broadcasts/{id}"));
        Assert.Equal(0, (await shop.Owner.OkAsync(shop.Owner.GetAsync($"/api/accounts/{shop.Id}/broadcasts"))).GetProperty("total").GetInt32());
    }

    // ---------- 發送 ----------

    [Fact]
    public async Task 發給全部好友_用LINE的廣播_網址換成追蹤連結_點擊有算_機器人預覽不算()
    {
        var shop = await NewShopAsync(5);
        var id = await CreateAsync(shop, new
        {
            name = "新品上市",
            audience = "All",
            messages = new object[]
            {
                Text("新品來了！看這裡 https://example.com/new?from=line 。"),
                new { type = "buttons", title = "冬季新品", text = "黑糖肉桂拿鐵", buttons = new[] { new { label = "看介紹", action = "uri", value = "https://example.com/new?from=line" } } }
            }
        });
        var scheduled = await ScheduleAsync(shop, id, null);
        Assert.Equal("Scheduled", scheduled.GetProperty("status").GetString());
        await app.RunJobsAsync();

        var detail = await DetailAsync(shop, id);
        var b = detail.GetProperty("broadcast");
        Assert.Equal("Sent", b.GetProperty("status").GetString());
        Assert.Equal(5, b.GetProperty("recipientCount").GetInt32());
        Assert.Equal(5, b.GetProperty("sentCount").GetInt32());
        Assert.Equal(1, detail.GetProperty("batches").GetInt32());

        var sent = Assert.Single(Line[shop.Token].Sent);
        Assert.Equal("broadcast", sent.Kind);
        Assert.DoesNotContain("example.com", sent.Messages);   // 兩個地方的同一個網址都換成同一條追蹤連結

        var link = Assert.Single(detail.GetProperty("links").EnumerateArray());
        Assert.Equal("https://example.com/new?from=line", link.GetProperty("url").GetString());
        var shortUrl = link.GetProperty("shortUrl").GetString()!;
        Assert.Contains(new Uri(shortUrl).AbsolutePath, sent.Messages);

        // 點擊：好友手機點的算；LINE 產生網址預覽、沒有 User-Agent 的不算；一樣都會轉到原本的網址
        var client = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = false });
        foreach (var ua in new[] { Phone, Phone, "facebookexternalhit/1.1;line-poker/1.0", null })
        {
            var req = new HttpRequestMessage(HttpMethod.Get, new Uri(shortUrl).AbsolutePath);
            if (ua is not null) req.Headers.TryAddWithoutValidation("User-Agent", ua);
            var res = await client.SendAsync(req, Ct);
            Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
            Assert.Equal("https://example.com/new?from=line", res.Headers.Location!.ToString());
            Assert.Equal("no-store", res.Headers.CacheControl?.ToString());
        }
        Assert.Equal(2, (await DetailAsync(shop, id)).GetProperty("links")[0].GetProperty("clicks").GetInt32());
        Assert.Equal(2, (await DetailAsync(shop, id)).GetProperty("broadcast").GetProperty("clicks").GetInt32());

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/r/nope123456", Ct)).StatusCode);

        // 發出去就不能改；複製一份變成新草稿
        var (status, body) = await shop.Owner.PutAsync($"/api/accounts/{shop.Id}/broadcasts/{id}", new { name = "x", audience = "All", messages = new[] { Text("x") } });
        Assert.Equal("BROADCAST_NOT_DRAFT", ErrorCode(body));
        var copy = await shop.Owner.OkAsync(shop.Owner.PostAsync($"/api/accounts/{shop.Id}/broadcasts/{id}/duplicate"));
        Assert.Equal("新品上市（複製）", copy.GetProperty("name").GetString());
        Assert.Equal("Draft", copy.GetProperty("status").GetString());
        Assert.Equal(2, copy.GetProperty("messages").GetArrayLength());

        // 不追蹤點擊：網址原封不動
        var plain = await CreateAsync(shop, new { name = "不追蹤", audience = "All", trackClicks = false, messages = new[] { Text("https://example.com/plain") } });
        await ScheduleAsync(shop, plain, null);
        await app.RunJobsAsync();
        Assert.Contains("https://example.com/plain", Line[shop.Token].Sent.Last().Messages);
        Assert.Equal(0, (await DetailAsync(shop, plain)).GetProperty("links").GetArrayLength());
    }

    [Fact]
    public async Task 點了連結貼標籤_每人拿到自己的連結_知道是誰點的_改過的連結不算()
    {
        var shop = await NewShopAsync(3);
        var tagId = (await shop.Owner.OkAsync(shop.Owner.PostAsync($"/api/accounts/{shop.Id}/tags", new { name = "點過新品", color = "red" })))
            .GetProperty("id").GetString()!;
        var segment = await SegmentAsync(shop, "全部", new { });
        object Input(object? clickTagId, bool track = true, string audience = "Segment", string text = "新品來了 https://example.com/new") => new
        {
            name = "新品", audience, segmentId = segment, trackClicks = track, clickTagId,
            messages = new object[]
            {
                Text(text),
                new { type = "buttons", text = "黑糖肉桂拿鐵", buttons = new[] { new { label = "看介紹", action = "uri", value = "https://example.com/new" } } }
            }
        };

        var (_, noTracking) = await shop.Owner.PostAsync($"/api/accounts/{shop.Id}/broadcasts", Input(tagId, track: false));
        Assert.Equal("CLICK_TAG_NEEDS_TRACKING", ErrorCode(noTracking));
        var (_, unknown) = await shop.Owner.PostAsync($"/api/accounts/{shop.Id}/broadcasts", Input(Guid.NewGuid()));
        Assert.Equal("TAG_NOT_FOUND", ErrorCode(unknown));

        // 第一位 LINE 回 400（例如已經封鎖）：跳過他，其他人照送
        var id = await CreateAsync(shop, Input(tagId));
        Line[shop.Token].FailNextSends(HttpStatusCode.BadRequest);
        await ScheduleAsync(shop, id, null);
        await app.RunJobsAsync();

        var detail = await DetailAsync(shop, id);
        var b = detail.GetProperty("broadcast");
        Assert.Equal("Sent", b.GetProperty("status").GetString());
        Assert.Equal(3, b.GetProperty("recipientCount").GetInt32());
        Assert.Equal(2, b.GetProperty("sentCount").GetInt32());
        Assert.Equal(1, b.GetProperty("failedCount").GetInt32());
        Assert.Contains("1 位沒送到", b.GetProperty("lastError").GetString());
        Assert.Equal("點過新品", b.GetProperty("clickTag").GetProperty("name").GetString());

        var sent = Line[shop.Token].Sent;
        Assert.Equal(2, sent.Count);
        Assert.All(sent, s => Assert.Equal("push", s.Kind));
        var link = Assert.Single(detail.GetProperty("links").EnumerateArray());
        var path = new Uri(link.GetProperty("shortUrl").GetString()!).AbsolutePath;
        var personal = sent.Select(s =>
        {
            var urls = System.Text.RegularExpressions.Regex.Matches(s.Messages, System.Text.RegularExpressions.Regex.Escape(path) + "/[A-Za-z0-9_-]{34}")
                .Select(m => m.Value).Distinct().ToList();
            return Assert.Single(urls);   // 文字和按鈕裡的同一個網址，換成同一條個人連結
        }).ToList();
        Assert.NotEqual(personal[0], personal[1]);
        Assert.DoesNotContain("__lc_click__", string.Join("", sent.Select(s => s.Messages)));

        var client = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = false });
        async Task ClickAsync(string url, string ua = Phone)
        {
            var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.TryAddWithoutValidation("User-Agent", ua);
            var res = await client.SendAsync(req, Ct);
            Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
            Assert.Equal("https://example.com/new", res.Headers.Location!.ToString());
        }
        async Task<int> TaggedAsync() =>
            (await shop.Owner.OkAsync(shop.Owner.GetAsync($"/api/accounts/{shop.Id}/friends?tagId={tagId}"))).GetProperty("total").GetInt32();

        // 同一個人點兩次：點擊 2 次、1 位；LINE 的網址預覽不算；貼上標籤
        await ClickAsync(personal[0]);
        await ClickAsync(personal[0]);
        await ClickAsync(personal[0], "facebookexternalhit/1.1;line-poker/1.0");
        detail = await DetailAsync(shop, id);
        Assert.Equal(2, detail.GetProperty("links")[0].GetProperty("clicks").GetInt32());
        Assert.Equal(1, detail.GetProperty("links")[0].GetProperty("clickers").GetInt32());
        Assert.Equal(1, detail.GetProperty("broadcast").GetProperty("clickers").GetInt32());
        Assert.Equal(1, await TaggedAsync());

        // 連結被改過（簽章對不上）、或是一般的連結：一樣轉過去，算點擊，但不知道是誰
        await ClickAsync(personal[1][..^1] + (personal[1][^1] == 'A' ? 'B' : 'A'));
        await ClickAsync(path);
        await ClickAsync(path + "/" + new string('!', ClickToken.Length));   // 亂打的也不會出錯
        detail = await DetailAsync(shop, id);
        Assert.Equal(5, detail.GetProperty("links")[0].GetProperty("clicks").GetInt32());
        Assert.Equal(1, detail.GetProperty("broadcast").GetProperty("clickers").GetInt32());
        Assert.Equal(1, await TaggedAsync());

        await ClickAsync(personal[1]);
        Assert.Equal(2, (await DetailAsync(shop, id)).GetProperty("broadcast").GetProperty("clickers").GetInt32());
        Assert.Equal(2, await TaggedAsync());

        // 複製會帶著標籤設定；訊息裡沒有網址就照原本的方式發（不用一位一位發）
        var copy = await shop.Owner.OkAsync(shop.Owner.PostAsync($"/api/accounts/{shop.Id}/broadcasts/{id}/duplicate"));
        Assert.Equal(tagId, copy.GetProperty("clickTag").GetProperty("id").GetString());
        var noUrl = await CreateAsync(shop, new { name = "沒網址", audience = "All", clickTagId = tagId, messages = new[] { Text("早安") } });
        await ScheduleAsync(shop, noUrl, null);
        await app.RunJobsAsync();
        Assert.Equal("broadcast", Line[shop.Token].Sent.Last().Kind);

        // 發給全部好友＋貼標籤：改成一位一位發給名單上的好友。中途 LINE 500 → 重試；第一位其實已經送到（LINE 收過他的金鑰）→ 不會收到兩次
        var all = await CreateAsync(shop, Input(tagId, audience: "All"));
        var before = Line[shop.Token].Sent.Count;
        Line[shop.Token].FailNextSends(HttpStatusCode.InternalServerError);
        await ScheduleAsync(shop, all, null);
        await app.RunJobsAsync();
        var batch = Assert.Single(await BatchesAsync(all));
        var users = JsonSerializer.Deserialize<string[]>(batch.UserIds)!;
        Assert.Equal(3, users.Length);
        Line[shop.Token].Accept(ClickToken.RetryKey(batch.RetryKey, users[0]).ToString(), "push", [users[0]], 1, "[]");
        await MakeJobsDueAsync();
        await app.RunJobsAsync();
        b = (await DetailAsync(shop, all)).GetProperty("broadcast");
        Assert.Equal("Sent", b.GetProperty("status").GetString());
        Assert.Equal(3, b.GetProperty("sentCount").GetInt32());
        var pushed = Line[shop.Token].Sent.Skip(before).ToList();
        Assert.Equal(3, pushed.Count);
        Assert.Equal(users.Order(), pushed.SelectMany(s => s.To).Order());

        // 標籤刪掉：推播還在，之後點的不再貼標
        await shop.Owner.OkAsync(shop.Owner.DeleteAsync($"/api/accounts/{shop.Id}/tags/{tagId}"));
        Assert.Equal(JsonValueKind.Null, (await DetailAsync(shop, id)).GetProperty("broadcast").GetProperty("clickTag").ValueKind);
        await ClickAsync(personal[0]);
    }

    [Fact]
    public void 個人連結的簽章_改一個字就認不出來_重試金鑰固定()
    {
        var secret = ClickToken.NewSecret();
        var friend = Guid.NewGuid();
        var token = ClickToken.Create(secret, friend);
        Assert.Equal(ClickToken.Length, token.Length);
        Assert.Equal(friend, ClickToken.Verify(secret, token));
        Assert.Null(ClickToken.Verify(ClickToken.NewSecret(), token));   // 別則推播的金鑰
        Assert.Null(ClickToken.Verify(secret, token[..^1] + (token[^1] == 'A' ? 'B' : 'A')));
        Assert.Null(ClickToken.Verify(secret, ClickToken.Create(secret, Guid.NewGuid())[..22] + token[22..]));   // 換成別人的 ID
        Assert.Null(ClickToken.Verify(secret, "short"));
        Assert.Null(ClickToken.Verify(secret, new string('!', ClickToken.Length)));

        var key = Guid.NewGuid();
        Assert.Equal(ClickToken.RetryKey(key, "U1"), ClickToken.RetryKey(key, "U1"));
        Assert.NotEqual(ClickToken.RetryKey(key, "U1"), ClickToken.RetryKey(key, "U2"));
        Assert.Equal('4', ClickToken.RetryKey(key, "U1").ToString()[14]);   // UUID 第 4 版
    }

    [Fact]
    public async Task 發給分眾_1200人分3批_中途失敗重試_已送的不會再送_LINE收過的金鑰算成功()
    {
        var shop = await NewShopAsync(1200);
        var segment = await SegmentAsync(shop, "全部", new { });
        var id = await CreateAsync(shop, new { name = "大量發送", audience = "Segment", segmentId = segment, messages = new[] { Text("哈囉") } });
        var estimate = await shop.Owner.OkAsync(shop.Owner.PostAsync($"/api/accounts/{shop.Id}/broadcasts/estimate", new { audience = "Segment", segmentId = segment }));
        Assert.Equal(1200, estimate.GetProperty("count").GetInt32());

        // 第一批遇到 LINE 500：工作稍後重試，推播停在「發送中」並說明原因
        Line[shop.Token].FailNextSends(HttpStatusCode.InternalServerError);
        await ScheduleAsync(shop, id, null);
        await app.RunJobsAsync();
        var b = (await DetailAsync(shop, id)).GetProperty("broadcast");
        Assert.Equal("Sending", b.GetProperty("status").GetString());
        Assert.Equal(0, b.GetProperty("sentCount").GetInt32());
        Assert.Contains("稍後自動重試", b.GetProperty("lastError").GetString());
        Assert.Empty(Line[shop.Token].Sent);

        // 假設第 2 批上次其實送到 LINE 了（只是我們沒收到回應）：LINE 已經收過那把金鑰
        var batches = await BatchesAsync(id);
        Assert.Equal(new[] { 500, 500, 200 }, batches.Select(x => x.RecipientCount).ToArray());
        var second = batches[1];
        Line[shop.Token].Accept(second.RetryKey.ToString(), "multicast", JsonSerializer.Deserialize<string[]>(second.UserIds)!, second.RecipientCount, "[]");

        await MakeJobsDueAsync();
        await app.RunJobsAsync();
        b = (await DetailAsync(shop, id)).GetProperty("broadcast");
        Assert.Equal("Sent", b.GetProperty("status").GetString());
        Assert.Equal(1200, b.GetProperty("sentCount").GetInt32());
        Assert.Equal(0, b.GetProperty("failedCount").GetInt32());
        Assert.Equal(JsonValueKind.Null, b.GetProperty("lastError").ValueKind);

        var sent = Line[shop.Token].Sent;
        Assert.Equal(3, sent.Count);   // 預先收下的第 2 批＋重試時送的第 1、3 批，第 2 批沒有再送一次
        var everyone = sent.SelectMany(s => s.To).ToList();
        Assert.Equal(1200, everyone.Count);
        Assert.Equal(1200, everyone.Distinct().Count());
        Assert.Equal(1200, Line[shop.Token].QuotaUsed);

        // 再跑一次也不會重送
        await MakeJobsDueAsync();
        await app.RunJobsAsync();
        Assert.Equal(3, Line[shop.Token].Sent.Count);
    }

    [Fact]
    public async Task 本月則數不夠_送不出去的批次標失敗_不會一直重試()
    {
        var shop = await NewShopAsync(1200);
        Line[shop.Token].QuotaLimit = 700;
        var segment = await SegmentAsync(shop, "全部", new { });
        var id = await CreateAsync(shop, new { name = "超過則數", audience = "Segment", segmentId = segment, messages = new[] { Text("哈囉") } });
        await ScheduleAsync(shop, id, null);
        await app.RunJobsAsync();

        var b = (await DetailAsync(shop, id)).GetProperty("broadcast");
        Assert.Equal("Sent", b.GetProperty("status").GetString());   // 部分送出
        Assert.Equal(500, b.GetProperty("sentCount").GetInt32());
        Assert.Equal(700, b.GetProperty("failedCount").GetInt32());
        Assert.Contains("則數用完", b.GetProperty("lastError").GetString());

        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var jobs = await db.BackgroundJobs.AsNoTracking().Where(j => j.AccountId == shop.Id && j.Type == BroadcastSendJob.JobType).ToListAsync(Ct);
        Assert.Equal(BackgroundJobStatus.Succeeded, Assert.Single(jobs).Status);

        var quota = await shop.Owner.OkAsync(shop.Owner.GetAsync($"/api/accounts/{shop.Id}/broadcasts/quota"));
        Assert.True(quota.GetProperty("available").GetBoolean());
        Assert.Equal(700, quota.GetProperty("limit").GetInt32());
        Assert.Equal(500, quota.GetProperty("used").GetInt32());
        Assert.Equal(200, quota.GetProperty("remaining").GetInt32());

        // 一則都沒送出去：狀態是失敗
        Line[shop.Token].QuotaLimit = 500;
        var second = await CreateAsync(shop, new { name = "完全送不出", audience = "All", messages = new[] { Text("哈囉") } });
        await ScheduleAsync(shop, second, null);
        await app.RunJobsAsync();
        Assert.Equal("Failed", (await DetailAsync(shop, second)).GetProperty("broadcast").GetProperty("status").GetString());
    }

    [Fact]
    public async Task 預約_取消_重新預約_舊的工作作廢_只發一次()
    {
        var shop = await NewShopAsync(4);
        var id = await CreateAsync(shop, new { name = "明天的優惠", audience = "All", messages = new[] { Text("明天見") } });

        var (status, body) = await shop.Owner.PostAsync($"/api/accounts/{shop.Id}/broadcasts/{id}/schedule", new { scheduledAt = DateTime.UtcNow.AddMinutes(-5) });
        Assert.Equal("SCHEDULE_IN_PAST", ErrorCode(body));
        (status, body) = await shop.Owner.PostAsync($"/api/accounts/{shop.Id}/broadcasts/{id}/schedule", new { scheduledAt = DateTime.UtcNow.AddDays(91) });
        Assert.Equal("SCHEDULE_TOO_FAR", ErrorCode(body));

        var at = DateTime.UtcNow.AddHours(3);
        var scheduled = await ScheduleAsync(shop, id, at);
        Assert.Equal("Scheduled", scheduled.GetProperty("status").GetString());
        await app.RunJobsAsync();
        Assert.Empty(Line[shop.Token].Sent);   // 時間還沒到

        // 預約中不能改、不能刪
        (status, body) = await shop.Owner.PutAsync($"/api/accounts/{shop.Id}/broadcasts/{id}", new { name = "x", audience = "All", messages = new[] { Text("x") } });
        Assert.Equal("BROADCAST_NOT_DRAFT", ErrorCode(body));
        (status, body) = await shop.Owner.DeleteAsync($"/api/accounts/{shop.Id}/broadcasts/{id}");
        Assert.Equal("BROADCAST_ACTIVE", ErrorCode(body));

        var cancelled = await shop.Owner.OkAsync(shop.Owner.PostAsync($"/api/accounts/{shop.Id}/broadcasts/{id}/cancel"));
        Assert.Equal("Draft", cancelled.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, cancelled.GetProperty("scheduledAt").ValueKind);

        // 取消後原本的工作就算時間到了也不會發
        await MakeJobsDueAsync();
        await app.RunJobsAsync();
        Assert.Empty(Line[shop.Token].Sent);
        Assert.Equal("Draft", (await DetailAsync(shop, id)).GetProperty("broadcast").GetProperty("status").GetString());

        // 重新預約、再改成立即發送：兩個工作都到期，只有最新的那個會發
        await ScheduleAsync(shop, id, DateTime.UtcNow.AddHours(5));
        await shop.Owner.OkAsync(shop.Owner.PostAsync($"/api/accounts/{shop.Id}/broadcasts/{id}/cancel"));
        await ScheduleAsync(shop, id, null);
        await MakeJobsDueAsync();
        await app.RunJobsAsync();
        Assert.Single(Line[shop.Token].Sent);
        Assert.Equal("Sent", (await DetailAsync(shop, id)).GetProperty("broadcast").GetProperty("status").GetString());

        (status, body) = await shop.Owner.PostAsync($"/api/accounts/{shop.Id}/broadcasts/{id}/cancel");
        Assert.Equal("BROADCAST_NOT_SCHEDULED", ErrorCode(body));
    }

    [Fact]
    public async Task 分眾有預約中的推播就不能刪_分眾刪掉的話推播標失敗()
    {
        var shop = await NewShopAsync(3);
        var segment = await SegmentAsync(shop, "常客", new { });
        var id = await CreateAsync(shop, new { name = "給常客", audience = "Segment", segmentId = segment, messages = new[] { Text("謝謝") } });
        await ScheduleAsync(shop, id, DateTime.UtcNow.AddHours(1));

        var (_, body) = await shop.Owner.DeleteAsync($"/api/accounts/{shop.Id}/segments/{segment}");
        Assert.Equal("SEGMENT_IN_USE", ErrorCode(body));

        await shop.Owner.OkAsync(shop.Owner.PostAsync($"/api/accounts/{shop.Id}/broadcasts/{id}/cancel"));
        await shop.Owner.OkAsync(shop.Owner.DeleteAsync($"/api/accounts/{shop.Id}/segments/{segment}"));

        // 分眾沒了：草稿還在，但對象被清掉，發送時會要求重選
        var draft = (await DetailAsync(shop, id)).GetProperty("broadcast");
        Assert.Equal(JsonValueKind.Null, draft.GetProperty("segmentId").ValueKind);
        (_, body) = await shop.Owner.PostAsync($"/api/accounts/{shop.Id}/broadcasts/{id}/schedule");
        Assert.Equal("SEGMENT_NOT_FOUND", ErrorCode(body));
    }

    [Fact]
    public async Task 測試發送_最多10位_封鎖的好友不行()
    {
        var shop = await NewShopAsync(12);
        var ids = await FriendIdsAsync(shop.Id);

        var result = await shop.Owner.OkAsync(shop.Owner.PostAsync($"/api/accounts/{shop.Id}/broadcasts/test",
            new { messages = new[] { Text("測試一下") }, friendIds = ids.Take(2) }));
        Assert.Equal(2, result.GetProperty("recipients").GetInt32());
        var sent = Assert.Single(Line[shop.Token].Sent);
        Assert.Equal("multicast", sent.Kind);
        Assert.Equal(2, sent.To.Count);

        var (_, body) = await shop.Owner.PostAsync($"/api/accounts/{shop.Id}/broadcasts/test", new { messages = new[] { Text("x") }, friendIds = ids.Take(11) });
        Assert.Equal("TEST_TOO_MANY", ErrorCode(body));
        (_, body) = await shop.Owner.PostAsync($"/api/accounts/{shop.Id}/broadcasts/test", new { messages = new[] { Text("x") }, friendIds = Array.Empty<Guid>() });
        Assert.Equal("TEST_NO_RECIPIENT", ErrorCode(body));
        (_, body) = await shop.Owner.PostAsync($"/api/accounts/{shop.Id}/broadcasts/test", new { messages = new[] { Text("") }, friendIds = ids.Take(1) });
        Assert.Equal("MESSAGE_INVALID", ErrorCode(body));

        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await db.LineFriends.Where(f => f.Id == ids[0]).ExecuteUpdateAsync(s => s.SetProperty(f => f.Status, LineFriendStatus.Blocked), Ct);
        }
        (_, body) = await shop.Owner.PostAsync($"/api/accounts/{shop.Id}/broadcasts/test", new { messages = new[] { Text("x") }, friendIds = ids.Take(2) });
        Assert.Equal("TEST_RECIPIENT_INVALID", ErrorCode(body));

        // 本月則數用完：說清楚
        Line[shop.Token].QuotaLimit = 0;
        (_, body) = await shop.Owner.PostAsync($"/api/accounts/{shop.Id}/broadcasts/test", new { messages = new[] { Text("x") }, friendIds = ids.Skip(1).Take(1) });
        Assert.Equal("QUOTA_EXHAUSTED", ErrorCode(body));
    }

    [Fact]
    public async Task 圖片_只收JPG和PNG_最大1MB_公開網址給LINE讀_別的帳號不能用()
    {
        var shop = await NewShopAsync(2);
        var png = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0x0D, 1, 2, 3 };
        var image = await UploadAsync(shop, png, "a.png", "image/png");
        Assert.Equal(HttpStatusCode.OK, image.Status);
        var imageId = image.Body.GetProperty("data").GetProperty("id").GetString();
        Assert.EndsWith($"/media/{imageId}", image.Body.GetProperty("data").GetProperty("url").GetString());

        // 不用登入就讀得到（LINE 的伺服器要來抓），而且可以長期快取
        var res = await app.CreateApiClient().GetAsync($"/media/{imageId}", Ct);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal("image/png", res.Content.Headers.ContentType?.MediaType);
        Assert.Equal(png, await res.Content.ReadAsByteArrayAsync(Ct));
        Assert.Contains("immutable", res.Headers.CacheControl?.ToString());
        Assert.Equal(HttpStatusCode.NotFound, (await app.CreateApiClient().GetAsync($"/media/{Guid.NewGuid()}", Ct)).StatusCode);

        // 副檔名騙不過：看檔案內容
        var fake = await UploadAsync(shop, "<svg onload=alert(1)>"u8.ToArray(), "evil.png", "image/png");
        Assert.Equal("IMAGE_TYPE", ErrorCode(fake.Body));
        var big = new byte[BroadcastService.MaxImageBytes + 1];
        big[0] = 0xFF; big[1] = 0xD8; big[2] = 0xFF;
        Assert.Equal("IMAGE_TOO_LARGE", ErrorCode((await UploadAsync(shop, big, "big.jpg", "image/jpeg")).Body));

        // 圖片訊息：發送時給 LINE 的是公開網址
        var id = await CreateAsync(shop, new { name = "有圖", audience = "All", messages = new object[] { new { type = "image", imageId }, Text("看圖") } });
        await ScheduleAsync(shop, id, null);
        await app.RunJobsAsync();
        Assert.Contains($"/media/{imageId}", Line[shop.Token].Sent.Single().Messages);

        // 別的店家拿這張圖的 ID 來用：找不到
        var other = await NewShopAsync(1);
        var (_, body) = await other.Owner.PostAsync($"/api/accounts/{other.Id}/broadcasts",
            new { name = "偷圖", audience = "All", messages = new[] { new { type = "image", imageId } } });
        Assert.Equal("IMAGE_NOT_FOUND", ErrorCode(body));
    }

    [Fact]
    public async Task 解除綁定官方帳號_推播和圖片一起刪掉()
    {
        var shop = await NewShopAsync(2);
        var png = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0x0D };
        var imageId = Guid.Parse((await UploadAsync(shop, png, "a.png", "image/png")).Body.GetProperty("data").GetProperty("id").GetString()!);
        var id = await CreateAsync(shop, new { name = "會被刪", audience = "All", messages = new[] { Text("https://example.com/x") } });
        await ScheduleAsync(shop, id, null);
        await app.RunJobsAsync();

        await shop.Owner.OkAsync(shop.Owner.DeleteAsync($"/api/accounts/{shop.Id}"));

        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.False(await db.Broadcasts.AnyAsync(b => b.AccountId == shop.Id, Ct));
        Assert.False(await db.BroadcastBatches.AnyAsync(b => b.BroadcastId == Guid.Parse(id), Ct));
        Assert.False(await db.TrackedLinks.AnyAsync(l => l.AccountId == shop.Id, Ct));
        Assert.False(await db.MessageImages.AnyAsync(i => i.AccountId == shop.Id, Ct));
        Assert.False(await db.MediaBlobs.AnyAsync(b => b.Id == imageId, Ct));   // 圖片檔案本身也刪掉
    }

    // ---------- 工具 ----------

    private sealed record Shop(Api Owner, Guid Id, string Token);

    private static object Text(string text) => new { type = "text", text };

    private async Task<Shop> NewShopAsync(int followers)
    {
        var owner = await _anon.SignUpAsync(Api.NewEmail("bc"));
        var token = "token-" + Guid.NewGuid().ToString("N");
        Line[token].AddFollowers(Enumerable.Range(0, followers).Select(_ => "U" + Guid.NewGuid().ToString("N")));
        var account = await owner.AddAccountAsync(token: token);
        await app.RunJobsAsync();   // 匯入好友
        return new Shop(owner, Guid.Parse(account.GetProperty("id").GetString()!), token);
    }

    private async Task<string> CreateAsync(Shop shop, object input) =>
        (await shop.Owner.OkAsync(shop.Owner.PostAsync($"/api/accounts/{shop.Id}/broadcasts", input))).GetProperty("id").GetString()!;

    private Task<JsonElement> ScheduleAsync(Shop shop, string id, DateTime? scheduledAt) =>
        shop.Owner.OkAsync(shop.Owner.PostAsync($"/api/accounts/{shop.Id}/broadcasts/{id}/schedule", new { scheduledAt }));

    private Task<JsonElement> DetailAsync(Shop shop, string id) =>
        shop.Owner.OkAsync(shop.Owner.GetAsync($"/api/accounts/{shop.Id}/broadcasts/{id}"));

    private async Task<Guid> SegmentAsync(Shop shop, string name, object conditions) =>
        Guid.Parse((await shop.Owner.OkAsync(shop.Owner.PostAsync($"/api/accounts/{shop.Id}/segments", new { name, conditions })))
            .GetProperty("id").GetString()!);

    private async Task<List<BroadcastBatchEntity>> BatchesAsync(string broadcastId)
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await db.BroadcastBatches.AsNoTracking().Where(b => b.BroadcastId == Guid.Parse(broadcastId)).OrderBy(b => b.Number).ToListAsync(Ct);
    }

    private async Task<Guid[]> FriendIdsAsync(Guid accountId)
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await db.LineFriends.AsNoTracking().Where(f => f.AccountId == accountId).OrderBy(f => f.Id).Select(f => f.Id).ToArrayAsync(Ct);
    }

    /// <summary>把等待中的背景工作改成現在就到期（模擬時間過去、重試間隔到了）</summary>
    private async Task MakeJobsDueAsync()
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var past = DateTime.UtcNow.AddSeconds(-1);
        await db.BackgroundJobs.Where(j => j.Status == BackgroundJobStatus.Pending)
            .ExecuteUpdateAsync(s => s.SetProperty(j => j.RunAfter, past), Ct);
    }

    private async Task<(HttpStatusCode Status, JsonElement Body)> UploadAsync(Shop shop, byte[] bytes, string fileName, string contentType)
    {
        var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        form.Add(file, "file", fileName);
        var req = new HttpRequestMessage(HttpMethod.Post, $"/api/accounts/{shop.Id}/message-images") { Content = form };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", shop.Owner.Token);
        var res = await app.CreateApiClient().SendAsync(req, Ct);
        var text = await res.Content.ReadAsStringAsync(Ct);
        return (res.StatusCode, JsonDocument.Parse(text).RootElement.Clone());
    }

    private static string? ErrorCode(JsonElement body) => body.GetProperty("error").GetProperty("code").GetString();
}
