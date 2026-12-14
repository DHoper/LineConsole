using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using LineConsole.Application.Exceptions;
using LineConsole.Application.Infrastructure.Interfaces;

namespace LineConsole.Infrastructure.Demo.FakeLine;

/// <summary>
/// 展示模式用的 LINE Messaging API：實作跟正式版一樣的 <see cref="ILineClient"/>，
/// 應用層（RichMenuService）完全不知道自己接的是假的。
///
/// 做法：照 LINE 的端點路由，回應先組成 LINE 格式的 JSON，再用跟正式版相同的序列化設定轉成型別，
/// 所以欄位對應（例如 LINE 回 "richmenus"、程式讀 RichMenus）也有真的走過一次。
/// 錯誤也照 LINE 的樣子丟 <see cref="LineApiException"/>（404、400 帶 message）。
/// 「invalid」開頭的 token 模擬失效的 token：每個呼叫都回 401（展示「新增官方帳號時 LINE 拒絕」的情境）。
/// </summary>
public sealed partial class FakeLineClient : ILineClient
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly FakeLineStore _store;

    public FakeLineClient(FakeLineStore store)
    {
        _store = store;
    }

    public Task<T?> SendJsonAsync<T>(string endpoint, HttpMethod method, string accessToken, object? data = null, bool useDataDomain = false, CancellationToken ct = default)
    {
        var channel = Channel(accessToken);
        var path = Normalize(endpoint);

        if (method == HttpMethod.Post && path == "/v2/bot/richmenu")
        {
            var menu = ToJsonObject(data);
            Validate(menu);
            menu.Remove("startTime");   // 排程是我們自己的欄位，LINE 不會存
            menu.Remove("endTime");
            var id = channel.AddMenu(menu);
            return Task.FromResult(Convert<T>(new JsonObject { ["richMenuId"] = id }));
        }

        if (method == HttpMethod.Get)
            return GetJsonAsync<T>(endpoint, accessToken, useDataDomain, ct);

        throw NotFound(path);
    }

    public Task SendJsonAsync(string endpoint, HttpMethod method, string accessToken, object? data = null, bool useDataDomain = false, CancellationToken ct = default)
    {
        var channel = Channel(accessToken);
        var path = Normalize(endpoint);

        if (method == HttpMethod.Post && path == "/v2/bot/richmenu/validate")
        {
            Validate(ToJsonObject(data));
            return Task.CompletedTask;
        }

        if (method == HttpMethod.Post && SetDefaultPath().Match(path) is { Success: true } m)
        {
            if (!channel.SetDefault(m.Groups["id"].Value)) throw NotFound(path);
            return Task.CompletedTask;
        }

        if (method == HttpMethod.Delete)
            return DeleteAsync(endpoint, accessToken, ct);

        throw NotFound(path);
    }

    public async Task SendStreamAsync(string endpoint, Stream stream, string contentType, string accessToken, CancellationToken ct = default)
    {
        var path = Normalize(endpoint);
        if (ContentPath().Match(path) is not { Success: true } m)
            throw NotFound(path);

        using var ms = new MemoryStream();
        await stream.CopyToAsync(ms, ct);
        if (!Channel(accessToken).SetImage(m.Groups["id"].Value, ms.ToArray(), contentType))
            throw NotFound(path);
    }

    public Task<Stream> GetStreamAsync(string endpoint, string accessToken, CancellationToken ct = default)
    {
        var path = Normalize(endpoint);
        if (ContentPath().Match(path) is { Success: true } m && Channel(accessToken).GetImage(m.Groups["id"].Value) is { } bytes)
            return Task.FromResult<Stream>(new MemoryStream(bytes, writable: false));

        throw NotFound(path);
    }

    public Task<T?> GetJsonAsync<T>(string endpoint, string accessToken, bool useDataDomain = false, CancellationToken ct = default)
    {
        var channel = Channel(accessToken);
        var path = Normalize(endpoint);

        if (path == "/v2/bot/info")
        {
            var id = (accessToken.Aggregate(17u, (h, c) => unchecked(h * 31 + c)) % 1_000_000).ToString("000000");   // 穩定的雜湊：同一個 token 每次都一樣
            return Task.FromResult(Convert<T>(new JsonObject
            {
                ["userId"] = "U" + id,
                ["basicId"] = "@" + id + "demo",
                ["displayName"] = "模擬官方帳號 " + id,
                ["chatMode"] = "bot"
            }));
        }

        if (ProfilePath().Match(path) is { Success: true } pm)
            return Task.FromResult(Convert<T>(Profile(pm.Groups["userId"].Value)));

        if (path == "/v2/bot/richmenu/list")
        {
            var list = new JsonArray(channel.ListMenus().Select(x => (JsonNode)x).ToArray());
            return Task.FromResult(Convert<T>(new JsonObject { ["richmenus"] = list }));
        }

        if (path == "/v2/bot/user/all/richmenu")
        {
            var id = channel.DefaultMenuId ?? throw NotFound(path, "no default richmenu");
            return Task.FromResult(Convert<T>(new JsonObject { ["richMenuId"] = id }));
        }

        if (MenuPath().Match(path) is { Success: true } m)
        {
            var menu = channel.GetMenu(m.Groups["id"].Value) ?? throw NotFound(path);
            return Task.FromResult(Convert<T>(menu));
        }

        throw NotFound(path);
    }

    public Task DeleteAsync(string endpoint, string accessToken, CancellationToken ct = default)
    {
        var channel = Channel(accessToken);
        var path = Normalize(endpoint);

        if (path == "/v2/bot/user/all/richmenu")
        {
            channel.ClearDefault();
            return Task.CompletedTask;
        }

        if (MenuPath().Match(path) is { Success: true } m && channel.RemoveMenu(m.Groups["id"].Value))
            return Task.CompletedTask;

        throw NotFound(path);
    }

    public async Task<LineHttpResponse> SendAsync(HttpMethod method, string endpoint, string accessToken, object? body = null,
        IReadOnlyDictionary<string, string>? headers = null, bool useDataDomain = false, CancellationToken ct = default)
    {
        var channel = Channel(accessToken);
        var (path, query) = SplitQuery(endpoint);

        // Webhook 網址：設定、查詢、測試連線
        if (path == "/v2/bot/channel/webhook/endpoint" && method == HttpMethod.Put)
        {
            var url = (string?)ToJsonObject(body)["endpoint"];
            // 真的 LINE 只收 https；展示模式在本機跑，模擬的 LINE 不會真的連過來，所以本機網址也收
            if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out var uri)
                || !(uri.Scheme == Uri.UriSchemeHttps || uri.IsLoopback))
                throw BadRequest("Invalid webhook endpoint URL");
            channel.WebhookEndpoint = url;
            return Ok(new JsonObject());
        }
        if (path == "/v2/bot/channel/webhook/endpoint" && method == HttpMethod.Get)
            return Ok(new JsonObject { ["endpoint"] = channel.WebhookEndpoint ?? "", ["active"] = channel.WebhookEndpoint is not null });
        if (path == "/v2/bot/channel/webhook/test" && method == HttpMethod.Post)
        {
            var ok = channel.WebhookEndpoint?.Contains("/api/webhooks/line/", StringComparison.Ordinal) == true;
            return Ok(new JsonObject
            {
                ["success"] = ok,
                ["timestamp"] = DateTimeOffset.UtcNow.ToString("O"),
                ["statusCode"] = ok ? 200 : 404,
                ["reason"] = ok ? "OK" : "Not Found",
                ["detail"] = ok ? "200" : "404"
            });
        }

        // 好友名單：一次最多 1000 筆，用 next 翻頁；未認證帳號 403
        if (path == "/v2/bot/followers/ids" && method == HttpMethod.Get)
        {
            if (!channel.IsVerified)
                throw new LineApiException("LINE API 回傳錯誤", HttpStatusCode.Forbidden,
                    JsonSerializer.Serialize(new { message = "Access to this API is not available for your account" }));
            var limit = Math.Clamp(int.TryParse(query.GetValueOrDefault("limit"), out var l) ? l : 300, 1, 1000);
            var start = int.TryParse(query.GetValueOrDefault("start"), out var st) ? st : 0;
            var all = channel.Followers;
            var page = all.Skip(start).Take(limit).ToList();
            var result = new JsonObject { ["userIds"] = new JsonArray(page.Select(x => (JsonNode)x).ToArray()) };
            if (start + limit < all.Count) result["next"] = (start + limit).ToString();
            return Ok(result);
        }

        // 個別好友的選單：一次最多 500 人；LINE 回 202（非同步處理）
        if (path is "/v2/bot/richmenu/bulk/link" or "/v2/bot/richmenu/bulk/unlink" && method == HttpMethod.Post)
        {
            var json = ToJsonObject(body);
            var users = json["userIds"]?.AsArray().Select(x => (string?)x ?? "").ToList() ?? [];
            if (users.Count is 0 or > 500)
                throw BadRequest("userIds must contain 1 to 500 items");
            if (path.EndsWith("/link", StringComparison.Ordinal))
            {
                if (!channel.LinkUsers((string?)json["richMenuId"] ?? "", users))
                    throw BadRequest("richmenu not found");
            }
            else
            {
                channel.UnlinkUsers(users);
            }
            return new LineHttpResponse(202, "{}");
        }

        // 推播：multicast 每次 1–500 人、broadcast 給全部好友、push 給一個人。
        // 帶同一把重試金鑰（X-Line-Retry-Key）重送回 409；本月則數不夠回 429（整次不送）
        if (method == HttpMethod.Post && path is "/v2/bot/message/multicast" or "/v2/bot/message/broadcast" or "/v2/bot/message/push")
        {
            if (channel.TakeFailure() is { } failure)
                throw new LineApiException("LINE API 回傳錯誤", failure, JsonSerializer.Serialize(new { message = failure == HttpStatusCode.TooManyRequests ? "Too many requests" : "Internal server error" }));
            var json = ToJsonObject(body);
            var messages = json["messages"] as JsonArray;
            ValidateMessages(messages);
            var kind = path[(path.LastIndexOf('/') + 1)..];
            List<string> to = kind switch
            {
                "broadcast" => [],
                "push" => [(string?)json["to"] ?? ""],
                _ => json["to"]?.AsArray().Select(x => (string?)x ?? "").ToList() ?? []
            };
            if (kind == "multicast" && to.Count is 0 or > 500)
                throw BadRequest("The value for the 'to' property must be 1 to 500 items");
            var count = kind == "broadcast" ? channel.FriendCount : to.Count;
            var retryKey = headers?.FirstOrDefault(h => h.Key.Equals("X-Line-Retry-Key", StringComparison.OrdinalIgnoreCase)).Value;
            switch (channel.Accept(retryKey, kind, to, count, messages!.ToJsonString()))
            {
                case FakeLineStore.SendOutcome.Duplicate:
                    return new LineHttpResponse(409, JsonSerializer.Serialize(new { message = "The retry key is already accepted", sentMessages = Array.Empty<object>() }));
                case FakeLineStore.SendOutcome.LimitReached:
                    throw new LineApiException("LINE API 回傳錯誤", HttpStatusCode.TooManyRequests, JsonSerializer.Serialize(new { message = "You have reached your monthly limit." }));
            }
            return Ok(new JsonObject
            {
                ["sentMessages"] = new JsonArray(messages.Select(_ => (JsonNode)new JsonObject { ["id"] = Random.Shared.NextInt64(1, long.MaxValue).ToString() }).ToArray())
            });
        }
        // 回覆：一個回覆 token 只能用一次；免費（不扣本月則數）
        if (method == HttpMethod.Post && path == "/v2/bot/message/reply")
        {
            var json = ToJsonObject(body);
            var messages = json["messages"] as JsonArray;
            ValidateMessages(messages);
            var replyToken = (string?)json["replyToken"];
            if (string.IsNullOrEmpty(replyToken) || !channel.AcceptReply(replyToken, messages!.ToJsonString()))
                throw BadRequest("Invalid reply token");
            return Ok(new JsonObject
            {
                ["sentMessages"] = new JsonArray(messages!.Select(_ => (JsonNode)new JsonObject { ["id"] = Random.Shared.NextInt64(1, long.MaxValue).ToString() }).ToArray())
            });
        }
        // 「輸入中…」動畫：5～60 秒、5 的倍數
        if (method == HttpMethod.Post && path == "/v2/bot/chat/loading/start")
        {
            var json = ToJsonObject(body);
            var seconds = (int?)json["loadingSeconds"] ?? 20;
            if (string.IsNullOrEmpty((string?)json["chatId"]) || seconds is < 5 or > 60 || seconds % 5 != 0)
                throw BadRequest("The request body has 1 error(s)");
            return new LineHttpResponse(202, "{}");
        }
        if (method == HttpMethod.Post && path.StartsWith("/v2/bot/message/validate/", StringComparison.Ordinal))
        {
            ValidateMessages(ToJsonObject(body)["messages"] as JsonArray);
            return Ok(new JsonObject());
        }
        if (method == HttpMethod.Get && path == "/v2/bot/message/quota")
            return Ok(channel.QuotaLimit is { } limit ? new JsonObject { ["type"] = "limited", ["value"] = limit } : new JsonObject { ["type"] = "none" });
        if (method == HttpMethod.Get && path == "/v2/bot/message/quota/consumption")
            return Ok(new JsonObject { ["totalUsage"] = channel.QuotaUsed });

        if (method == HttpMethod.Get)
        {
            var node = await GetJsonAsync<JsonNode>(endpoint, accessToken, useDataDomain, ct);
            return new LineHttpResponse(200, node?.ToJsonString() ?? "{}");
        }

        throw NotFound(path);
    }

    private static LineHttpResponse Ok(JsonNode body) => new(200, body.ToJsonString());

    private static (string Path, Dictionary<string, string> Query) SplitQuery(string endpoint)
    {
        var normalized = Normalize(endpoint);
        var q = normalized.IndexOf('?');
        if (q < 0) return (normalized, new Dictionary<string, string>());
        var query = normalized[(q + 1)..].Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => p.Split('=', 2))
            .ToDictionary(p => Uri.UnescapeDataString(p[0]), p => p.Length > 1 ? Uri.UnescapeDataString(p[1]) : "");
        return (normalized[..q], query);
    }

    /// <summary>LINE 的主要檢查：尺寸、名稱、聊天列文字長度、區塊不能超出圖片</summary>
    private static void Validate(JsonObject menu)
    {
        var width = (int?)menu["size"]?["width"] ?? 0;
        var height = (int?)menu["size"]?["height"] ?? 0;
        if (width < 800 || width > 2500 || height < 250 || (double)width / height < 1.45)
            throw BadRequest("must be specified in valid size");

        var name = (string?)menu["name"] ?? "";
        if (name.Length is 0 or > 300)
            throw BadRequest("name must be between 1 and 300 characters");

        var chatBarText = (string?)menu["chatBarText"] ?? "";
        if (chatBarText.Length is 0 or > 14)
            throw BadRequest("chatBarText must be between 1 and 14 characters");

        var areas = menu["areas"]?.AsArray() ?? [];
        if (areas.Count > 20)
            throw BadRequest("areas must not exceed 20");
        foreach (var area in areas)
        {
            var b = area?["bounds"];
            var x = (int?)b?["x"] ?? -1;
            var y = (int?)b?["y"] ?? -1;
            var w = (int?)b?["width"] ?? 0;
            var h = (int?)b?["height"] ?? 0;
            if (x < 0 || y < 0 || w <= 0 || h <= 0 || x + w > width || y + h > height)
                throw BadRequest("area bounds must be inside the rich menu");
            ValidateAction(area?["action"]);
        }
    }

    /// <summary>LINE 對訊息物件的主要檢查：1–5 則、文字長度、圖片網址、按鈕樣板的欄位</summary>
    private static void ValidateMessages(JsonArray? messages)
    {
        if (messages is null || messages.Count is 0 or > 5)
            throw BadRequest("The request body has 1 error(s)", "messages", "Size must be between 1 and 5");
        for (var i = 0; i < messages.Count; i++)
        {
            var m = messages[i];
            var where = $"messages[{i}]";
            switch ((string?)m?["type"])
            {
                case "text":
                    if (((string?)m!["text"] ?? "").Length is 0 or > 5000)
                        throw BadRequest("The request body has 1 error(s)", where + ".text", "Length must be between 1 and 5000");
                    break;
                case "image":
                    if (!IsUrl((string?)m!["originalContentUrl"]) || !IsUrl((string?)m["previewImageUrl"]))
                        throw BadRequest("The request body has 1 error(s)", where + ".originalContentUrl", "Must be a valid HTTPS URL");
                    break;
                case "template":
                {
                    var alt = (string?)m!["altText"] ?? "";
                    if (alt.Length is 0 or > 400)
                        throw BadRequest("The request body has 1 error(s)", where + ".altText", "Length must be between 1 and 400");
                    var t = m["template"];
                    if ((string?)t?["type"] != "buttons")
                        throw BadRequest("The request body has 1 error(s)", where + ".template.type", "Invalid template type");
                    var hasHeader = t["title"] is not null || t["thumbnailImageUrl"] is not null;
                    var text = (string?)t["text"] ?? "";
                    if (text.Length == 0 || text.Length > (hasHeader ? 60 : 160))
                        throw BadRequest("The request body has 1 error(s)", where + ".template.text", "Length must be between 1 and " + (hasHeader ? 60 : 160));
                    if (((string?)t["title"])?.Length > 40)
                        throw BadRequest("The request body has 1 error(s)", where + ".template.title", "Length must be between 1 and 40");
                    if (t["thumbnailImageUrl"] is not null && !IsUrl((string?)t["thumbnailImageUrl"]))
                        throw BadRequest("The request body has 1 error(s)", where + ".template.thumbnailImageUrl", "Must be a valid HTTPS URL");
                    var actions = t["actions"]?.AsArray() ?? [];
                    if (actions.Count is 0 or > 4)
                        throw BadRequest("The request body has 1 error(s)", where + ".template.actions", "Size must be between 1 and 4");
                    foreach (var a in actions)
                    {
                        if (((string?)a?["label"] ?? "").Length is 0 or > 20)
                            throw BadRequest("The request body has 1 error(s)", where + ".template.actions.label", "Length must be between 1 and 20");
                        ValidateAction(a);
                    }
                    break;
                }
                default:
                    throw BadRequest("The request body has 1 error(s)", where + ".type", "Invalid message type");
            }
        }

        // 展示模式的網址是 http://localhost，所以 http 也接受（正式的 LINE 只收 https）
        static bool IsUrl(string? url) => url is not null && (url.StartsWith("https://", StringComparison.Ordinal) || url.StartsWith("http://", StringComparison.Ordinal));
    }

    /// <summary>LINE 的動作類型和必填欄位（例如沒有 "none" 這種類型；message 一定要有 text）</summary>
    private static void ValidateAction(JsonNode? action)
    {
        var type = (string?)action?["type"];
        string? Field(string name) => (string?)action?[name] is { Length: > 0 } v ? v : null;
        var ok = type switch
        {
            "message" => Field("text") is not null,
            "uri" => Field("uri") is { } uri && (uri.StartsWith("http://") || uri.StartsWith("https://") || uri.StartsWith("line://") || uri.StartsWith("tel:")),
            "postback" => Field("data") is not null,
            "richmenuswitch" => Field("richMenuAliasId") is not null,
            "datetimepicker" or "camera" or "cameraRoll" or "location" or "clipboard" => true,
            _ => false
        };
        if (!ok)
            throw BadRequest($"invalid action: {type ?? "(missing)"}");
    }

    private FakeLineStore.Channel Channel(string accessToken) =>
        accessToken.StartsWith("invalid", StringComparison.OrdinalIgnoreCase)
            ? throw new LineApiException("LINE API 回傳錯誤", HttpStatusCode.Unauthorized, JsonSerializer.Serialize(new { message = "Authentication failed. Confirm that the access token in the authorization header is valid." }))
            : _store[accessToken];

    private static JsonObject ToJsonObject(object? data) =>
        JsonSerializer.SerializeToNode(data, Json) as JsonObject ?? throw BadRequest("request body is required");

    private static T? Convert<T>(JsonNode node) => node.Deserialize<T>(Json);

    private static string Normalize(string endpoint) => "/" + endpoint.Trim().TrimStart('/');

    private static LineApiException NotFound(string path, string message = "Not found") =>
        new($"LINE API 回傳錯誤（{path}）", HttpStatusCode.NotFound, JsonSerializer.Serialize(new { message }));

    private static LineApiException BadRequest(string message) =>
        new("LINE API 回傳錯誤", HttpStatusCode.BadRequest, JsonSerializer.Serialize(new { message }));

    /// <summary>LINE 的格式錯誤：message 加上 details（哪個欄位、為什麼）</summary>
    private static LineApiException BadRequest(string message, string property, string detail) =>
        new("LINE API 回傳錯誤", HttpStatusCode.BadRequest, JsonSerializer.Serialize(new { message, details = new[] { new { message = detail, property } } }));

    private static readonly string[] FamilyNames = ["陳", "林", "黃", "張", "李", "王", "吳", "劉", "蔡", "楊", "許", "鄭", "謝", "郭", "洪", "曾"];
    private static readonly string[] GivenNames = ["小美", "志明", "春嬌", "怡君", "家豪", "雅婷", "冠宇", "佳穎", "俊傑", "詩涵", "宗翰", "欣怡", "承恩", "品妤", "柏翰", "郁婷", "建宏", "思妤", "子軒", "宜蓁"];

    /// <summary>模擬 GET /v2/bot/profile/{userId}：同一個 userId 每次都拿到同一個名字</summary>
    private static JsonObject Profile(string userId)
    {
        var h = userId.Aggregate(23u, (acc, c) => unchecked(acc * 31 + c));
        return new JsonObject
        {
            ["userId"] = userId,
            ["displayName"] = FamilyNames[h % (uint)FamilyNames.Length] + GivenNames[(h / 16) % (uint)GivenNames.Length],
            ["pictureUrl"] = null,
            ["language"] = "zh-TW"
        };
    }

    [GeneratedRegex(@"^/v2/bot/profile/(?<userId>U[0-9a-f]{32})$")]
    private static partial Regex ProfilePath();

    [GeneratedRegex(@"^/v2/bot/richmenu/(?<id>richmenu-[0-9a-f]+)$")]
    private static partial Regex MenuPath();

    [GeneratedRegex(@"^/v2/bot/richmenu/(?<id>richmenu-[0-9a-f]+)/content$")]
    private static partial Regex ContentPath();

    [GeneratedRegex(@"^/v2/bot/user/all/richmenu/(?<id>richmenu-[0-9a-f]+)$")]
    private static partial Regex SetDefaultPath();
}
