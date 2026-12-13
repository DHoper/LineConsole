using System.Net;
using System.Security.Cryptography;
using System.Text;
using LineConsole.Server.Models.Api;

namespace LineConsole.Server.Security;

/// <summary>
/// 正式環境的網路路徑：訪客 → CloudFront（HTTPS）→ 主機上的 Caddy（HTTPS）→ 這個程式。
/// 設定 LineConsole:Edge:OriginSecret 後啟用：
/// 1. 只接受 CloudFront 轉來的請求：CloudFront 會帶一個只有它知道的標頭（X-Origin-Verify），
///    沒帶或不對就回 403。有人知道主機 IP 直接連，也繞不過 CloudFront。
/// 2. 訪客的真實 IP（限流、記錄都用它）：有 CloudFront-Viewer-Address 就用它；
///    沒有的話取 X-Forwarded-For 的最後一個：CloudFront 會把訪客 IP 加在最後面，Caddy 原封不動轉過來
///    （前面的值訪客可以自己亂填，不採用）。只有通過第 1 項檢查的請求才採信這些標頭，外人偽造沒有用。
/// 3. 訪客一律是 HTTPS（CloudFront 會把 http 轉成 https），所以把請求標成 https，HSTS、Cookie 的 Secure 才會正確。
/// 健康檢查（/healthz、/readyz）不檢查：主機自己、Caddy 要能直接打。
/// </summary>
public sealed class EdgeProxyMiddleware
{
    public const string OriginHeader = "X-Origin-Verify";
    public const string ViewerAddressHeader = "CloudFront-Viewer-Address";

    private readonly RequestDelegate _next;
    private readonly byte[] _secret;

    public EdgeProxyMiddleware(RequestDelegate next, string originSecret)
    {
        _next = next;
        _secret = Encoding.UTF8.GetBytes(originSecret);
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var path = context.Request.Path;
        if (path.StartsWithSegments("/healthz") || path.StartsWithSegments("/readyz"))
        {
            await _next(context);
            return;
        }

        var presented = Encoding.UTF8.GetBytes(context.Request.Headers[OriginHeader].ToString());
        if (!CryptographicOperations.FixedTimeEquals(presented, _secret))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await context.Response.WriteAsJsonAsync(ApiResponse<ApiEmptyResult>.FailResponse("FORBIDDEN", "請透過正式網址連線"));
            return;
        }

        if (TryParseViewerAddress(context.Request.Headers[ViewerAddressHeader].ToString(), out var ip)
            || TryParseLastForwardedFor(context.Request.Headers["X-Forwarded-For"].ToString(), out ip))
            context.Connection.RemoteIpAddress = ip;

        context.Request.Scheme = "https";
        await _next(context);
    }

    /// <summary>X-Forwarded-For 是「IP, IP, …」，取最後一個（CloudFront 加上的訪客 IP）</summary>
    internal static bool TryParseLastForwardedFor(string value, out IPAddress? ip)
    {
        ip = null;
        var last = value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).LastOrDefault();
        return last is not null && IPAddress.TryParse(last, out ip);
    }

    /// <summary>CloudFront-Viewer-Address 的格式是「IP:埠」，IPv6 也是最後一個冒號後面是埠（例如 2001:db8::1:443）</summary>
    internal static bool TryParseViewerAddress(string value, out IPAddress? ip)
    {
        ip = null;
        var lastColon = value.LastIndexOf(':');
        if (lastColon <= 0)
            return false;
        return IPAddress.TryParse(value[..lastColon].Trim('[', ']'), out ip);
    }
}
