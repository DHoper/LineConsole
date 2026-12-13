using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using LineConsole.Application.Common.Interfaces;
using LineConsole.Infrastructure.Identity;
using LineConsole.Infrastructure.Security;
using LineConsole.Server.Models.Api;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using AppJwtPayload = LineConsole.Application.Common.Models.JwtPayload;

namespace LineConsole.Server.Security;

/// <summary>
/// 瀏覽器的登入狀態放在 httpOnly Cookie：JavaScript 讀不到，網頁就算被插入惡意程式也偷不走登入憑證。
/// - SameSite=Strict：別的網站發出的請求不會帶這個 Cookie。
/// - 再加一道防護（CSRF）：用 Cookie 登入時，會改資料的請求一定要帶 X-LineConsole-Client 標頭，別的網站的表單做不到。
/// - API 工具、測試仍然可以用 Authorization: Bearer 標頭（優先於 Cookie）。
/// </summary>
public static class SessionCookie
{
    public const string Name = "lc_session";
    public const string ClientHeader = "X-LineConsole-Client";
    public const string ClientHeaderValue = "web";
    private const string FromCookieItem = "lc.session.fromCookie";

    public static void Set(HttpContext http, string token, long expiresAtUnix) =>
        http.Response.Cookies.Append(Name, token, new CookieOptions
        {
            HttpOnly = true,
            Secure = http.Request.IsHttps,
            SameSite = SameSiteMode.Strict,
            Path = "/",
            Expires = DateTimeOffset.FromUnixTimeSeconds(expiresAtUnix),
            IsEssential = true
        });

    public static void Clear(HttpContext http) =>
        http.Response.Cookies.Delete(Name, new CookieOptions { HttpOnly = true, Secure = http.Request.IsHttps, SameSite = SameSiteMode.Strict, Path = "/" });

    public static bool CameFromCookie(HttpContext http) => http.Items.ContainsKey(FromCookieItem);

    /// <summary>JwtBearer 的事件：沒有 Authorization 標頭就讀 Cookie；驗證通過後再比對安全戳記</summary>
    public static JwtBearerEvents Events() => new()
    {
        OnMessageReceived = context =>
        {
            if (string.IsNullOrEmpty(context.Request.Headers.Authorization)
                && context.Request.Cookies.TryGetValue(Name, out var token) && !string.IsNullOrEmpty(token))
            {
                context.Token = token;
                context.HttpContext.Items[FromCookieItem] = true;
            }
            return Task.CompletedTask;
        },
        OnTokenValidated = async context =>
        {
            var principal = context.Principal!;
            var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier) ?? principal.FindFirstValue(JwtRegisteredClaimNames.Sub);
            var stamp = principal.FindFirstValue(JwtTokenGenerator.SecurityStampClaim);
            if (string.IsNullOrEmpty(userId) || string.IsNullOrEmpty(stamp))
            {
                context.Fail("登入憑證缺少必要資訊");
                return;
            }

            var services = context.HttpContext.RequestServices;
            var current = await services.GetRequiredService<SecurityStampCache>()
                .GetAsync(userId, services.GetRequiredService<UserManager<ApplicationUser>>());
            if (current is null || !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(current), Encoding.UTF8.GetBytes(stamp)))
                context.Fail("登入已失效（改過密碼或登出所有裝置），請重新登入");
        },
        OnAuthenticationFailed = context =>
        {
            // Cookie 裡的憑證過期、失效：順便清掉，前端就知道要回登入頁
            if (CameFromCookie(context.HttpContext))
                Clear(context.HttpContext);
            return Task.CompletedTask;
        }
    };
}

/// <summary>
/// 用 Cookie 登入時，會改資料的 /api 請求要帶 X-LineConsole-Client: web（防 CSRF）。
/// 不用登入就能呼叫的帳號 API（登入、註冊、忘記密碼…）只收 JSON，別的網站送不出來，所以不檢查；
/// LINE Webhook、金流通知是外部系統呼叫，也不檢查（它們各自驗簽章）。
/// </summary>
public sealed class CsrfProtectionMiddleware
{
    private static readonly string[] ExemptPrefixes =
    [
        "/api/webhooks/",
        "/api/auth/login",
        "/api/auth/register",
        "/api/auth/logout",
        "/api/auth/confirm-email",
        "/api/auth/resend-confirmation",
        "/api/auth/forgot-password",
        "/api/auth/reset-password",
    ];

    private readonly RequestDelegate _next;

    public CsrfProtectionMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task Invoke(HttpContext context)
    {
        var request = context.Request;
        if (NeedsCheck(request) && request.Headers[SessionCookie.ClientHeader] != SessionCookie.ClientHeaderValue)
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await context.Response.WriteAsJsonAsync(ApiResponse<ApiEmptyResult>.FailResponse("CSRF_REJECTED", "請求被拒絕，請重新整理頁面再試"));
            return;
        }
        await _next(context);
    }

    private static bool NeedsCheck(HttpRequest request)
    {
        if (HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method) || HttpMethods.IsOptions(request.Method))
            return false;
        if (!request.Path.StartsWithSegments("/api"))
            return false;
        // 有 Authorization 標頭就不是用 Cookie 登入（瀏覽器不會自動帶 Authorization，別的網站做不到）
        if (!string.IsNullOrEmpty(request.Headers.Authorization))
            return false;
        if (!request.Cookies.ContainsKey(SessionCookie.Name))
            return false;
        var path = request.Path.Value ?? "";
        return !ExemptPrefixes.Any(p => path.StartsWith(p, StringComparison.OrdinalIgnoreCase));
    }
}

/// <summary>Cookie 登入的憑證剩不到一半時間就換一張新的：常用的人不會被登出，很久沒用的會過期</summary>
public sealed class SessionRefreshMiddleware
{
    private readonly RequestDelegate _next;

    public SessionRefreshMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task Invoke(HttpContext context, JwtSettings settings, ITokenGenerator tokens, TimeProvider time)
    {
        var user = context.User;
        if (SessionCookie.CameFromCookie(context) && user.Identity?.IsAuthenticated == true
            && long.TryParse(user.FindFirstValue(JwtRegisteredClaimNames.Exp), out var exp))
        {
            var remaining = DateTimeOffset.FromUnixTimeSeconds(exp) - time.GetUtcNow();
            if (remaining < settings.Lifetime / 2)
            {
                var (token, expiresAt) = tokens.GenerateToken(new AppJwtPayload
                {
                    UserId = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue(JwtRegisteredClaimNames.Sub) ?? "",
                    Email = user.FindFirstValue(ClaimTypes.Email) ?? user.FindFirstValue(JwtRegisteredClaimNames.Email) ?? "",
                    Role = user.FindFirstValue(ClaimTypes.Role) ?? RoleNames.User,
                    SecurityStamp = user.FindFirstValue(JwtTokenGenerator.SecurityStampClaim) ?? ""
                });
                SessionCookie.Set(context, token, expiresAt);
            }
        }
        await _next(context);
    }
}
