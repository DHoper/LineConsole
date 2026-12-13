using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using LineConsole.Application.Webhooks;
using LineConsole.Domain.Entities;
using LineConsole.Infrastructure.Data;
using LineConsole.Infrastructure.Data.EfEntities;
using LineConsole.Infrastructure.Demo;
using LineConsole.Infrastructure.Demo.FakeLine;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LineConsole.Tests.Saas;

/// <summary>
/// M7 標籤、自動貼標、分眾、依分眾顯示不同圖文選單、CSV 匯入匯出。
/// 好友用「匯入好友」建立（模擬 LINE 的好友名單），事件走正式的 Webhook 流程（簽章 → 收件匣 → 事件處理）。
/// </summary>
public sealed class TagSegmentTests(TagSegmentTests.App app) : IClassFixture<TagSegmentTests.App>
{
    public sealed class App : SaasTestApp
    {
        protected override void Configure(IWebHostBuilder builder) =>
            builder.UseSetting("LineConsole:Webhook:WorkerEnabled", "false");
    }

    private readonly Api _anon = new(app.CreateApiClient());
    private FakeLineStore Line => app.Services.GetRequiredService<FakeLineStore>();
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // ---------- 標籤 ----------

    [Fact]
    public async Task 標籤_新增改名刪除_同一個帳號名稱不能重複_別的店家看不到()
    {
        var shop = await NewShopAsync(0);
        var vip = await shop.Owner.OkAsync(shop.Owner.PostAsync($"/api/accounts/{shop.Id}/tags", new { name = " VIP ", color = "amber" }));
        Assert.Equal("VIP", vip.GetProperty("name").GetString());
        Assert.Equal("amber", vip.GetProperty("color").GetString());

        var (status, body) = await shop.Owner.PostAsync($"/api/accounts/{shop.Id}/tags", new { name = "VIP" });
        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Equal("TAG_DUPLICATED", ErrorCode(body));

        var tagId = vip.GetProperty("id").GetString();
        var renamed = await shop.Owner.OkAsync(shop.Owner.PutAsync($"/api/accounts/{shop.Id}/tags/{tagId}", new { name = "超級 VIP", color = "nope" }));
        Assert.Equal("超級 VIP", renamed.GetProperty("name").GetString());
        Assert.Contains(renamed.GetProperty("color").GetString(), LineConsole.Application.Tags.TagColors.All);

        var stranger = await _anon.SignUpAsync(Api.NewEmail("stranger"));
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync($"/api/accounts/{shop.Id}/tags")).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.DeleteAsync($"/api/accounts/{shop.Id}/tags/{tagId}")).Status);

        await shop.Owner.OkAsync(shop.Owner.DeleteAsync($"/api/accounts/{shop.Id}/tags/{tagId}"));
        Assert.Equal(0, (await shop.Owner.OkAsync(shop.Owner.GetAsync($"/api/accounts/{shop.Id}/tags"))).GetArrayLength());
    }

    [Fact]
    public async Task 手動貼標_好友名單顯示標籤_可以用標籤篩選_撕掉標籤()
    {
        var shop = await NewShopAsync(5);
        var a = await TagAsync(shop, "A");
        var b = await TagAsync(shop, "B");
        var ids = await FriendIdsAsync(shop.Id, shop.Users);

        var r1 = await shop.Owner.OkAsync(shop.Owner.PostAsync($"/api/accounts/{shop.Id}/friends/tags",
            new { friendIds = ids.Take(3), addTagIds = new[] { a } }));
        Assert.Equal(3, r1.GetProperty("added").GetInt32());
        // 重複貼不會多算
        var again = await shop.Owner.OkAsync(shop.Owner.PostAsync($"/api/accounts/{shop.Id}/friends/tags",
            new { friendIds = ids.Take(4), addTagIds = new[] { a, b } }));
        Assert.Equal(5, again.GetProperty("added").GetInt32());   // 第 4 位的 A ＋ 4 位的 B

        var withA = await shop.Owner.OkAsync(shop.Owner.GetAsync($"/api/accounts/{shop.Id}/friends?tagId={a}"));
        Assert.Equal(4, withA.GetProperty("total").GetInt32());
        var first = withA.GetProperty("items")[0].GetProperty("tags");
        Assert.Equal(new[] { "A", "B" }, first.EnumerateArray().Select(t => t.GetProperty("name").GetString()).ToArray());

        var removed = await shop.Owner.OkAsync(shop.Owner.PostAsync($"/api/accounts/{shop.Id}/friends/tags",
            new { friendIds = ids.Take(1), removeTagIds = new[] { a } }));
        Assert.Equal(1, removed.GetProperty("removed").GetInt32());
        Assert.Equal(3, (await shop.Owner.OkAsync(shop.Owner.GetAsync($"/api/accounts/{shop.Id}/friends?tagId={a}"))).GetProperty("total").GetInt32());

        var tags = await shop.Owner.OkAsync(shop.Owner.GetAsync($"/api/accounts/{shop.Id}/tags"));
        Assert.Equal(3, tags.EnumerateArray().First(t => t.GetProperty("name").GetString() == "A").GetProperty("friendCount").GetInt32());

        // 別的帳號的好友 ID 混進來：不會被貼到
        var other = await NewShopAsync(1);
        var otherFriend = (await FriendIdsAsync(other.Id, other.Users))[0];
        var mixed = await shop.Owner.OkAsync(shop.Owner.PostAsync($"/api/accounts/{shop.Id}/friends/tags",
            new { friendIds = new[] { otherFriend }, addTagIds = new[] { a } }));
        Assert.Equal(0, mixed.GetProperty("friends").GetInt32());
    }

    // ---------- 自動貼標 ----------

    [Fact]
    public async Task 自動貼標_關鍵字_點選單Postback_加入好友_停用的規則不作用()
    {
        var shop = await NewShopAsync(4);
        var deal = await TagAsync(shop, "對優惠有興趣");
        var booking = await TagAsync(shop, "想訂位");
        var coupon = await TagAsync(shop, "點了優惠券");
        var newbie = await TagAsync(shop, "新朋友");
        var off = await TagAsync(shop, "停用");

        await RuleAsync(shop, deal, "Keyword", "優惠", "Contains");
        await RuleAsync(shop, booking, "Keyword", "訂位", "Exact");
        await RuleAsync(shop, coupon, "Postback", "coupon");
        await RuleAsync(shop, newbie, "Follow", null);
        var disabled = await RuleAsync(shop, off, "Keyword", "優惠", "Contains");
        await shop.Owner.OkAsync(shop.Owner.PutAsync($"/api/accounts/{shop.Id}/tag-rules/{disabled}",
            new { tagId = off, trigger = "Keyword", value = "優惠", match = "Contains", enabled = false }));

        var (u0, u1, u2, u3) = (shop.Users[0], shop.Users[1], shop.Users[2], shop.Users[3]);
        var newcomer = "U" + Guid.NewGuid().ToString("N");
        var now = DateTime.UtcNow;
        await SendEventsAsync(shop.Id,
            Event("message", u0, now, text: "請問有什麼優惠嗎？"),
            Event("message", u1, now, text: "訂位 明天晚上"),    // 「完全符合」不算
            Event("message", u2, now, text: " 訂位 "),
            Event("postback", u3, now, data: "coupon"),
            Event("postback", u0, now, data: "something-else"),
            Event("follow", newcomer, now));

        Assert.Equal(new[] { u0 }, await UsersWithTagAsync(shop, deal));
        Assert.Equal(new[] { u2 }, await UsersWithTagAsync(shop, booking));
        Assert.Equal(new[] { u3 }, await UsersWithTagAsync(shop, coupon));
        Assert.Equal(new[] { newcomer }, await UsersWithTagAsync(shop, newbie));
        Assert.Empty(await UsersWithTagAsync(shop, off));

        // 規則列表有白話說明
        var rules = await shop.Owner.OkAsync(shop.Owner.GetAsync($"/api/accounts/{shop.Id}/tag-rules"));
        Assert.Contains(rules.EnumerateArray(), r => r.GetProperty("description").GetString() == "傳的訊息裡有「優惠」");
    }

    // ---------- 分眾 ----------

    [Fact]
    public async Task 分眾_都要有_其中一個_排除_加入天數_人數正確_用到的標籤不能刪()
    {
        var shop = await NewShopAsync(10);
        var ids = await FriendIdsAsync(shop.Id, shop.Users);
        var a = await TagAsync(shop, "A");
        var b = await TagAsync(shop, "B");
        var c = await TagAsync(shop, "C");
        await AddTagsAsync(shop, ids[..6], a);     // 0-5 有 A
        await AddTagsAsync(shop, ids[3..8], b);    // 3-7 有 B
        await AddTagsAsync(shop, ids[5..10], c);   // 5-9 有 C

        Assert.Equal(10, await PreviewAsync(shop, new { }));
        Assert.Equal(3, await PreviewAsync(shop, new { allOf = new[] { a, b } }));                         // 3,4,5
        Assert.Equal(8, await PreviewAsync(shop, new { anyOf = new[] { a, b } }));                         // 0-7
        Assert.Equal(2, await PreviewAsync(shop, new { allOf = new[] { a, b }, noneOf = new[] { c } }));   // 3,4
        Assert.Equal(4, await PreviewAsync(shop, new { anyOf = new[] { b, c }, noneOf = new[] { a } }));   // 6,7,8,9

        // 加入時間：把兩位改成 40 天前加入
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var old = ids[..2];
            await db.LineFriends.Where(f => old.Contains(f.Id)).ExecuteUpdateAsync(s => s.SetProperty(f => f.FollowedAt, DateTime.UtcNow.AddDays(-40)), Ct);
        }
        Assert.Equal(8, await PreviewAsync(shop, new { followedWithinDays = 30 }));

        // 封鎖的人不算
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await db.LineFriends.Where(f => f.Id == ids[9]).ExecuteUpdateAsync(s => s.SetProperty(f => f.Status, LineFriendStatus.Blocked), Ct);
        }
        Assert.Equal(4, await PreviewAsync(shop, new { anyOf = new[] { c } }));

        // 衝突的條件、別人的標籤都會擋
        var (s1, b1) = await shop.Owner.PostAsync($"/api/accounts/{shop.Id}/segments/preview", new { allOf = new[] { a }, noneOf = new[] { a } });
        Assert.Equal("SEGMENT_CONFLICT", ErrorCode(b1));
        var (_, b2) = await shop.Owner.PostAsync($"/api/accounts/{shop.Id}/segments/preview", new { allOf = new[] { Guid.NewGuid() } });
        Assert.Equal("TAG_NOT_FOUND", ErrorCode(b2));

        var segment = await shop.Owner.OkAsync(shop.Owner.PostAsync($"/api/accounts/{shop.Id}/segments",
            new { name = "A 和 B 都有、沒有 C", conditions = new { allOf = new[] { a, b }, noneOf = new[] { c } } }));
        Assert.Equal(2, segment.GetProperty("count").GetInt32());
        Assert.Equal("「A」、「B」都有，沒有「C」", segment.GetProperty("summary").GetString());

        var (del, delBody) = await shop.Owner.DeleteAsync($"/api/accounts/{shop.Id}/tags/{c}");
        Assert.Equal(HttpStatusCode.BadRequest, del);
        Assert.Equal("TAG_IN_USE", ErrorCode(delBody));
    }

    // ---------- 依分眾顯示不同圖文選單 ----------

    [Fact]
    public async Task 分眾選單_依優先順序綁定_每批最多500人_標籤變了會換選單_刪規則就解除()
    {
        var shop = await NewShopAsync(1200);
        var ids = await FriendIdsAsync(shop.Id, shop.Users);
        var vip = await TagAsync(shop, "VIP");
        var member = await TagAsync(shop, "會員");
        await AddTagsAsync(shop, ids[..700], vip);           // 0-699 VIP
        await AddTagsAsync(shop, ids[650..750], member);     // 650-749 會員（650-699 兩個都有）

        var vipMenu = await AddMenuAsync(shop, "VIP 選單");
        var memberMenu = await AddMenuAsync(shop, "會員選單");
        var vipSeg = await SegmentAsync(shop, "VIP", new { anyOf = new[] { vip } });
        var memberSeg = await SegmentAsync(shop, "會員", new { anyOf = new[] { member } });

        await shop.Owner.OkAsync(shop.Owner.PostAsync($"/api/accounts/{shop.Id}/segment-menus", new { segmentId = vipSeg, richMenuId = vipMenu }));
        var memberRule = await shop.Owner.OkAsync(shop.Owner.PostAsync($"/api/accounts/{shop.Id}/segment-menus",
            new { segmentId = memberSeg, richMenuId = memberMenu }));
        var calls = Line[shop.Token].BulkCalls;
        await app.RunJobsAsync();

        var links = Line[shop.Token].UserMenus;
        Assert.Equal(700, links.Count(x => x.Value == vipMenu));      // VIP 排前面：兩個都有的人看 VIP 選單
        Assert.Equal(50, links.Count(x => x.Value == memberMenu));
        Assert.Equal(3, Line[shop.Token].BulkCalls - calls);          // 700 人分兩批 + 50 人一批

        var status = await shop.Owner.OkAsync(shop.Owner.GetAsync($"/api/accounts/{shop.Id}/segment-menus"));
        Assert.Equal("succeeded", status.GetProperty("lastSync").GetProperty("status").GetString());
        Assert.Equal(700, status.GetProperty("rules")[0].GetProperty("applied").GetInt32());
        Assert.True(status.GetProperty("progress").GetProperty("done").GetBoolean());

        // 再跑一次：沒有變化就不呼叫 LINE
        calls = Line[shop.Token].BulkCalls;
        await shop.Owner.OkAsync(shop.Owner.PostAsync($"/api/accounts/{shop.Id}/segment-menus/sync"));
        await app.RunJobsAsync();
        Assert.Equal(calls, Line[shop.Token].BulkCalls);

        // 撕掉 VIP：兩個都有的人改看會員選單，只有 VIP 的人回到預設選單
        await shop.Owner.OkAsync(shop.Owner.PostAsync($"/api/accounts/{shop.Id}/friends/tags",
            new { friendIds = new[] { ids[0], ids[680] }, removeTagIds = new[] { vip } }));
        await app.RunJobsAsync();
        Assert.Null(Line[shop.Token].UserMenu(shop.Users[0]));
        Assert.Equal(memberMenu, Line[shop.Token].UserMenu(shop.Users[680]));

        // 會員改排前面：兩個都有的人換成會員選單
        var order = status.GetProperty("rules").EnumerateArray().Select(r => r.GetProperty("id").GetString()).Reverse().ToArray();
        await shop.Owner.OkAsync(shop.Owner.PutAsync($"/api/accounts/{shop.Id}/segment-menus/order", order));
        await app.RunJobsAsync();
        Assert.Equal(memberMenu, Line[shop.Token].UserMenu(shop.Users[660]));

        // 用在規則裡的選單、分眾不能刪
        var (s1, b1) = await shop.Owner.DeleteAsync($"/api/accounts/{shop.Id}/richmenu/{memberMenu}");
        Assert.Equal("RICHMENU_IN_USE", ErrorCode(b1));
        var (_, b2) = await shop.Owner.DeleteAsync($"/api/accounts/{shop.Id}/segments/{memberSeg}");
        Assert.Equal("SEGMENT_IN_USE", ErrorCode(b2));

        // 刪掉會員規則：會員選單的人解除綁定（看預設選單），VIP 照舊
        await shop.Owner.OkAsync(shop.Owner.DeleteAsync($"/api/accounts/{shop.Id}/segment-menus/{memberRule.GetProperty("id").GetString()}"));
        await app.RunJobsAsync();
        links = Line[shop.Token].UserMenus;
        Assert.DoesNotContain(links, x => x.Value == memberMenu);
        Assert.Equal(698, links.Count(x => x.Value == vipMenu));   // 700 位 VIP 撕掉了 2 位
    }

    [Fact]
    public async Task 新好友加入_自動貼標後馬上套用分眾選單()
    {
        var shop = await NewShopAsync(0);
        var newbie = await TagAsync(shop, "新朋友");
        await RuleAsync(shop, newbie, "Follow", null);
        var menu = await AddMenuAsync(shop, "新朋友選單");
        var seg = await SegmentAsync(shop, "新朋友", new { allOf = new[] { newbie } });
        await shop.Owner.OkAsync(shop.Owner.PostAsync($"/api/accounts/{shop.Id}/segment-menus", new { segmentId = seg, richMenuId = menu }));
        await app.RunJobsAsync();

        var user = "U" + Guid.NewGuid().ToString("N");
        await SendEventsAsync(shop.Id, Event("follow", user, DateTime.UtcNow));
        await app.RunJobsAsync();
        Assert.Equal(menu, Line[shop.Token].UserMenu(user));
    }

    // ---------- CSV ----------

    [Fact]
    public async Task CSV_匯出含標籤_匯入會建立新標籤_不認識的好友和格式錯誤分開回報()
    {
        var shop = await NewShopAsync(3);
        var ids = await FriendIdsAsync(shop.Id, shop.Users);
        var vip = await TagAsync(shop, "VIP");
        await AddTagsAsync(shop, ids[..1], vip);

        var export = await app.CreateApiClient().SendAsync(Authorized(shop.Owner, HttpMethod.Get, $"/api/accounts/{shop.Id}/friends/export"), Ct);
        Assert.Equal(HttpStatusCode.OK, export.StatusCode);
        var bytes = await export.Content.ReadAsByteArrayAsync(Ct);
        Assert.Equal(Encoding.UTF8.GetPreamble(), bytes[..3]);   // Excel 要 BOM 才不會亂碼
        var text = Encoding.UTF8.GetString(bytes[3..]);
        Assert.StartsWith("LINE userId,顯示名稱,狀態,加入時間,標籤", text);
        Assert.Contains($"{shop.Users[0]},", text);
        Assert.Contains(",VIP", text);

        var unknown = "U" + new string('a', 32);
        var csv = string.Join("\r\n",
            "LINE userId,標籤",
            $"{shop.Users[0]},VIP;回購",
            $"\"{shop.Users[1]}\",\"回購、生日\"",
            $"{unknown},VIP",
            "not-a-user,VIP",
            "");
        var result = await ImportAsync(shop, csv);
        Assert.Equal(2, result.GetProperty("matchedFriends").GetInt32());
        Assert.Equal(3, result.GetProperty("tagsAdded").GetInt32());   // 第 1 位 +回購，第 2 位 +回購 +生日
        Assert.Equal(new[] { "回購", "生日" }, result.GetProperty("createdTags").EnumerateArray().Select(x => x.GetString()).ToArray());
        Assert.Equal(1, result.GetProperty("unknownUsers").GetInt32());
        Assert.Single(result.GetProperty("errors").EnumerateArray());

        // 匯出的檔案可以直接匯回來（不會重複貼）
        var again = await ImportAsync(shop, text);
        Assert.Equal(0, again.GetProperty("tagsAdded").GetInt32());
    }

    // ---------- 工具 ----------

    private sealed record Shop(Api Owner, Guid Id, string Token, List<string> Users);

    private async Task<Shop> NewShopAsync(int followers)
    {
        var owner = await _anon.SignUpAsync(Api.NewEmail("tags"));
        var token = "token-" + Guid.NewGuid().ToString("N");
        var users = Enumerable.Range(0, followers).Select(_ => "U" + Guid.NewGuid().ToString("N")).ToList();
        Line[token].AddFollowers(users);
        var account = await owner.AddAccountAsync(token: token);
        await app.RunJobsAsync();   // 匯入好友
        return new Shop(owner, Guid.Parse(account.GetProperty("id").GetString()!), token, users);
    }

    private async Task<Guid> TagAsync(Shop shop, string name) =>
        Guid.Parse((await shop.Owner.OkAsync(shop.Owner.PostAsync($"/api/accounts/{shop.Id}/tags", new { name }))).GetProperty("id").GetString()!);

    private async Task<string> RuleAsync(Shop shop, Guid tagId, string trigger, string? value, string match = "Exact") =>
        (await shop.Owner.OkAsync(shop.Owner.PostAsync($"/api/accounts/{shop.Id}/tag-rules", new { tagId, trigger, value, match })))
        .GetProperty("id").GetString()!;

    private async Task<Guid> SegmentAsync(Shop shop, string name, object conditions) =>
        Guid.Parse((await shop.Owner.OkAsync(shop.Owner.PostAsync($"/api/accounts/{shop.Id}/segments", new { name, conditions })))
            .GetProperty("id").GetString()!);

    private Task AddTagsAsync(Shop shop, Guid[] friendIds, Guid tagId) =>
        shop.Owner.OkAsync(shop.Owner.PostAsync($"/api/accounts/{shop.Id}/friends/tags", new { friendIds, addTagIds = new[] { tagId } }));

    private async Task<int> PreviewAsync(Shop shop, object conditions) =>
        (await shop.Owner.OkAsync(shop.Owner.PostAsync($"/api/accounts/{shop.Id}/segments/preview", conditions))).GetProperty("count").GetInt32();

    private async Task<List<string>> UsersWithTagAsync(Shop shop, Guid tagId)
    {
        var data = await shop.Owner.OkAsync(shop.Owner.GetAsync($"/api/accounts/{shop.Id}/friends?tagId={tagId}&pageSize=100"));
        return data.GetProperty("items").EnumerateArray().Select(f => f.GetProperty("lineUserId").GetString()!).ToList();
    }

    private async Task<Guid[]> FriendIdsAsync(Guid accountId, List<string> users)
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var map = await db.LineFriends.AsNoTracking().Where(f => f.AccountId == accountId).ToDictionaryAsync(f => f.LineUserId, f => f.Id, Ct);
        return users.Select(u => map[u]).ToArray();
    }

    /// <summary>在 LINE 上建一個選單（模擬），本地也記一筆，回傳 LINE 的選單 ID</summary>
    private async Task<string> AddMenuAsync(Shop shop, string name)
    {
        var lineId = Line[shop.Token].AddMenu(new JsonObject { ["name"] = name });
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        db.RichMenus.Add(new RichMenuEntity
        {
            Id = Guid.NewGuid(), LineOfficialAccountId = shop.Id, LineRichMenuId = lineId, Name = name, ChatBarText = name,
            Width = 2500, Height = 843, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync(Ct);
        return lineId;
    }

    private static JsonObject Event(string type, string userId, DateTime at, string? text = null, string? data = null) =>
        DemoWebhookSimulator.Event(type, userId, at, Random.Shared, text: text, postbackData: data);

    /// <summary>簽章後送進 Webhook，再處理收件匣</summary>
    private async Task SendEventsAsync(Guid accountId, params JsonObject[] events)
    {
        using var scope = app.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<DemoWebhookSimulator>().SendAsync(accountId, events, Ct);
        var processor = scope.ServiceProvider.GetRequiredService<IWebhookEventProcessor>();
        while (await processor.ProcessPendingAsync(100, Ct) > 0)
        {
        }
    }

    private async Task<JsonElement> ImportAsync(Shop shop, string csv)
    {
        var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(csv));
        file.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        form.Add(file, "file", "tags.csv");
        var req = Authorized(shop.Owner, HttpMethod.Post, $"/api/accounts/{shop.Id}/friends/tags/import");
        req.Content = form;
        var res = await app.CreateApiClient().SendAsync(req, Ct);
        var body = JsonDocument.Parse(await res.Content.ReadAsStringAsync(Ct)).RootElement.Clone();
        Assert.True(res.StatusCode == HttpStatusCode.OK, body.ToString());
        return body.GetProperty("data");
    }

    private static HttpRequestMessage Authorized(Api api, HttpMethod method, string url)
    {
        var req = new HttpRequestMessage(method, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", api.Token);
        return req;
    }

    private static string? ErrorCode(JsonElement body) => body.GetProperty("error").GetProperty("code").GetString();
}
