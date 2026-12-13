using LineConsole.Application.AutoReplies;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LineConsole.Infrastructure.AutoReplies.Ai;

/// <summary>可以用的 AI 服務（LineConsole:Ai:Provider 的值，不分大小寫）</summary>
public static class AiProviders
{
    public const string DeepSeek = "DeepSeek";
    public const string Claude = "Claude";
}

/// <summary>某一家 AI 的金鑰和模型</summary>
public sealed class AiProviderOptions
{
    public string? ApiKey { get; set; }

    /// <summary>不設就用那一家的預設模型</summary>
    public string? Model { get; set; }
}

/// <summary>
/// AI 設定（LineConsole:Ai:*）。用哪一家看 <see cref="Provider"/>：預設 DeepSeek，改成 Claude 就換過去，不用改程式。
/// 兩家的金鑰分開放（SSM）：/protogonos/lineconsole/prod/LineConsole/Ai/DeepSeek/ApiKey、…/LineConsole/Ai/Claude/ApiKey。
/// </summary>
public sealed class AiOptions
{
    public string Provider { get; set; } = AiProviders.DeepSeek;
    public AiProviderOptions DeepSeek { get; set; } = new();
    public AiProviderOptions Claude { get; set; } = new();

    /// <summary>每個工作區每月最多幾次 AI 回覆（含後台試問）。M10 之後依方案決定</summary>
    public int MonthlyLimit { get; set; } = 500;

    /// <summary>同一位客人一小時內最多幾次 AI 回覆（避免有人狂傳訊息花掉額度）</summary>
    public int PerFriendHourlyLimit { get; set; } = 10;

    public bool UsesClaude => Is(AiProviders.Claude);

    /// <summary>目前選的那一家的設定</summary>
    public AiProviderOptions Current => UsesClaude ? Claude : DeepSeek;

    public bool HasApiKey => !string.IsNullOrWhiteSpace(Current.ApiKey);

    public string CurrentModel => string.IsNullOrWhiteSpace(Current.Model)
        ? UsesClaude ? ClaudeAiResponder.DefaultModel : DeepSeekAiResponder.DefaultModel
        : Current.Model.Trim();

    /// <summary>給店家看的：開 AI 客服時，客人的訊息會送到哪裡</summary>
    public string ProviderLabel => UsesClaude ? "Anthropic 的 Claude" : "DeepSeek，伺服器在中國";

    private bool Is(string name) => string.Equals(Provider?.Trim(), name, StringComparison.OrdinalIgnoreCase);

    /// <summary>讀設定；AI 名稱打錯就啟動失敗（不要默默用錯的那一家）</summary>
    public static AiOptions From(IConfiguration configuration)
    {
        var options = new AiOptions();
        configuration.GetSection("LineConsole:Ai").Bind(options);
        if (!options.Is(AiProviders.DeepSeek) && !options.Is(AiProviders.Claude))
            throw new InvalidOperationException(
                $"LineConsole:Ai:Provider 只能是 {AiProviders.DeepSeek} 或 {AiProviders.Claude}（現在是「{options.Provider}」）");
        return options;
    }
}

public static class AiServiceCollectionExtensions
{
    /// <summary>
    /// 決定「問 AI」用哪一個：展示模式用假的（不連網、不花錢）；
    /// 正式環境用設定選的那一家，那一家沒設金鑰就顯示「還沒開放」、不能開。
    /// </summary>
    public static IServiceCollection AddAiResponder(this IServiceCollection services, bool demo, AiOptions options)
    {
        services.AddSingleton(options);
        if (demo)
            services.AddSingleton<IAiResponder, DemoAiResponder>();
        else if (!options.HasApiKey)
            services.AddSingleton<IAiResponder, UnavailableAiResponder>();
        else if (options.UsesClaude)
            services.AddSingleton<IAiResponder, ClaudeAiResponder>();
        else
        {
            services.AddHttpClient(DeepSeekAiResponder.HttpClientName, c => c.Timeout = DeepSeekAiResponder.Timeout);
            services.AddSingleton<IAiResponder, DeepSeekAiResponder>();
        }
        return services;
    }
}
