namespace LineConsole.Application.Common.Models;

/// <summary>
/// 定義產出 JWT Token 時所需的使用者資料內容
/// </summary>
public record JwtPayload
{
    /// <summary>使用者識別碼</summary>
    public string UserId { get; init; } = string.Empty;

    /// <summary>使用者 Email</summary>
    public string Email { get; init; } = string.Empty;

    /// <summary>使用者所屬角色（平台層級：User／Admin）</summary>
    public string Role { get; init; } = string.Empty;

    /// <summary>
    /// 安全戳記（ASP.NET Identity 的 SecurityStamp）。改密碼、重設密碼、按「登出所有裝置」時會換掉，
    /// 舊的登入憑證就跟著失效。
    /// </summary>
    public string SecurityStamp { get; init; } = string.Empty;
}
