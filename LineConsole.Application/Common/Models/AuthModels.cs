using LineConsole.Domain.Entities;

namespace LineConsole.Application.Common.Models;

/// <summary>註冊資料</summary>
public class RegisterInput
{
    /// <summary>Email，作為登入帳號</summary>
    public string Email { get; set; } = string.Empty;

    /// <summary>密碼（至少 8 碼、要有數字）</summary>
    public string Password { get; set; } = string.Empty;

    /// <summary>顯示名稱</summary>
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>店家名稱（工作區名稱）；沒填就用「顯示名稱的店」</summary>
    public string? WorkspaceName { get; set; }

    /// <summary>從邀請連結註冊時帶的邀請碼：直接加入那個工作區，不另外開自己的工作區</summary>
    public string? InvitationToken { get; set; }

    /// <summary>開店邀請碼（平台管理員寄的）：只開放受邀者註冊時，自己開店要有這個</summary>
    public string? SignupToken { get; set; }
}

public record class LoginInput
{
    public string Email { get; init; } = string.Empty;
    public string Password { get; init; } = string.Empty;
}

/// <summary>註冊結果</summary>
public record RegisterResult(string UserId, bool EmailConfirmationRequired);

/// <summary>
/// 登入成功後回傳的資料。瀏覽器用的登入憑證另外放在 httpOnly Cookie（JavaScript 讀不到）；
/// Token 也放在回應裡，給 API 工具、整合測試用。
/// </summary>
public record class LoginResult
{
    public string Token { get; init; } = string.Empty;

    /// <summary>Token 的過期時間（Unix 秒）</summary>
    public long ExpiresAt { get; init; }

    public CurrentUserInfo User { get; init; } = new();
}

/// <summary>目前登入的使用者，以及他所在的工作區</summary>
public record class CurrentUserInfo
{
    public string UserId { get; init; } = string.Empty;
    public string Email { get; init; } = string.Empty;
    public string DisplayName { get; init; } = string.Empty;

    /// <summary>平台角色：User 或 Admin（平台管理員）</summary>
    public string Role { get; init; } = string.Empty;

    public bool EmailConfirmed { get; init; }

    public List<WorkspaceMembershipInfo> Workspaces { get; init; } = [];
}

public record WorkspaceMembershipInfo(Guid Id, string Name, WorkspaceRole Role);

public record ConfirmEmailInput(string UserId, string Token);
public record EmailOnlyInput(string Email);
public record ResetPasswordInput(string UserId, string Token, string NewPassword);
public record ChangePasswordInput(string CurrentPassword, string NewPassword);
