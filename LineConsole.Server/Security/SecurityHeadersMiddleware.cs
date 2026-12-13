namespace LineConsole.Server.Security;

/// <summary>
/// 基本的安全標頭：不准被別的網站用 iframe 嵌入（防點擊劫持）、瀏覽器不准猜檔案類型、
/// 連到別的網站時不帶完整網址、不准用相機麥克風定位等裝置功能。
/// 內容安全政策（CSP）要配合前端逐項確認，排在上線前的資安檢查（docs/PLAN.md M11）。
/// </summary>
public sealed class SecurityHeadersMiddleware(RequestDelegate next)
{
    public Task InvokeAsync(HttpContext context)
    {
        context.Response.OnStarting(() =>
        {
            var headers = context.Response.Headers;
            headers["X-Content-Type-Options"] = "nosniff";
            headers["X-Frame-Options"] = "DENY";
            headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
            headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=()";
            return Task.CompletedTask;
        });
        return next(context);
    }
}
