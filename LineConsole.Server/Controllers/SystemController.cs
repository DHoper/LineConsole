using LineConsole.Infrastructure.Admin;
using LineConsole.Application.Common.Interfaces;
using LineConsole.Infrastructure;
using LineConsole.Infrastructure.Email;
using LineConsole.Infrastructure.Demo;
using LineConsole.Server.Models.Api;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LineConsole.Server.Controllers;

/// <summary>系統資訊：前端用來判斷是不是展示模式（顯示展示帳號、上方提示條）</summary>
[ApiController]
[Route("api/system")]
[AllowAnonymous]
public class SystemController : ControllerBase
{
    private readonly RuntimeInfo _runtime;
    private readonly string _version;
    private readonly bool _emailOutbox;
    private readonly bool _inviteOnly;

    public SystemController(RuntimeInfo runtime, IConfiguration configuration, IEmailSender email, RegistrationOptions registration)
    {
        _inviteOnly = registration.InviteOnly;
        _runtime = runtime;
        _emailOutbox = email is OutboxEmailSender;
        // 建置映像檔時寫入的版本（git commit），部署流程用它確認新版已經上線
        _version = configuration["LineConsole:Version"] is { Length: > 0 } v ? v : "dev";
    }

    [HttpGet("info")]
    public ApiResponse<SystemInfo> GetInfo() => ApiResponse<SystemInfo>.SuccessResponse(new SystemInfo(
        _runtime.Mode.ToString(),
        _version,
        _runtime.Mode == AppMode.Demo ? new DemoAccount(DemoData.Email, DemoData.Password) : null,
        _emailOutbox,
        _inviteOnly));
}

/// <param name="Mode">Demo 或 Live</param>
/// <param name="Version">程式版本（git commit）；本機開發是 dev</param>
/// <param name="DemoAccount">展示模式才有：公開的展示帳號</param>
/// <param name="EmailOutbox">信不會真的寄出（展示、開發）：前端顯示「查看寄出的信」</param>
/// <param name="InviteOnly">只開放收到開店邀請的人註冊</param>
public sealed record SystemInfo(string Mode, string Version, DemoAccount? DemoAccount, bool EmailOutbox, bool InviteOnly);

public sealed record DemoAccount(string Email, string Password);
