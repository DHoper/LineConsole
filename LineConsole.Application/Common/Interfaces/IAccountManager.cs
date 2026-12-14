using LineConsole.Application.Common.Models;

namespace LineConsole.Application.Common.Interfaces;

/// <summary>帳號：註冊、登入、Email 驗證、忘記密碼</summary>
public interface IAccountManager
{
    /// <summary>
    /// 註冊：建立帳號＋個人資料＋自己的工作區（擁有者）。
    /// 帶邀請碼時改成加入邀請的工作區，而且 Email 已經由邀請信證明過，不用再驗證。
    /// </summary>
    Task<RegisterResult> RegisterAsync(RegisterInput request, CancellationToken ct = default);

    /// <summary>開店邀請的內容（註冊頁用，不需要登入）</summary>
    Task<Admin.PlatformInvitationPreview> PreviewSignupAsync(string token, CancellationToken ct = default);

    /// <summary>登入。密碼錯 5 次鎖 15 分鐘；需要驗證 Email 時，沒驗證的不能登入</summary>
    Task<LoginResult> LoginAsync(string email, string password, CancellationToken ct = default);

    /// <summary>目前登入者的資料與工作區</summary>
    Task<CurrentUserInfo> GetCurrentAsync(CancellationToken ct = default);

    Task ConfirmEmailAsync(ConfirmEmailInput input, CancellationToken ct = default);

    /// <summary>重寄驗證信。不管 Email 有沒有註冊都回成功（不透露誰有帳號）</summary>
    Task ResendConfirmationAsync(string email, CancellationToken ct = default);

    /// <summary>寄重設密碼信。不管 Email 有沒有註冊都回成功</summary>
    Task ForgotPasswordAsync(string email, CancellationToken ct = default);

    Task ResetPasswordAsync(ResetPasswordInput input, CancellationToken ct = default);

    /// <summary>改密碼：其他裝置的登入失效；這個裝置回傳新的登入憑證</summary>
    Task<LoginResult> ChangePasswordAsync(ChangePasswordInput input, CancellationToken ct = default);

    /// <summary>登出所有裝置：換掉安全戳記，所有登入憑證失效</summary>
    Task SignOutEverywhereAsync(CancellationToken ct = default);
}
