using System.Threading.RateLimiting;
using LineConsole.Server.Models.Api;
using Microsoft.AspNetCore.RateLimiting;

namespace LineConsole.Server.Security;

/// <summary>
/// 限流：擋暴力猜密碼、灌爆 API。數字都可以用設定改（LineConsole:RateLimit:...）。
/// - auth：登入、註冊，每個 IP 每分鐘 AuthPerMinute 次（預設 20）。
/// - 其他 API：每個 IP 每分鐘 ApiPerMinute 次（預設 600）。
/// - 推播的追蹤連結（/r/...）：每個 IP 每分鐘 LinkPerMinute 次（預設 120），避免有人狂點灌點擊數、拖慢資料庫。
/// - LINE Webhook 不用 IP 分：所有官方帳號的 Webhook 都從 LINE 的同一批 IP 送來，改成每個官方帳號每分鐘 WebhookPerMinute 次（預設 3000）。
/// 超過回 429，附 Retry-After。
/// </summary>
public static class RateLimiting
{
    public const string AuthPolicy = "auth";

    public static IServiceCollection AddLineConsoleRateLimiting(this IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection("LineConsole:RateLimit");
        var authPerMinute = section.GetValue("AuthPerMinute", 20);
        var apiPerMinute = section.GetValue("ApiPerMinute", 600);
        var webhookPerMinute = section.GetValue("WebhookPerMinute", 3000);
        var linkPerMinute = section.GetValue("LinkPerMinute", 120);

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = async (context, ct) =>
            {
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                    context.HttpContext.Response.Headers.RetryAfter = ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString();
                await context.HttpContext.Response.WriteAsJsonAsync(
                    ApiResponse<ApiEmptyResult>.FailResponse("TOO_MANY_REQUESTS", "請求太頻繁，請稍後再試"), ct);
            };

            options.AddPolicy(AuthPolicy, http => RateLimitPartition.GetFixedWindowLimiter(
                $"auth:{ClientIp(http)}",
                _ => PerMinute(authPerMinute)));

            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(http =>
            {
                var path = http.Request.Path;
                if (path.StartsWithSegments("/r"))
                    return RateLimitPartition.GetFixedWindowLimiter($"link:{ClientIp(http)}", _ => PerMinute(linkPerMinute));
                if (!path.StartsWithSegments("/api"))
                    return RateLimitPartition.GetNoLimiter("static");

                if (path.StartsWithSegments("/api/webhooks/line", out var rest))
                    return RateLimitPartition.GetFixedWindowLimiter($"webhook:{rest}", _ => PerMinute(webhookPerMinute));

                return RateLimitPartition.GetFixedWindowLimiter($"api:{ClientIp(http)}", _ => PerMinute(apiPerMinute));
            });
        });

        return services;
    }

    private static FixedWindowRateLimiterOptions PerMinute(int permits) => new()
    {
        PermitLimit = permits,
        Window = TimeSpan.FromMinutes(1),
        QueueLimit = 0,
        AutoReplenishment = true
    };

    private static string ClientIp(HttpContext http) => http.Connection.RemoteIpAddress?.ToString() ?? "unknown";
}
