using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace LineConsole.Tests.Demo;

/// <summary>
/// 展示模式的端到端測試：啟動整個 API（SQLite 記憶體資料庫＋模擬 LINE＋展示資料），用 HTTP 走一遍。
/// 這也是 M1「clone 下來、不需要任何帳號就能用」的驗收。
/// </summary>
public sealed class DemoModeTests : IClassFixture<DemoModeTests.DemoApp>
{
    private readonly HttpClient _client;

    public DemoModeTests(DemoApp app)
    {
        _client = app.CreateApiClient();
    }

    public sealed class DemoApp : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder) =>
            builder.UseTestEnvironment().UseSetting("LineConsole:Mode", "Demo")
                .UseSetting("LineConsole:Scheduler:Enabled", "false");   // 測試自己控制時間，不讓背景服務照真實時間跑
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<JsonElement> LoginAsync(string email, string password)
    {
        var res = await _client.PostAsJsonAsync("/api/auth/login", new { email, password }, Ct);
        res.EnsureSuccessStatusCode();
        return (await res.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("data");
    }

    private HttpRequestMessage Get(string url, string token)
    {
        var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return req;
    }

    /// <summary>目前工作區的官方帳號</summary>
    private async Task<List<JsonElement>> AccountsAsync(string token)
    {
        var res = await _client.SendAsync(Get("/api/accounts", token), Ct);
        res.EnsureSuccessStatusCode();
        return (await res.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("data").EnumerateArray().ToList();
    }

    [Fact]
    public async Task 系統資訊_告訴前端這是展示模式和展示帳號()
    {
        var body = await _client.GetFromJsonAsync<JsonElement>("/api/system/info", Ct);
        var data = body.GetProperty("data");
        Assert.Equal("Demo", data.GetProperty("mode").GetString());
        Assert.Equal("demo@lineconsole.dev", data.GetProperty("demoAccount").GetProperty("email").GetString());
    }

    [Fact]
    public async Task 展示帳號登入後_看得到兩個官方帳號和圖文選單()
    {
        var login = await LoginAsync("demo@lineconsole.dev", "Demo1234");
        var token = login.GetProperty("token").GetString()!;
        var workspaces = login.GetProperty("user").GetProperty("workspaces").EnumerateArray().ToList();
        Assert.Equal("LineConsole 示範店家", Assert.Single(workspaces).GetProperty("name").GetString());
        Assert.Equal("Owner", workspaces[0].GetProperty("role").GetString());

        var accounts = await AccountsAsync(token);
        Assert.Equal(2, accounts.Count);

        // 兩種店家：咖啡館（中用量、認證、設定都好了）、選物店（輕用量、一般帳號、還沒確認關掉 LINE 自動回應）
        var cafeAccount = accounts.Single(a => a.GetProperty("channelName").GetString() == "LineConsole 咖啡館");
        Assert.Equal("Standard", cafeAccount.GetProperty("plan").GetString());
        Assert.True(cafeAccount.GetProperty("followersApiAvailable").GetBoolean());
        Assert.True(cafeAccount.GetProperty("lineAutoReplyOffConfirmed").GetBoolean());
        // 展示模式的 LINE 是模擬的，Webhook 會設定成功，自動回覆的功能才不會顯示被鎖
        Assert.Equal("Configured", cafeAccount.GetProperty("webhookStatus").GetString());
        var shopAccount = accounts.Single(a => a.GetProperty("channelName").GetString() == "LineConsole 選物店");
        Assert.Equal("Light", shopAccount.GetProperty("plan").GetString());
        Assert.False(shopAccount.GetProperty("followersApiAvailable").GetBoolean());
        Assert.False(shopAccount.GetProperty("lineAutoReplyOffConfirmed").GetBoolean());

        var cafe = accounts.Single(a => a.GetProperty("channelName").GetString() == "LineConsole 咖啡館").GetProperty("id").GetString();
        var res = await _client.SendAsync(Get($"/api/accounts/{cafe}/richmenu/list-with-preview", token), Ct);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);

        var menus = (await res.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("data").EnumerateArray().ToList();
        Assert.Equal(3, menus.Count);
        Assert.All(menus, m => Assert.False(string.IsNullOrEmpty(m.GetProperty("imageBase64").GetString())));

        var def = await _client.SendAsync(Get($"/api/accounts/{cafe}/richmenu/default", token), Ct);
        Assert.Equal(HttpStatusCode.OK, def.StatusCode);
    }

    [Fact]
    public async Task 展示資料有標籤_自動貼標_分眾和分眾選單()
    {
        var token = (await LoginAsync("demo@lineconsole.dev", "Demo1234")).GetProperty("token").GetString()!;
        var cafe = (await AccountsAsync(token)).First(a => a.GetProperty("channelName").GetString() == "LineConsole 咖啡館").GetProperty("id").GetString();

        async Task<JsonElement> Data(string url)
        {
            var res = await _client.SendAsync(Get(url, token), Ct);
            res.EnsureSuccessStatusCode();
            return (await res.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("data");
        }

        var tags = (await Data($"/api/accounts/{cafe}/tags")).EnumerateArray().ToDictionary(t => t.GetProperty("name").GetString()!, t => t);
        Assert.Equal(7, tags.Count);
        Assert.True(tags["對優惠有興趣"].GetProperty("friendCount").GetInt32() > 0);   // 歷史訊息裡有「優惠」，規則自動貼的
        Assert.True(tags["想邀請朋友"].GetProperty("friendCount").GetInt32() > 0);     // 點了會員選單的 Postback 區塊
        Assert.Equal(4, (await Data($"/api/accounts/{cafe}/tag-rules")).GetArrayLength());

        var segments = (await Data($"/api/accounts/{cafe}/segments")).EnumerateArray().ToList();
        Assert.Equal(3, segments.Count);
        var members = segments.First(s => s.GetProperty("name").GetString() == "VIP 與常客");
        Assert.True(members.GetProperty("usedByMenuRule").GetBoolean());

        // 分眾選單套用完成：VIP 與常客都綁上會員專區選單
        var menus = await Data($"/api/accounts/{cafe}/segment-menus");
        Assert.Equal("succeeded", menus.GetProperty("lastSync").GetProperty("status").GetString());
        var rule = menus.GetProperty("rules")[0];
        Assert.Equal("會員專區選單", rule.GetProperty("richMenuName").GetString());
        Assert.True(rule.GetProperty("applied").GetInt32() > 0);
        Assert.Equal(members.GetProperty("count").GetInt32(), rule.GetProperty("applied").GetInt32());
    }

    [Fact]
    public async Task 展示資料有推播_已發送的有點擊_明天的預約_草稿()
    {
        var token = (await LoginAsync("demo@lineconsole.dev", "Demo1234")).GetProperty("token").GetString()!;
        var cafe = (await AccountsAsync(token)).First(a => a.GetProperty("channelName").GetString() == "LineConsole 咖啡館").GetProperty("id").GetString();

        async Task<JsonElement> Data(string url)
        {
            var res = await _client.SendAsync(Get(url, token), Ct);
            res.EnsureSuccessStatusCode();
            return (await res.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("data");
        }

        var list = (await Data($"/api/accounts/{cafe}/broadcasts")).GetProperty("items").EnumerateArray()
            .ToDictionary(b => b.GetProperty("name").GetString()!, b => b);
        Assert.Equal(4, list.Count);

        var all = list["三週年慶開跑"];
        Assert.Equal("Sent", all.GetProperty("status").GetString());
        Assert.Equal("All", all.GetProperty("audience").GetString());
        Assert.True(all.GetProperty("sentCount").GetInt32() > 100, all.ToString());
        Assert.True(all.GetProperty("clicks").GetInt32() > 0, all.ToString());
        Assert.True(all.GetProperty("startedAt").GetDateTime() < DateTime.UtcNow.AddDays(-9), all.ToString());

        var members = list["會員限定：拿鐵第二杯半價"];
        Assert.Equal("Segment", members.GetProperty("audience").GetString());
        Assert.Equal("VIP 與常客", members.GetProperty("segmentName").GetString());
        Assert.Equal(30, members.GetProperty("sentCount").GetInt32());   // 常客 30 位（VIP 都在裡面）
        Assert.True(members.GetProperty("clicks").GetInt32() > 0, members.ToString());
        Assert.Equal(12, members.GetProperty("clickers").GetInt32());   // 個人連結：30 × 41% 位點過，知道是誰
        Assert.Equal("對優惠有興趣", members.GetProperty("clickTag").GetProperty("name").GetString());

        var scheduled = list["聖誕節預購開跑"];
        Assert.Equal("Scheduled", scheduled.GetProperty("status").GetString());
        Assert.True(scheduled.GetProperty("scheduledAt").GetDateTime() > DateTime.UtcNow, scheduled.ToString());
        Assert.Equal("Draft", list["新品試喝（草稿）"].GetProperty("status").GetString());

        var quota = await Data($"/api/accounts/{cafe}/broadcasts/quota");
        Assert.True(quota.GetProperty("available").GetBoolean(), quota.ToString());
        Assert.True(quota.GetProperty("used").GetInt32() > 0, quota.ToString());
        Assert.Equal(quota.GetProperty("limit").GetInt32() - quota.GetProperty("used").GetInt32(), quota.GetProperty("remaining").GetInt32());
    }

    [Fact]
    public async Task 展示資料有自動回覆_回覆紀錄看得到歡迎_關鍵字_AI和轉真人()
    {
        var token = (await LoginAsync("demo@lineconsole.dev", "Demo1234")).GetProperty("token").GetString()!;
        var accounts = await AccountsAsync(token);
        string Id(string name) => accounts.First(a => a.GetProperty("channelName").GetString() == name).GetProperty("id").GetString()!;

        async Task<JsonElement> Data(string url)
        {
            var res = await _client.SendAsync(Get(url, token), Ct);
            res.EnsureSuccessStatusCode();
            return (await res.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("data");
        }

        var cafe = Id("LineConsole 咖啡館");
        var settings = await Data($"/api/accounts/{cafe}/auto-reply");
        Assert.True(settings.GetProperty("welcomeEnabled").GetBoolean());
        Assert.True(settings.GetProperty("awayEnabled").GetBoolean());
        Assert.True(settings.GetProperty("aiEnabled").GetBoolean());
        Assert.Equal("週一 08:00–20:00；週二 休息；週三～週五 08:00–20:00；週六、週日 09:00–21:00", settings.GetProperty("hoursSummary").GetString());
        Assert.True(settings.GetProperty("ai").GetProperty("available").GetBoolean());
        Assert.Equal(3, settings.GetProperty("ai").GetProperty("usedThisMonth").GetInt32());   // 兩則 AI 回答＋一則轉真人
        Assert.Equal("DeepSeek，伺服器在中國", settings.GetProperty("ai").GetProperty("provider").GetString());   // 隱私說明：預設送到 DeepSeek

        var rules = (await Data($"/api/accounts/{cafe}/auto-reply/rules")).EnumerateArray().ToList();
        Assert.Equal(["菜單", "營業時間", "集點卡", "訂位", "本週優惠"], rules.Select(r => r.GetProperty("name").GetString()));
        Assert.Equal(1, rules[1].GetProperty("hitCount").GetInt32());

        var logs = (await Data($"/api/accounts/{cafe}/auto-reply/logs")).GetProperty("items").EnumerateArray().ToList();
        Assert.All(logs, l => Assert.Equal("Sent", l.GetProperty("status").GetString()));
        var byText = logs.Where(l => l.GetProperty("incomingText").ValueKind == JsonValueKind.String)
            .ToDictionary(l => l.GetProperty("incomingText").GetString()!, l => l);
        Assert.Single(logs, l => l.GetProperty("kind").GetString() == "Welcome");
        Assert.Equal("Keyword", byText["請問營業時間？"].GetProperty("kind").GetString());
        Assert.Contains("燕麥奶", byText["拿鐵可以換燕麥奶嗎？"].GetProperty("replyText").GetString());
        Assert.Contains("插座", byText["靠窗座位有插座嗎？"].GetProperty("replyText").GetString());
        var complaint = byText["我上週買的蛋糕有問題，想客訴"];
        Assert.Equal("Ai", complaint.GetProperty("kind").GetString());
        Assert.True(complaint.GetProperty("handoff").GetBoolean());

        var tags = (await Data($"/api/accounts/{cafe}/tags")).EnumerateArray().ToDictionary(t => t.GetProperty("name").GetString()!, t => t);
        Assert.Equal(1, tags["需要真人回覆"].GetProperty("friendCount").GetInt32());

        // 選物店只開歡迎訊息
        var shop = await Data($"/api/accounts/{Id("LineConsole 選物店")}/auto-reply");
        Assert.True(shop.GetProperty("welcomeEnabled").GetBoolean());
        Assert.False(shop.GetProperty("aiEnabled").GetBoolean());
    }

    [Fact]
    public async Task 新註冊的使用者_拿不到展示帳號的官方帳號()
    {
        var demo = await LoginAsync("demo@lineconsole.dev", "Demo1234");
        var demoAccountId = (await AccountsAsync(demo.GetProperty("token").GetString()!))[0].GetProperty("id").GetString();

        var email = $"mallory-{Guid.NewGuid():N}@example.com";
        var register = await _client.PostAsJsonAsync("/api/auth/register", new
        {
            email,
            password = "Passw0rd",
            displayName = "Mallory"
        }, Ct);
        register.EnsureSuccessStatusCode();
        var mallory = await LoginAsync(email, "Passw0rd");
        Assert.Empty(await AccountsAsync(mallory.GetProperty("token").GetString()!));   // 自己的新工作區是空的

        var res = await _client.SendAsync(Get($"/api/accounts/{demoAccountId}/richmenu/list", mallory.GetProperty("token").GetString()!), Ct);
        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
    }

    [Fact]
    public async Task 沒帶Token_呼叫API回401()
    {
        var res = await _client.GetAsync($"/api/accounts/{Guid.NewGuid()}/richmenu/list", Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
    }

    [Fact]
    public async Task 不存在的API回404_JSON而不是前端頁面()
    {
        var res = await _client.GetAsync("/api/not-a-real-endpoint", Ct);
        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
        Assert.Equal("application/json", res.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task 前端頁面不用登入()
    {
        // 有沒有建置前端（wwwroot）會影響是 200 還是 404，但一定不能是 401
        var res = await _client.GetAsync("/auth/login", Ct);
        Assert.NotEqual(HttpStatusCode.Unauthorized, res.StatusCode);
    }
}
