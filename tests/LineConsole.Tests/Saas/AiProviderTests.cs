using System.Net;
using System.Text;
using System.Text.Json;
using LineConsole.Application.AutoReplies;
using LineConsole.Infrastructure.AutoReplies.Ai;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace LineConsole.Tests.Saas;

/// <summary>
/// AI 服務：DeepSeek（預設）送出的請求、讀回答、出錯時怎麼辦；設定換一家就換過去。
/// 用假的 DeepSeek 伺服器，不連網、不花錢。
/// </summary>
public sealed class AiProviderTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly AiQuestion Question = new("好咖啡", "地址：台北市大安區復興南路 100 號\n手沖咖啡一杯 120 元", "每天 10:00–21:00",
        new DateTime(2026, 12, 13, 15, 0, 0), true, "小明", [new AiTurn("你們有開嗎", "有喔！")], "可以刷卡嗎？");

    private static string Completion(string? content, string finish = "stop") => JsonSerializer.Serialize(new
    {
        id = "x",
        model = "deepseek-flash",
        choices = new[] { new { index = 0, message = new { role = "assistant", content }, finish_reason = finish } },
        usage = new { prompt_tokens = 820, completion_tokens = 35, prompt_cache_hit_tokens = 768, prompt_cache_miss_tokens = 52 }
    });

    private static (DeepSeekAiResponder Ai, FakeDeepSeek Server) Create(params Func<HttpResponseMessage>[] replies)
    {
        var server = new FakeDeepSeek(replies);
        var options = new AiOptions { DeepSeek = { ApiKey = "sk-test" } };
        return (new DeepSeekAiResponder(new FakeHttpFactory(server), options, NullLogger<DeepSeekAiResponder>.Instance), server);
    }

    private static Func<HttpResponseMessage> Ok(string body) => () => new HttpResponseMessage(HttpStatusCode.OK)
    {
        // DeepSeek 等待時會先送空白行保持連線
        Content = new StringContent("\n\n" + body, Encoding.UTF8, "application/json")
    };

    private static Func<HttpResponseMessage> Status(int status) => () => new HttpResponseMessage((HttpStatusCode)status)
    {
        Content = new StringContent("""{"error":{"message":"x","type":"y"}}""", Encoding.UTF8, "application/json")
    };

    [Fact]
    public async Task DeepSeek_送出的請求_用flash模型_關掉思考_JSON模式_金鑰放標頭_讀回答和用量()
    {
        var (ai, server) = Create(Ok(Completion("""{"reply":"可以刷卡喔！","needs_human":false}""")));

        var answer = await ai.AnswerAsync(Question, Ct);

        Assert.Equal(new AiAnswer("可以刷卡喔！", false, 820, 35), answer);
        var call = Assert.Single(server.Calls);
        Assert.Equal(HttpMethod.Post, call.Method);
        Assert.Equal("https://api.deepseek.com/chat/completions", call.Uri);
        Assert.Equal("Bearer sk-test", call.Authorization);

        using var body = JsonDocument.Parse(call.Body);
        var root = body.RootElement;
        Assert.Equal("deepseek-flash", root.GetProperty("model").GetString());
        Assert.Equal("disabled", root.GetProperty("thinking").GetProperty("type").GetString());
        Assert.Equal("json_object", root.GetProperty("response_format").GetProperty("type").GetString());
        Assert.False(root.GetProperty("stream").GetBoolean());

        var messages = root.GetProperty("messages");
        Assert.Equal(2, messages.GetArrayLength());
        Assert.Equal("system", messages[0].GetProperty("role").GetString());
        var system = messages[0].GetProperty("content").GetString()!;
        Assert.StartsWith(AiPrompt.System(Question), system);           // 店家資料在固定的開頭，可以被快取
        Assert.EndsWith(DeepSeekAiResponder.JsonInstruction, system);
        Assert.Contains("json", system);                                  // JSON 模式要求指示裡有「json」
        Assert.Equal("user", messages[1].GetProperty("role").GetString());
        Assert.Equal(AiPrompt.User(Question), messages[1].GetProperty("content").GetString());
    }

    [Fact]
    public async Task DeepSeek_要真人就標出來_內容空白_被截斷_被擋下_格式不對_都改成請店員()
    {
        var (human, _) = Create(Ok(Completion("""{"reply":"好的，我請店員幫您處理","needs_human":true}""")));
        Assert.Equal(new AiAnswer("好的，我請店員幫您處理", true, 820, 35), await human.AnswerAsync(Question, Ct));

        // 不是 JSON 時 DeepSeek 會把內容換成空白（finish_reason 還是 stop）
        foreach (var (content, finish) in new (string?, string)[]
                 {
                     ("   ", "stop"), (null, "stop"), ("""{"reply":"半句""", "length"),
                     ("""{"reply":"x","needs_human":false}""", "content_filter"), ("""{"answer":"x"}""", "stop"), ("[1,2]", "stop"),
                     ("""{"reply":"   ","needs_human":false}""", "stop")
                 })
        {
            var (ai, _) = Create(Ok(Completion(content, finish)));
            var answer = await ai.AnswerAsync(Question, Ct);
            Assert.Equal(AiPrompt.HandoffFallback, answer.Reply);
            Assert.True(answer.NeedsHuman);
            Assert.Equal(820, answer.InputTokens);
        }
    }

    [Fact]
    public async Task DeepSeek_對方故障或太頻繁重試一次_還是不行就記失敗_金鑰錯和餘額不足不重試()
    {
        var ok = Ok(Completion("""{"reply":"可以","needs_human":false}"""));

        var (retried, s1) = Create(Status(503), ok);
        Assert.Equal("可以", (await retried.AnswerAsync(Question, Ct)).Reply);
        Assert.Equal(2, s1.Calls.Count);

        var (rateLimited, s2) = Create(Status(429), ok);
        Assert.Equal("可以", (await rateLimited.AnswerAsync(Question, Ct)).Reply);
        Assert.Equal(2, s2.Calls.Count);

        var (network, s3) = Create(() => throw new HttpRequestException("connection reset"), ok);
        Assert.Equal("可以", (await network.AnswerAsync(Question, Ct)).Reply);
        Assert.Equal(2, s3.Calls.Count);

        var (down, s4) = Create(Status(500), Status(503), ok);
        var ex = await Assert.ThrowsAsync<AiUnavailableException>(() => down.AnswerAsync(Question, Ct));
        Assert.Equal("AI 服務暫時沒有回應，請稍後再試", ex.Message);
        Assert.Equal(2, s4.Calls.Count);

        foreach (var status in new[] { 400, 401, 402, 422 })
        {
            var (ai, server) = Create(Status(status), ok);
            await Assert.ThrowsAsync<AiUnavailableException>(() => ai.AnswerAsync(Question, Ct));
            Assert.Single(server.Calls);
        }

        var (garbage, _) = Create(() => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html>502</html>") });
        await Assert.ThrowsAsync<AiUnavailableException>(() => garbage.AnswerAsync(Question, Ct));
    }

    [Fact]
    public void AI設定_預設DeepSeek_改一個設定就換Claude_那一家沒金鑰就不能開_名稱打錯啟動失敗()
    {
        static (IAiResponder Ai, AiOptions Options) Resolve(bool demo, params (string Key, string Value)[] settings)
        {
            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(settings.Select(s => new KeyValuePair<string, string?>(s.Key, s.Value)))
                .Build();
            var options = AiOptions.From(config);
            var services = new ServiceCollection().AddLogging().AddAiResponder(demo, options).BuildServiceProvider();
            return (services.GetRequiredService<IAiResponder>(), options);
        }

        // 什麼都沒設：DeepSeek，沒金鑰 → 不能開
        var (none, noneOptions) = Resolve(false);
        Assert.IsType<UnavailableAiResponder>(none);
        Assert.False(none.IsAvailable);
        Assert.Equal("deepseek-flash", noneOptions.CurrentModel);
        Assert.Equal("DeepSeek，伺服器在中國", noneOptions.ProviderLabel);

        var (deepSeek, dsOptions) = Resolve(false, ("LineConsole:Ai:DeepSeek:ApiKey", "sk-1"));
        Assert.IsType<DeepSeekAiResponder>(deepSeek);
        Assert.True(deepSeek.IsAvailable);
        Assert.Equal("deepseek-flash", dsOptions.CurrentModel);

        var (pro, proOptions) = Resolve(false, ("LineConsole:Ai:DeepSeek:ApiKey", "sk-1"), ("LineConsole:Ai:DeepSeek:Model", "deepseek-v4-pro"));
        Assert.IsType<DeepSeekAiResponder>(pro);
        Assert.Equal("deepseek-v4-pro", proOptions.CurrentModel);

        // 換 Claude：只改 Provider（大小寫都可以），用 Claude 自己的金鑰和預設模型
        var (claude, claudeOptions) = Resolve(false, ("LineConsole:Ai:Provider", "claude"),
            ("LineConsole:Ai:DeepSeek:ApiKey", "sk-1"), ("LineConsole:Ai:Claude:ApiKey", "sk-ant-1"));
        Assert.IsType<ClaudeAiResponder>(claude);
        Assert.Equal("claude-opus-5-5", claudeOptions.CurrentModel);
        Assert.Equal("Anthropic 的 Claude", claudeOptions.ProviderLabel);

        // 選了 Claude 但只有 DeepSeek 的金鑰 → 不能開（不會偷偷改用另一家）
        var (claudeNoKey, _) = Resolve(false, ("LineConsole:Ai:Provider", "Claude"), ("LineConsole:Ai:DeepSeek:ApiKey", "sk-1"));
        Assert.IsType<UnavailableAiResponder>(claudeNoKey);

        // 展示模式一律用假的 AI，不連網
        var (demo, _) = Resolve(true, ("LineConsole:Ai:DeepSeek:ApiKey", "sk-1"));
        Assert.IsType<DemoAiResponder>(demo);

        var ex = Assert.Throws<InvalidOperationException>(() => Resolve(false, ("LineConsole:Ai:Provider", "OpenAI")));
        Assert.Contains("LineConsole:Ai:Provider", ex.Message);
    }

    private sealed record Call(HttpMethod Method, string Uri, string? Authorization, string Body);

    /// <summary>假的 DeepSeek：照順序回應，記下每次收到的請求</summary>
    private sealed class FakeDeepSeek(Func<HttpResponseMessage>[] replies) : HttpMessageHandler
    {
        public List<Call> Calls { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
            Calls.Add(new Call(request.Method, request.RequestUri!.ToString(), request.Headers.Authorization?.ToString(), body));
            return replies[Math.Min(Calls.Count, replies.Length) - 1]();
        }
    }

    private sealed class FakeHttpFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }
}
