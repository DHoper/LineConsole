using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using LineConsole.Application.AutoReplies;
using LineConsole.Application.Webhooks;
using LineConsole.Infrastructure.Data;
using LineConsole.Infrastructure.Demo;
using LineConsole.Infrastructure.Demo.FakeLine;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LineConsole.Tests.Saas;

/// <summary>
/// M9 自動回覆：歡迎訊息、關鍵字回覆（順便貼標籤）、營業時間外回覆、AI 客服（額度、期限、轉真人）、回覆紀錄。
/// 事件走正式的 Webhook 流程（簽章 → 收件匣 → 事件處理），回覆送到模擬的 LINE（記下每次回覆）；AI 用測試自己控制的假 AI。
/// </summary>
public sealed class AutoReplyTests(AutoReplyTests.App app) : IClassFixture<AutoReplyTests.App>
{
    public sealed class ScriptedAi : IAiResponder
    {
        public bool IsAvailable { get; set; } = true;
        public string? UnavailableReason => IsAvailable ? null : "測試：AI 沒開放";
        public ConcurrentQueue<AiQuestion> Questions { get; } = new();
        public Func<AiQuestion, AiAnswer> Answer { get; set; } = q => new AiAnswer("AI：" + q.Question, false, 120, 30);

        public Task<AiAnswer> AnswerAsync(AiQuestion question, CancellationToken ct = default)
        {
            Questions.Enqueue(question);
            return Task.FromResult(Answer(question));
        }
    }

    public sealed class App : SaasTestApp
    {
        public ScriptedAi Ai { get; } = new();

        protected override void Configure(IWebHostBuilder builder) =>
            builder.UseSetting("LineConsole:Webhook:WorkerEnabled", "false")
                .UseSetting("LineConsole:Ai:MonthlyLimit", "6")
                .UseSetting("LineConsole:Ai:PerFriendHourlyLimit", "2")
                .ConfigureTestServices(s => s.AddSingleton<IAiResponder>(Ai));
    }

    private readonly Api _anon = new(app.CreateApiClient());
    private FakeLineStore Line => app.Services.GetRequiredService<FakeLineStore>();
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static object Text(string text) => new { type = "text", text };

    private static object[] Days(bool open, string start = "00:00", string end = "24:00") =>
        Enumerable.Range(0, 7).Select(d => (object)new { day = d, open, ranges = open ? new[] { new { start, end } } : [] }).ToArray();

    // ---------- 歡迎訊息 ----------

    [Fact]
    public async Task 歡迎訊息_加好友時用免費的回覆送出_名字代入_太舊或重送的事件不回()
    {
        var shop = await NewShopAsync(0);
        var (status, body) = await shop.Owner.PutAsync($"/api/accounts/{shop.Id}/auto-reply/welcome", new { enabled = true, messages = Array.Empty<object>() });
        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Equal("MESSAGE_EMPTY", ErrorCode(body));

        // 關閉時還沒寫完也可以先存
        await shop.Owner.OkAsync(shop.Owner.PutAsync($"/api/accounts/{shop.Id}/auto-reply/welcome", new { enabled = false, messages = new[] { Text("") } }));
        var settings = await shop.Owner.OkAsync(shop.Owner.PutAsync($"/api/accounts/{shop.Id}/auto-reply/welcome",
            new { enabled = true, messages = new[] { Text("嗨 {name}，歡迎加入！"), Text("輸入「菜單」看今天的餐點") } }));
        Assert.True(settings.GetProperty("welcomeEnabled").GetBoolean());
        var quotaBefore = Line[shop.Token].QuotaUsed;

        var user = NewUser();
        var follow = Event("follow", user, DateTime.UtcNow);
        await SendAsync(shop, follow);
        var reply = Assert.Single(Line[shop.Token].Replies, r => r.Token == (string)follow["replyToken"]!);
        var messages = JsonNode.Parse(reply.Messages)!.AsArray();
        Assert.Equal(2, messages.Count);
        var greeting = (string)messages[0]!["text"]!;
        Assert.StartsWith("嗨 ", greeting);
        Assert.DoesNotContain("{name}", greeting);
        Assert.Equal(quotaBefore, Line[shop.Token].QuotaUsed);   // 回覆不算 LINE 的則數

        // 太舊的事件（回覆 token 過期）、LINE 重送的事件：不回
        var old = Event("follow", NewUser(), DateTime.UtcNow.AddMinutes(-5));
        var redelivered = Event("follow", NewUser(), DateTime.UtcNow);
        redelivered["deliveryContext"] = new JsonObject { ["isRedelivery"] = true };
        await SendAsync(shop, old, redelivered);
        Assert.DoesNotContain(Line[shop.Token].Replies, r => r.Token == (string)old["replyToken"]! || r.Token == (string)redelivered["replyToken"]!);

        var logs = await LogsAsync(shop);
        var log = Assert.Single(logs.GetProperty("items").EnumerateArray());
        Assert.Equal("Welcome", log.GetProperty("kind").GetString());
        Assert.Equal("Sent", log.GetProperty("status").GetString());
        Assert.StartsWith("嗨 ", log.GetProperty("replyText").GetString());
    }

    // ---------- 關鍵字 ----------

    [Fact]
    public async Task 關鍵字回覆_由上到下第一條符合_全形半形大小寫不分_順便貼標籤_有記次數()
    {
        var shop = await NewShopAsync(0);
        var tag = await TagAsync(shop, "問過營業時間");
        var hours = await RuleAsync(shop, new
        {
            keywords = new[] { "營業時間", "幾點開" }, match = "Contains", messages = new[] { Text("我們每天 10:00–21:00 營業") }, tagIds = new[] { tag }
        });
        Assert.Equal("營業時間", hours.GetProperty("name").GetString());   // 沒填名稱就用第一個關鍵字
        var vip = await RuleAsync(shop, new { name = "VIP", keywords = new[] { "VIP" }, match = "Exact", messages = new[] { Text("VIP 專屬優惠在這裡") } });
        await RuleAsync(shop, new { name = "關掉的", keywords = new[] { "營業" }, match = "Contains", messages = new[] { Text("不該出現") }, enabled = false });

        var user = NewUser();
        var asked = Event("message", user, DateTime.UtcNow, "請問營業時間？");
        var fullWidth = Event("message", user, DateTime.UtcNow, " ｖｉｐ ");
        var notExact = Event("message", user, DateTime.UtcNow, "vip 會員怎麼辦");
        await SendAsync(shop, asked, fullWidth, notExact);

        Assert.Contains("10:00–21:00", ReplyText(shop, asked));
        Assert.Equal("VIP 專屬優惠在這裡", ReplyText(shop, fullWidth));
        Assert.Null(ReplyText(shop, notExact));   // 「完全符合」不能多字；沒有其他設定就不回

        var friend = await FriendAsync(shop, user);
        Assert.Contains(friend.GetProperty("tags").EnumerateArray(), t => t.GetProperty("id").GetString() == tag.ToString());

        var rules = await shop.Owner.OkAsync(shop.Owner.GetAsync($"/api/accounts/{shop.Id}/auto-reply/rules"));
        Assert.Equal(1, rules[0].GetProperty("hitCount").GetInt32());
        Assert.Equal("問過營業時間", rules[0].GetProperty("tags")[0].GetProperty("name").GetString());

        // 換順序：「營業」（包含）排到最前面並打開 → 先符合它
        var ids = rules.EnumerateArray().Select(r => r.GetProperty("id").GetString()!).ToList();
        var reordered = await shop.Owner.OkAsync(shop.Owner.PutAsync($"/api/accounts/{shop.Id}/auto-reply/rules/order", new { ruleIds = new[] { ids[2], ids[0], ids[1] } }));
        Assert.Equal("關掉的", reordered[0].GetProperty("name").GetString());
        await shop.Owner.OkAsync(shop.Owner.PutAsync($"/api/accounts/{shop.Id}/auto-reply/rules/{ids[2]}",
            new { name = "營業", keywords = new[] { "營業" }, match = "Contains", messages = new[] { Text("先對到我") } }));
        var again = Event("message", user, DateTime.UtcNow, "營業時間");
        await SendAsync(shop, again);
        Assert.Equal("先對到我", ReplyText(shop, again));

        // 檢查
        var (status, body) = await shop.Owner.PostAsync($"/api/accounts/{shop.Id}/auto-reply/rules", new { keywords = new[] { " " }, messages = new[] { Text("x") } });
        Assert.Equal("KEYWORD_EMPTY", ErrorCode(body));
        (status, body) = await shop.Owner.PostAsync($"/api/accounts/{shop.Id}/auto-reply/rules", new { keywords = new[] { "a" }, messages = Array.Empty<object>() });
        Assert.Equal("MESSAGE_EMPTY", ErrorCode(body));
        var other = await NewShopAsync(0);
        var otherTag = await TagAsync(other, "別家的");
        (status, body) = await shop.Owner.PostAsync($"/api/accounts/{shop.Id}/auto-reply/rules", new { keywords = new[] { "a" }, messages = new[] { Text("x") }, tagIds = new[] { otherTag } });
        Assert.Equal("TAG_NOT_FOUND", ErrorCode(body));
        (status, body) = await shop.Owner.PutAsync($"/api/accounts/{shop.Id}/auto-reply/rules/order", new { ruleIds = new[] { ids[0] } });
        Assert.Equal("RULE_ORDER_INVALID", ErrorCode(body));

        // 別的店家看不到、改不了
        Assert.Equal(HttpStatusCode.NotFound, (await other.Owner.GetAsync($"/api/accounts/{shop.Id}/auto-reply/rules")).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await other.Owner.DeleteAsync($"/api/accounts/{shop.Id}/auto-reply/rules/{ids[0]}")).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await other.Owner.GetAsync($"/api/accounts/{shop.Id}/auto-reply")).Status);

        await shop.Owner.OkAsync(shop.Owner.DeleteAsync($"/api/accounts/{shop.Id}/auto-reply/rules/{ids[0]}"));
        Assert.Equal(2, (await shop.Owner.OkAsync(shop.Owner.GetAsync($"/api/accounts/{shop.Id}/auto-reply/rules"))).GetArrayLength());
    }

    // ---------- 營業時間外 ----------

    [Fact]
    public async Task 營業時間外_休息時才回_同一位客人3小時內只回一次_營業中不回_時間格式要對()
    {
        var shop = await NewShopAsync(0);
        var (status, body) = await shop.Owner.PutAsync($"/api/accounts/{shop.Id}/auto-reply/away",
            new { enabled = true, messages = new[] { Text("現在休息中，明天回覆您") }, hours = new { days = Days(true, "25:00", "21:00") } });
        Assert.Equal("HOURS_INVALID", ErrorCode(body));
        (status, body) = await shop.Owner.PutAsync($"/api/accounts/{shop.Id}/auto-reply/away",
            new { enabled = true, messages = new[] { Text("x") }, hours = new { days = Days(true).Take(6).ToArray() } });
        Assert.Equal("HOURS_INVALID", ErrorCode(body));

        var settings = await shop.Owner.OkAsync(shop.Owner.PutAsync($"/api/accounts/{shop.Id}/auto-reply/away",
            new { enabled = true, messages = new[] { Text("現在休息中，明天回覆您") }, hours = new { days = Days(false) } }));
        Assert.False(settings.GetProperty("openNow").GetBoolean());
        Assert.Equal("每天 休息", settings.GetProperty("hoursSummary").GetString());

        var user = NewUser();
        var first = Event("message", user, DateTime.UtcNow, "在嗎？");
        var second = Event("message", user, DateTime.UtcNow, "哈囉");
        var sticker = StickerEvent(NewUser());
        await SendAsync(shop, first);
        await SendAsync(shop, second, sticker);
        Assert.Equal("現在休息中，明天回覆您", ReplyText(shop, first));
        Assert.Null(ReplyText(shop, second));                                  // 3 小時內回過了
        Assert.Equal("現在休息中，明天回覆您", ReplyText(shop, sticker));        // 傳貼圖也算

        // 跨夜時段：18:00–02:00
        settings = await shop.Owner.OkAsync(shop.Owner.PutAsync($"/api/accounts/{shop.Id}/auto-reply/away",
            new { enabled = true, messages = new[] { Text("休息中") }, hours = new { days = Days(true, "18:00", "02:00") } }));
        Assert.Equal("每天 18:00–隔天 02:00", settings.GetProperty("hoursSummary").GetString());

        // 每天 24 小時營業：不回
        await shop.Owner.OkAsync(shop.Owner.PutAsync($"/api/accounts/{shop.Id}/auto-reply/away",
            new { enabled = true, messages = new[] { Text("休息中") }, hours = new { days = Days(true) } }));
        var open = Event("message", NewUser(), DateTime.UtcNow, "在嗎？");
        await SendAsync(shop, open);
        Assert.Null(ReplyText(shop, open));
    }

    // ---------- AI ----------

    [Fact]
    public async Task AI客服_沒對到關鍵字才由AI回_帶店家資料和最近對話_要真人時貼標籤_關鍵字優先()
    {
        app.Ai.Answer = q => q.Question.Contains("訂位")
            ? new AiAnswer("好的，我請店員幫您安排訂位", true, 150, 25)
            : new AiAnswer("我們在台北市大安區，捷運站走路 3 分鐘", false, 150, 25);
        var shop = await NewShopAsync(0);
        var handoff = await TagAsync(shop, "要真人回覆");

        var (status, body) = await shop.Owner.PutAsync($"/api/accounts/{shop.Id}/auto-reply/ai", new { enabled = true, knowledge = "  " });
        Assert.Equal("AI_KNOWLEDGE_EMPTY", ErrorCode(body));
        (status, body) = await shop.Owner.PutAsync($"/api/accounts/{shop.Id}/auto-reply/ai", new { enabled = true, knowledge = new string('a', 8001) });
        Assert.Equal("AI_KNOWLEDGE_TOO_LONG", ErrorCode(body));

        var settings = await shop.Owner.OkAsync(shop.Owner.PutAsync($"/api/accounts/{shop.Id}/auto-reply/ai",
            new { enabled = true, knowledge = "地址：台北市大安區\n招牌：手沖咖啡 120 元", handoffTagId = handoff }));
        Assert.True(settings.GetProperty("aiEnabled").GetBoolean());
        Assert.True(settings.GetProperty("ai").GetProperty("available").GetBoolean());
        await RuleAsync(shop, new { keywords = new[] { "菜單" }, match = "Contains", messages = new[] { Text("這是菜單") } });

        var user = NewUser();
        var where = Event("message", user, DateTime.UtcNow, "請問你們在哪裡？");
        await SendAsync(shop, where);
        Assert.Null(ReplyText(shop, where));                    // 先排隊，背景服務才問 AI
        await RunAiAsync();
        Assert.Equal("我們在台北市大安區，捷運站走路 3 分鐘", ReplyText(shop, where));
        var question = app.Ai.Questions.Last(q => q.Question == "請問你們在哪裡？");
        Assert.Contains("手沖咖啡", question.Knowledge);
        Assert.Equal("測試店", question.ShopName);
        Assert.Empty(question.History);

        // 關鍵字優先，不用 AI
        var menu = Event("message", user, DateTime.UtcNow, "可以看菜單嗎");
        await SendAsync(shop, menu);
        Assert.Equal("這是菜單", ReplyText(shop, menu));

        // 要真人：回覆＋貼標籤；AI 看得到剛剛的對話
        var booking = Event("message", user, DateTime.UtcNow, "我想訂位兩位");
        await SendAsync(shop, booking);
        await RunAiAsync();
        Assert.Equal("好的，我請店員幫您安排訂位", ReplyText(shop, booking));
        var bookingQuestion = app.Ai.Questions.Last(q => q.Question == "我想訂位兩位");
        Assert.Equal(["請問你們在哪裡？", "可以看菜單嗎"], bookingQuestion.History.Select(h => h.Customer).ToArray());
        var friend = await FriendAsync(shop, user);
        Assert.Contains(friend.GetProperty("tags").EnumerateArray(), t => t.GetProperty("name").GetString() == "要真人回覆");

        var logs = (await LogsAsync(shop, "Ai")).GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(2, logs.Count);
        Assert.True(logs[0].GetProperty("handoff").GetBoolean());
        Assert.Equal("Sent", logs[0].GetProperty("status").GetString());
        Assert.False(logs[0].TryGetProperty("replyToken", out _));   // 不外流
        Assert.Equal(2, (await shop.Owner.OkAsync(shop.Owner.GetAsync($"/api/accounts/{shop.Id}/auto-reply"))).GetProperty("ai").GetProperty("usedThisMonth").GetInt32());

        // 只在營業時間外：24 小時營業就不用 AI
        await shop.Owner.OkAsync(shop.Owner.PutAsync($"/api/accounts/{shop.Id}/auto-reply/away",
            new { enabled = false, messages = Array.Empty<object>(), hours = new { days = Days(true) } }));
        await shop.Owner.OkAsync(shop.Owner.PutAsync($"/api/accounts/{shop.Id}/auto-reply/ai",
            new { enabled = true, knowledge = "地址：台北市大安區", outsideHoursOnly = true }));
        var daytime = Event("message", NewUser(), DateTime.UtcNow, "在哪裡？");
        await SendAsync(shop, daytime);
        await RunAiAsync();
        Assert.Null(ReplyText(shop, daytime));
    }

    [Fact]
    public async Task AI客服_回覆期限過了不回_出錯記失敗_同一人問太多次和本月額度用完時改走休息回覆_試問也算次數()
    {
        app.Ai.Answer = q => q.Question == "壞掉"
            ? throw new AiUnavailableException("AI 服務暫時沒有回應，請稍後再試")
            : new AiAnswer("AI 的回答", false, 100, 20);
        var shop = await NewShopAsync(0);
        await shop.Owner.OkAsync(shop.Owner.PutAsync($"/api/accounts/{shop.Id}/auto-reply/away",
            new { enabled = true, messages = new[] { Text("休息中，明天回覆") }, hours = new { days = Days(false) } }));
        await shop.Owner.OkAsync(shop.Owner.PutAsync($"/api/accounts/{shop.Id}/auto-reply/ai", new { enabled = true, knowledge = "店家資料" }));

        // 1. 排隊太久（回覆 token 過期）：不回
        var late = Event("message", NewUser(), DateTime.UtcNow, "晚到的");
        await SendAsync(shop, late);
        await ExpireQueuedAsync();
        await RunAiAsync();
        Assert.Null(ReplyText(shop, late));

        // 2. AI 出錯：記失敗，不亂回
        var broken = Event("message", NewUser(), DateTime.UtcNow, "壞掉");
        await SendAsync(shop, broken);
        await RunAiAsync();
        Assert.Null(ReplyText(shop, broken));

        // 3. 同一位客人一小時內最多 2 次（測試設定）：第 3 次改走休息回覆
        var chatty = NewUser();
        var c1 = Event("message", chatty, DateTime.UtcNow, "第一題");
        var c2 = Event("message", chatty, DateTime.UtcNow, "第二題");
        var c3 = Event("message", chatty, DateTime.UtcNow, "第三題");
        await SendAsync(shop, c1, c2, c3);
        await RunAiAsync();
        Assert.Equal("AI 的回答", ReplyText(shop, c1));
        Assert.Equal("AI 的回答", ReplyText(shop, c2));
        Assert.Equal("休息中，明天回覆", ReplyText(shop, c3));

        var kinds = (await LogsAsync(shop)).GetProperty("items").EnumerateArray()
            .Select(l => (Kind: l.GetProperty("kind").GetString(), Status: l.GetProperty("status").GetString(), Text: l.GetProperty("incomingText").GetString())).ToList();
        Assert.Contains(("Ai", "Skipped", "晚到的"), kinds);
        Assert.Contains(("Ai", "Failed", "壞掉"), kinds);
        Assert.Contains(("Ai", "Skipped", "第三題"), kinds);
        Assert.Contains(("Away", "Sent", "第三題"), kinds);

        // 4. 本月額度 6 次（測試設定）：過期、出錯、被擋下的不算 → 已用 2 次，再試問 4 次就滿了
        var usage = (await shop.Owner.OkAsync(shop.Owner.GetAsync($"/api/accounts/{shop.Id}/auto-reply"))).GetProperty("ai");
        Assert.Equal(2, usage.GetProperty("usedThisMonth").GetInt32());
        Assert.Equal(6, usage.GetProperty("monthlyLimit").GetInt32());
        for (var i = 0; i < 4; i++)
        {
            var test = await shop.Owner.OkAsync(shop.Owner.PostAsync($"/api/accounts/{shop.Id}/auto-reply/ai/test", new { question = $"試問 {i}" }));
            Assert.Equal("AI 的回答", test.GetProperty("reply").GetString());
        }
        var (status, body) = await shop.Owner.PostAsync($"/api/accounts/{shop.Id}/auto-reply/ai/test", new { question = "再一題" });
        Assert.Equal("AI_QUOTA_EXCEEDED", ErrorCode(body));

        var overQuota = Event("message", NewUser(), DateTime.UtcNow, "額度用完了嗎");
        await SendAsync(shop, overQuota);
        await RunAiAsync();
        Assert.Equal("休息中，明天回覆", ReplyText(shop, overQuota));

        // 平台沒開放 AI：不能打開
        app.Ai.IsAvailable = false;
        try
        {
            (status, body) = await shop.Owner.PutAsync($"/api/accounts/{shop.Id}/auto-reply/ai", new { enabled = true, knowledge = "店家資料" });
            Assert.Equal("AI_UNAVAILABLE", ErrorCode(body));
            Assert.False((await shop.Owner.OkAsync(shop.Owner.GetAsync($"/api/accounts/{shop.Id}/auto-reply"))).GetProperty("ai").GetProperty("available").GetBoolean());
        }
        finally
        {
            app.Ai.IsAvailable = true;
        }
    }

    [Fact]
    public async Task 刪除官方帳號_自動回覆的設定規則紀錄一起刪()
    {
        var shop = await NewShopAsync(0);
        var tag = await TagAsync(shop, "AI 轉真人");
        await shop.Owner.OkAsync(shop.Owner.PutAsync($"/api/accounts/{shop.Id}/auto-reply/welcome", new { enabled = true, messages = new[] { Text("歡迎") } }));
        await shop.Owner.OkAsync(shop.Owner.PutAsync($"/api/accounts/{shop.Id}/auto-reply/ai", new { enabled = true, knowledge = "資料", handoffTagId = tag }));
        await RuleAsync(shop, new { keywords = new[] { "hi" }, messages = new[] { Text("hello") } });
        await SendAsync(shop, Event("follow", NewUser(), DateTime.UtcNow));

        await shop.Owner.OkAsync(shop.Owner.DeleteAsync($"/api/accounts/{shop.Id}"));

        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.False(await db.AutoReplySettings.AnyAsync(s => s.AccountId == shop.Id, Ct));
        Assert.False(await db.AutoReplyRules.AnyAsync(r => r.AccountId == shop.Id, Ct));
        Assert.False(await db.AutoReplyLogs.AnyAsync(l => l.AccountId == shop.Id, Ct));
    }

    // ---------- 工具 ----------

    private sealed record Shop(Api Owner, Guid Id, string Token);

    private async Task<Shop> NewShopAsync(int followers)
    {
        var owner = await _anon.SignUpAsync(Api.NewEmail("reply"));
        var token = "token-" + Guid.NewGuid().ToString("N");
        Line[token].AddFollowers(Enumerable.Range(0, followers).Select(_ => NewUser()));
        var account = await owner.AddAccountAsync(token: token);
        await app.RunJobsAsync();
        return new Shop(owner, Guid.Parse(account.GetProperty("id").GetString()!), token);
    }

    private static string NewUser() => "U" + Guid.NewGuid().ToString("N");

    private static JsonObject Event(string type, string userId, DateTime at, string? text = null) =>
        DemoWebhookSimulator.Event(type, userId, at, Random.Shared, text: text);

    private static JsonObject StickerEvent(string userId)
    {
        var e = Event("message", userId, DateTime.UtcNow, "");
        e["message"] = new JsonObject { ["id"] = "1", ["type"] = "sticker", ["packageId"] = "446", ["stickerId"] = "1988" };
        return e;
    }

    /// <summary>簽章後送進 Webhook，再處理收件匣（自動回覆在這時發生）</summary>
    private async Task SendAsync(Shop shop, params JsonObject[] events)
    {
        using var scope = app.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<DemoWebhookSimulator>().SendAsync(shop.Id, events, Ct);
        var processor = scope.ServiceProvider.GetRequiredService<IWebhookEventProcessor>();
        while (await processor.ProcessPendingAsync(100, Ct) > 0)
        {
        }
    }

    private async Task RunAiAsync()
    {
        using var scope = app.Services.CreateScope();
        var runner = scope.ServiceProvider.GetRequiredService<IAiReplyRunner>();
        while (await runner.RunPendingAsync(4, Ct) > 0)
        {
        }
    }

    /// <summary>把排隊中的 AI 回覆改成「事件是 2 分鐘前發生的」（模擬排太久，LINE 的回覆 token 過期）</summary>
    private async Task ExpireQueuedAsync()
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var past = DateTime.UtcNow.AddMinutes(-2);
        await db.AutoReplyLogs.Where(l => l.Status == AutoReplyStatus.Pending).ExecuteUpdateAsync(s => s.SetProperty(l => l.EventAt, past), Ct);
    }

    /// <summary>這個事件收到的回覆（第一則文字）；沒回就是 null</summary>
    private string? ReplyText(Shop shop, JsonObject e)
    {
        var reply = Line[shop.Token].Replies.Where(r => r.Token == (string)e["replyToken"]!).ToList();
        return reply.Count == 0 ? null : (string?)JsonNode.Parse(reply.Single().Messages)![0]!["text"];
    }

    private async Task<Guid> TagAsync(Shop shop, string name) =>
        Guid.Parse((await shop.Owner.OkAsync(shop.Owner.PostAsync($"/api/accounts/{shop.Id}/tags", new { name }))).GetProperty("id").GetString()!);

    private Task<JsonElement> RuleAsync(Shop shop, object input) =>
        shop.Owner.OkAsync(shop.Owner.PostAsync($"/api/accounts/{shop.Id}/auto-reply/rules", input));

    private Task<JsonElement> LogsAsync(Shop shop, string? kind = null) =>
        shop.Owner.OkAsync(shop.Owner.GetAsync($"/api/accounts/{shop.Id}/auto-reply/logs{(kind is null ? "" : "?kind=" + kind)}"));

    private async Task<JsonElement> FriendAsync(Shop shop, string lineUserId)
    {
        var list = await shop.Owner.OkAsync(shop.Owner.GetAsync($"/api/accounts/{shop.Id}/friends?pageSize=100"));
        return list.GetProperty("items").EnumerateArray().Single(f => f.GetProperty("lineUserId").GetString() == lineUserId);
    }

    private static string? ErrorCode(JsonElement body) => body.GetProperty("error").GetProperty("code").GetString();
}
