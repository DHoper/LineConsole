using LineConsole.Application.Common.Interfaces;
using LineConsole.Infrastructure.Email;
using LineConsole.Server.Models.Api;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LineConsole.Server.Controllers;

/// <summary>
/// 展示、開發模式：信不會真的寄出，在這裡看「寄給某個 Email 的信」（驗證信、重設密碼、邀請）。
/// 一定要指定收件人，不能列出全部（展示站是公開的，不讓人看到別人的 Email）。正式模式用 SES 寄信，這裡一律 404。
/// </summary>
[ApiController]
[Route("api/demo/emails")]
[AllowAnonymous]
public class DemoEmailsController : ControllerBase
{
    [HttpGet]
    public ActionResult<ApiResponse<List<SentEmail>>> List([FromQuery] string? to)
    {
        if (HttpContext.RequestServices.GetRequiredService<IEmailSender>() is not OutboxEmailSender)
            return NotFound(ApiResponse<ApiEmptyResult>.FailResponse("NOT_FOUND", "正式環境的信會真的寄出，這裡看不到"));
        if (string.IsNullOrWhiteSpace(to))
            return BadRequest(ApiResponse<ApiEmptyResult>.FailResponse("EMAIL_REQUIRED", "請輸入收件人 Email"));
        var outbox = HttpContext.RequestServices.GetRequiredService<DevEmailOutbox>();
        return ApiResponse<List<SentEmail>>.SuccessResponse(outbox.List(to.Trim()).Take(20).ToList());
    }
}
