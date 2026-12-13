using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using LineConsole.Application.Common.Interfaces;

namespace LineConsole.Server.Security;

/// <summary>
/// 從這次請求取出目前的使用者（JWT 的 sub＝Identity 使用者 ID）、要操作的工作區（X-Workspace-Id 標頭）、來源 IP
/// </summary>
public class HttpCurrentUser : ICurrentUser
{
    public const string WorkspaceHeader = "X-Workspace-Id";

    private readonly IHttpContextAccessor _accessor;

    public HttpCurrentUser(IHttpContextAccessor accessor)
    {
        _accessor = accessor;
    }

    public string? IdentityUserId
    {
        get
        {
            var user = _accessor.HttpContext?.User;
            if (user?.Identity?.IsAuthenticated != true)
                return null;
            // JwtBearer 預設會把 sub 對應成 NameIdentifier；兩個都看，不受對應設定影響
            return user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue(JwtRegisteredClaimNames.Sub);
        }
    }

    public Guid? RequestedWorkspaceId =>
        Guid.TryParse(_accessor.HttpContext?.Request.Headers[WorkspaceHeader].ToString(), out var id) ? id : null;

    /// <summary>真實 IP（經過 CloudFront 時由 EdgeProxyMiddleware 換成訪客的 IP）</summary>
    public string? IpAddress => _accessor.HttpContext?.Connection.RemoteIpAddress?.ToString();
}
