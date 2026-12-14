using LineConsole.Application.Common.Interfaces;
using LineConsole.Application.Common.Models;
using LineConsole.Server.Models.Api;
using LineConsole.Server.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace LineConsole.Server.Controllers;

/// <summary>
/// 帳號：註冊、登入、登出、Email 驗證、忘記密碼、改密碼。
/// 登入成功會設定 httpOnly Cookie（瀏覽器用）；回應裡也有 token（API 工具用）。
/// 會被拿來猜密碼、灌信的 API 都有較嚴格的限流。
/// </summary>
[ApiController]
[Route("api/auth")]
public class AuthController : ControllerBase
{
    private readonly IAccountManager _accounts;

    public AuthController(IAccountManager accounts)
    {
        _accounts = accounts;
    }

    [HttpPost("register")]
    [AllowAnonymous, EnableRateLimiting(RateLimiting.AuthPolicy)]
    public async Task<ApiResponse<RegisterResult>> RegisterAsync([FromBody] RegisterInput request, CancellationToken ct) =>
        ApiResponse<RegisterResult>.SuccessResponse(await _accounts.RegisterAsync(request, ct));

    /// <summary>開店邀請的內容：註冊頁用來帶入 Email、顯示邀請是否還有效</summary>
    [HttpGet("signup-invitations/{token}")]
    [AllowAnonymous, EnableRateLimiting(RateLimiting.AuthPolicy)]
    public async Task<ApiResponse<Application.Admin.PlatformInvitationPreview>> SignupPreviewAsync([FromRoute] string token, CancellationToken ct) =>
        ApiResponse<Application.Admin.PlatformInvitationPreview>.SuccessResponse(await _accounts.PreviewSignupAsync(token, ct));

    [HttpPost("login")]
    [AllowAnonymous, EnableRateLimiting(RateLimiting.AuthPolicy)]
    public async Task<ActionResult<ApiResponse<LoginResult>>> LoginAsync([FromBody] LoginInput request, CancellationToken ct)
    {
        try
        {
            var result = await _accounts.LoginAsync(request.Email, request.Password, ct);
            SessionCookie.Set(HttpContext, result.Token, result.ExpiresAt);
            return ApiResponse<LoginResult>.SuccessResponse(result);
        }
        catch (AppException ex)
        {
            return Unauthorized(ApiResponse<LoginResult>.FailResponse(ex.Code, ex.Message));
        }
    }

    /// <summary>登出這個裝置（清掉 Cookie）</summary>
    [HttpPost("logout")]
    [AllowAnonymous]
    public ApiResponse<ApiEmptyResult> Logout()
    {
        SessionCookie.Clear(HttpContext);
        return ApiResponse<ApiEmptyResult>.SuccessResponse(new ApiEmptyResult());
    }

    /// <summary>目前登入的人和他的工作區（前端每次打開網頁先問這個）</summary>
    [HttpGet("me")]
    public async Task<ApiResponse<CurrentUserInfo>> MeAsync(CancellationToken ct) =>
        ApiResponse<CurrentUserInfo>.SuccessResponse(await _accounts.GetCurrentAsync(ct));

    [HttpPost("confirm-email")]
    [AllowAnonymous, EnableRateLimiting(RateLimiting.AuthPolicy)]
    public async Task<ApiResponse<ApiEmptyResult>> ConfirmEmailAsync([FromBody] ConfirmEmailInput input, CancellationToken ct)
    {
        await _accounts.ConfirmEmailAsync(input, ct);
        return Ok();
    }

    /// <summary>重寄驗證信：不管 Email 有沒有註冊都回成功</summary>
    [HttpPost("resend-confirmation")]
    [AllowAnonymous, EnableRateLimiting(RateLimiting.AuthPolicy)]
    public async Task<ApiResponse<ApiEmptyResult>> ResendConfirmationAsync([FromBody] EmailOnlyInput input, CancellationToken ct)
    {
        await _accounts.ResendConfirmationAsync(input.Email, ct);
        return Ok();
    }

    /// <summary>忘記密碼：不管 Email 有沒有註冊都回成功（不透露誰有帳號）</summary>
    [HttpPost("forgot-password")]
    [AllowAnonymous, EnableRateLimiting(RateLimiting.AuthPolicy)]
    public async Task<ApiResponse<ApiEmptyResult>> ForgotPasswordAsync([FromBody] EmailOnlyInput input, CancellationToken ct)
    {
        await _accounts.ForgotPasswordAsync(input.Email, ct);
        return Ok();
    }

    /// <summary>用信裡的連結重設密碼：所有裝置都會被登出，要用新密碼重新登入</summary>
    [HttpPost("reset-password")]
    [AllowAnonymous, EnableRateLimiting(RateLimiting.AuthPolicy)]
    public async Task<ApiResponse<ApiEmptyResult>> ResetPasswordAsync([FromBody] ResetPasswordInput input, CancellationToken ct)
    {
        await _accounts.ResetPasswordAsync(input, ct);
        SessionCookie.Clear(HttpContext);
        return Ok();
    }

    /// <summary>改密碼：其他裝置登出，這個裝置換新的登入憑證</summary>
    [HttpPost("change-password")]
    [EnableRateLimiting(RateLimiting.AuthPolicy)]
    public async Task<ApiResponse<LoginResult>> ChangePasswordAsync([FromBody] ChangePasswordInput input, CancellationToken ct)
    {
        var result = await _accounts.ChangePasswordAsync(input, ct);
        SessionCookie.Set(HttpContext, result.Token, result.ExpiresAt);
        return ApiResponse<LoginResult>.SuccessResponse(result);
    }

    /// <summary>登出所有裝置（包含這個）</summary>
    [HttpPost("sign-out-everywhere")]
    public async Task<ApiResponse<ApiEmptyResult>> SignOutEverywhereAsync(CancellationToken ct)
    {
        await _accounts.SignOutEverywhereAsync(ct);
        SessionCookie.Clear(HttpContext);
        return Ok();
    }

    private static new ApiResponse<ApiEmptyResult> Ok() => ApiResponse<ApiEmptyResult>.SuccessResponse(new ApiEmptyResult());
}
