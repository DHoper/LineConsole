using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using LineConsole.Application.AutoReplies;
using Microsoft.Extensions.Logging;

namespace LineConsole.Infrastructure.AutoReplies.Ai;

/// <summary>
/// 用 DeepSeek 回答客人（預設；OpenAI 格式的 Chat Completions API，直接用 HttpClient 呼叫）。
/// - 模型預設 deepseek-flash（最便宜）。DeepSeek 預設會先「思考」，這裡明確關掉：客服問答不需要，回得比較快也比較省。
/// - JSON 模式：指示裡要寫明輸出 json 並給範例；模型輸出不是 JSON 時內容會變成空白，當成「請店員回覆」。
/// - 逾時 25 秒（LINE 的回覆期限約 1 分鐘）；連不上、太頻繁（429）、對方故障（5xx）時重試 1 次；
///   金鑰錯（401）、儲值餘額用完（402）不重試，記錯誤日誌讓平台管理員處理。
/// - DeepSeek 會自動快取相同的開頭：店家資料放在固定的系統指示裡，同一家店第二次起輸入便宜很多。
/// </summary>
public sealed class DeepSeekAiResponder : IAiResponder
{
    public const string DefaultModel = "deepseek-flash";
    public const string HttpClientName = "deepseek";
    public static readonly Uri Endpoint = new("https://api.deepseek.com/chat/completions");
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(25);
    private static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(500);
    private const string Busy = "AI 服務暫時沒有回應，請稍後再試";

    /// <summary>JSON 模式要求在指示裡寫明格式；接在固定的系統指示後面，同一家店每次都一樣，不影響快取</summary>
    public const string JsonInstruction = """


        輸出格式：只輸出一個 json 物件，不要有其他文字。例如：
        {"reply": "您好～我們今天營業到晚上 8 點喔！", "needs_human": false}
        reply 是要傳給客人的 LINE 訊息；需要店員親自處理時 needs_human 設成 true。
        """;

    private readonly IHttpClientFactory _http;
    private readonly AiOptions _options;
    private readonly ILogger<DeepSeekAiResponder> _logger;

    public DeepSeekAiResponder(IHttpClientFactory http, AiOptions options, ILogger<DeepSeekAiResponder> logger)
    {
        _http = http;
        _options = options;
        _logger = logger;
    }

    public bool IsAvailable => true;
    public string? UnavailableReason => null;

    public async Task<AiAnswer> AnswerAsync(AiQuestion question, CancellationToken ct = default)
    {
        var body = new JsonObject
        {
            ["model"] = _options.CurrentModel,
            ["messages"] = new JsonArray(
                new JsonObject { ["role"] = "system", ["content"] = AiPrompt.System(question) + JsonInstruction },
                new JsonObject { ["role"] = "user", ["content"] = AiPrompt.User(question) }),
            ["thinking"] = new JsonObject { ["type"] = "disabled" },
            ["response_format"] = new JsonObject { ["type"] = "json_object" },
            ["max_tokens"] = 1024,
            ["stream"] = false
        };

        using var doc = await SendAsync(body, ct);
        var root = doc.RootElement;
        var input = Int(root, "usage", "prompt_tokens");
        var output = Int(root, "usage", "completion_tokens");

        JsonElement choice = default;
        if (root.TryGetProperty("choices", out var choices) && choices.ValueKind == JsonValueKind.Array && choices.GetArrayLength() > 0)
            choice = choices[0];
        var finish = Str(choice, "finish_reason");
        var text = choice.ValueKind == JsonValueKind.Object && choice.TryGetProperty("message", out var message) ? Str(message, "content") : null;

        // 被內容審查擋下、超過長度、格式不對（內容空白）：不亂回，請店員處理
        if (finish != "stop" || !AiPrompt.TryParse(text, out var reply, out var needsHuman))
        {
            _logger.LogWarning("AI 回覆不能用（finish_reason={FinishReason}），改成請店員回覆", finish);
            return new AiAnswer(AiPrompt.HandoffFallback, true, input, output);
        }
        return new AiAnswer(AiPrompt.Clean(reply), needsHuman, input, output);
    }

    private async Task<JsonDocument> SendAsync(JsonObject body, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            using var client = _http.CreateClient(HttpClientName);
            using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint) { Content = JsonContent.Create(body) };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.DeepSeek.ApiKey);

            HttpResponseMessage response;
            try
            {
                response = await client.SendAsync(request, ct);
            }
            catch (HttpRequestException ex) when (attempt == 1)
            {
                _logger.LogWarning(ex, "連不上 DeepSeek API，重試一次");
                await Task.Delay(RetryDelay, ct);
                continue;
            }
            catch (HttpRequestException ex)
            {
                _logger.LogWarning(ex, "連不上 DeepSeek API");
                throw new AiUnavailableException(Busy, ex);
            }
            catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
            {
                _logger.LogWarning(ex, "DeepSeek API 超過 {Seconds} 秒沒有回應", Timeout.TotalSeconds);
                throw new AiUnavailableException(Busy, ex);
            }

            using (response)
            {
                if (response.IsSuccessStatusCode)
                {
                    try
                    {
                        // 等待時 DeepSeek 可能先送空白行保持連線；JSON 開頭的空白不影響解析
                        return await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
                    }
                    catch (JsonException ex)
                    {
                        _logger.LogWarning(ex, "DeepSeek API 回傳的內容不是 JSON");
                        throw new AiUnavailableException(Busy, ex);
                    }
                }

                var status = (int)response.StatusCode;
                var detail = await response.Content.ReadAsStringAsync(ct);
                if (detail.Length > 500) detail = detail[..500];
                if (attempt == 1 && (status == 429 || status >= 500))
                {
                    _logger.LogWarning("DeepSeek API 回傳 {Status}，重試一次：{Detail}", status, detail);
                    await Task.Delay(RetryDelay, ct);
                    continue;
                }
                if (status is 401 or 402)
                    _logger.LogError("DeepSeek API 回傳 {Status}（{Meaning}），要平台管理員處理：{Detail}",
                        status, status == 402 ? "儲值餘額用完了，請到 DeepSeek 儲值" : "金鑰錯了或被停用", detail);
                else
                    _logger.LogWarning("DeepSeek API 回傳錯誤 {Status}：{Detail}", status, detail);
                throw new AiUnavailableException(Busy);
            }
        }
    }

    private static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static int Int(JsonElement root, string parent, string name) =>
        root.ValueKind == JsonValueKind.Object && root.TryGetProperty(parent, out var p) && p.ValueKind == JsonValueKind.Object
        && p.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n) ? n : 0;
}
