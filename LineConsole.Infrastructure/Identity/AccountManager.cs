using LineConsole.Application.Common.Interfaces;
using LineConsole.Application.Common.Models;
using LineConsole.Domain.Entities;
using LineConsole.Infrastructure.Admin;
using LineConsole.Infrastructure.Data;
using LineConsole.Infrastructure.Email;
using LineConsole.Infrastructure.Workspaces;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace LineConsole.Infrastructure.Identity;

/// <summary>
/// 帳號：註冊、登入、Email 驗證、忘記密碼、改密碼（ASP.NET Core Identity）。
/// 註冊時一併建立個人資料和自己的工作區（或加入邀請的工作區），全部在同一個資料庫交易裡：失敗就全部不算。
/// </summary>
public class AccountManager : IAccountManager
{
    private const string LoginFailedMessage = "Email 或密碼不正確";

    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _users;
    private readonly SignInManager<ApplicationUser> _signIn;
    private readonly ITokenGenerator _tokens;
    private readonly IWorkspaceProvisioning _workspaces;
    private readonly ICurrentUser _currentUser;
    private readonly IEmailSender _email;
    private readonly IPublicUrl _url;
    private readonly AuthOptions _options;
    private readonly SecurityStampCache _stamps;
    private readonly RuntimeInfo _runtime;
    private readonly RegistrationOptions _registration;
    private readonly TimeProvider _time;
    private readonly ILogger<AccountManager> _logger;

    public AccountManager(ApplicationDbContext db, UserManager<ApplicationUser> users, SignInManager<ApplicationUser> signIn, ITokenGenerator tokens,
        IWorkspaceProvisioning workspaces, ICurrentUser currentUser, IEmailSender email, IPublicUrl url, AuthOptions options,
        SecurityStampCache stamps, RuntimeInfo runtime, RegistrationOptions registration, TimeProvider time, ILogger<AccountManager> logger)
    {
        _registration = registration;
        _time = time;
        _db = db;
        _users = users;
        _signIn = signIn;
        _tokens = tokens;
        _workspaces = workspaces;
        _currentUser = currentUser;
        _email = email;
        _url = url;
        _options = options;
        _stamps = stamps;
        _runtime = runtime;
        _logger = logger;
    }

    // ---------- 註冊 ----------

    public Task<RegisterResult> RegisterAsync(RegisterInput request, CancellationToken ct = default) =>
        RegisterCoreAsync(request, trusted: false, ct);

    /// <summary>系統自己建立帳號（展示資料）：不用開店邀請。只有程式內部能呼叫，網頁上的註冊走 <see cref="RegisterAsync"/></summary>
    internal Task<RegisterResult> RegisterTrustedAsync(RegisterInput request, CancellationToken ct = default) =>
        RegisterCoreAsync(request, trusted: true, ct);

    private async Task<RegisterResult> RegisterCoreAsync(RegisterInput request, bool trusted, CancellationToken ct)
    {
        var email = WorkspaceService.NormalizeEmail(request.Email);
        var displayName = (request.DisplayName ?? "").Trim();
        if (displayName.Length == 0) displayName = email.Split('@')[0];
        if (displayName.Length > 50) displayName = displayName[..50];
        var invitationToken = string.IsNullOrWhiteSpace(request.InvitationToken) ? null : request.InvitationToken.Trim();
        var signupToken = string.IsNullOrWhiteSpace(request.SignupToken) ? null : request.SignupToken.Trim();

        // 自己開店：只開放受邀者註冊時要有開店邀請（被店家邀請當成員的不受影響）
        Guid? signupId = null;
        if (invitationToken is null && (signupToken is not null || (_registration.InviteOnly && !trusted)))
        {
            if (signupToken is null)
                throw new AppException("REGISTRATION_INVITE_ONLY", "目前在內部測試，只開放收到邀請的人註冊。請用邀請信裡的連結註冊。");
            var signup = await FindSignupAsync(signupToken, ct);
            var status = PlatformAdminService.StatusOf(signup, _time.GetUtcNow().UtcDateTime);
            if (status == "expired") throw new AppException("INVITATION_EXPIRED", "邀請已經過期，請聯絡 LineConsole 重新寄一封");
            if (status == "revoked") throw new AppException("INVITATION_REVOKED", "這個邀請已經作廢，請用最新的那封邀請信");
            if (status == "accepted") throw new AppException("INVITATION_ACCEPTED", "這個邀請已經用過了，請直接登入");
            if (!string.Equals(signup.Email, email, StringComparison.Ordinal))
                throw new AppException("INVITATION_EMAIL_MISMATCH", $"這個邀請是寄給 {signup.Email} 的，請用那個 Email 註冊");
            signupId = signup.Id;
        }

        ApplicationUser? user = null;

        // 資料庫連線短暫中斷時，整段重做（PostgreSQL 的自動重試要求交易包在 execution strategy 裡）
        var strategy = _db.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
            _db.ChangeTracker.Clear();
            await using var tx = await _db.Database.BeginTransactionAsync(ct);

            user = new ApplicationUser { UserName = email, Email = email, AccountType = RoleNames.User };
            Check(await _users.CreateAsync(user, request.Password ?? ""), "REGISTER_FAILED");
            Check(await _users.AddToRoleAsync(user, RoleNames.User), "REGISTER_FAILED");

            var profile = UserProfile.Create(user.Id, displayName);
            _db.UserProfiles.Add(new Data.EfEntities.UserProfileEntity
            {
                Id = profile.Id,
                IdentityUserId = user.Id,
                DisplayName = profile.DisplayName,
                CreatedAt = profile.CreatedAt,
                UpdatedAt = profile.UpdatedAt
            });
            await _db.SaveChangesAsync(ct);

            if (invitationToken is not null)
            {
                // 從邀請連結註冊：加入對方的工作區；邀請信寄到這個 Email，等於已經證明信箱是他的
                await _workspaces.JoinByInvitationAsync(profile.Id, email, invitationToken, ct);
                user.EmailConfirmed = true;
                Check(await _users.UpdateAsync(user), "REGISTER_FAILED");
            }
            else
            {
                var name = string.IsNullOrWhiteSpace(request.WorkspaceName) ? $"{displayName} 的店" : request.WorkspaceName.Trim();
                await _workspaces.CreateWorkspaceAsync(profile.Id, name, ct);
                if (signupId is { } sid)
                {
                    // 條件更新：同一封邀請同時被用兩次時，只有一邊會成功
                    var used = await _db.PlatformInvitations.Where(i => i.Id == sid && i.AcceptedAt == null && i.RevokedAt == null)
                        .ExecuteUpdateAsync(s => s.SetProperty(i => i.AcceptedAt, _time.GetUtcNow().UtcDateTime), ct);
                    if (used == 0) throw new AppException("INVITATION_ACCEPTED", "這個邀請已經用過了，請直接登入");
                    // 邀請信寄到這個 Email，等於已經證明信箱是他的
                    user.EmailConfirmed = true;
                    Check(await _users.UpdateAsync(user), "REGISTER_FAILED");
                }
            }

            await tx.CommitAsync(ct);
        });

        if (!user!.EmailConfirmed)
            await SendConfirmationAsync(user, displayName, ct);

        return new RegisterResult(user.Id, _options.RequireConfirmedEmail && !user.EmailConfirmed);
    }

    /// <summary>註冊頁用：開店邀請寄給誰、還能不能用</summary>
    public async Task<Application.Admin.PlatformInvitationPreview> PreviewSignupAsync(string token, CancellationToken ct = default)
    {
        var signup = await FindSignupAsync(token, ct);
        return new Application.Admin.PlatformInvitationPreview(signup.Email, PlatformAdminService.StatusOf(signup, _time.GetUtcNow().UtcDateTime));
    }

    private async Task<Data.EfEntities.Saas.PlatformInvitationEntity> FindSignupAsync(string token, CancellationToken ct)
    {
        var hash = WorkspaceService.HashToken(token.Trim());
        return await _db.PlatformInvitations.AsNoTracking().FirstOrDefaultAsync(i => i.TokenHash == hash, ct)
               ?? throw new NotFoundException("INVITATION_NOT_FOUND", "邀請連結無效，請確認是不是整段網址都有複製到");
    }

    // ---------- 登入 ----------

    public async Task<LoginResult> LoginAsync(string email, string password, CancellationToken ct = default)
    {
        var user = string.IsNullOrWhiteSpace(email) ? null : await _users.FindByEmailAsync(email.Trim());
        if (user is null)
            throw new AppException("LOGIN_FAILED", LoginFailedMessage);

        // 先驗密碼（密碼錯 5 次鎖 15 分鐘），密碼對了才告訴他「還沒驗證 Email」：不讓別人試出誰註冊過
        if (await _users.IsLockedOutAsync(user))
            throw new AppException("ACCOUNT_LOCKED", "密碼錯太多次，帳號暫時鎖住了。請 15 分鐘後再試，或用「忘記密碼」重設。");

        var result = await _signIn.CheckPasswordSignInAsync(user, password ?? "", lockoutOnFailure: true);
        if (result.IsLockedOut)
            throw new AppException("ACCOUNT_LOCKED", "密碼錯太多次，帳號暫時鎖住了。請 15 分鐘後再試，或用「忘記密碼」重設。");
        if (!result.Succeeded)
            throw new AppException("LOGIN_FAILED", LoginFailedMessage);

        if (_options.RequireConfirmedEmail && !user.EmailConfirmed)
            throw new AppException("EMAIL_NOT_CONFIRMED", "請先到信箱點驗證連結。沒收到信可以按「重寄驗證信」。");

        return await IssueAsync(user, ct);
    }

    private async Task<LoginResult> IssueAsync(ApplicationUser user, CancellationToken ct)
    {
        var roles = await _users.GetRolesAsync(user);
        var role = PickRole(roles);
        var (token, expiresAt) = _tokens.GenerateToken(new JwtPayload
        {
            UserId = user.Id,
            Email = user.Email ?? string.Empty,
            Role = role,
            SecurityStamp = await _users.GetSecurityStampAsync(user)
        });
        return new LoginResult { Token = token, ExpiresAt = expiresAt, User = await DescribeAsync(user, role, ct) };
    }

    public async Task<CurrentUserInfo> GetCurrentAsync(CancellationToken ct = default)
    {
        var user = await RequireCurrentUserAsync();
        var roles = await _users.GetRolesAsync(user);
        return await DescribeAsync(user, PickRole(roles), ct);
    }

    /// <summary>同時有兩個角色時（例如展示帳號）以平台管理員為準</summary>
    private static string PickRole(IList<string> roles) => roles.Contains(RoleNames.Admin) ? RoleNames.Admin : roles.FirstOrDefault() ?? RoleNames.User;

    private async Task<CurrentUserInfo> DescribeAsync(ApplicationUser user, string role, CancellationToken ct)
    {
        var profile = await _db.UserProfiles.AsNoTracking().FirstOrDefaultAsync(p => p.IdentityUserId == user.Id, ct)
                      ?? throw new AppException("PROFILE_NOT_FOUND", "找不到對應的使用者資料");
        var workspaces = await (from m in _db.WorkspaceMembers.AsNoTracking()
                                join w in _db.Workspaces on m.WorkspaceId equals w.Id
                                where m.UserProfileId == profile.Id
                                orderby m.CreatedAt
                                select new { w.Id, w.Name, m.Role }).ToListAsync(ct);
        return new CurrentUserInfo
        {
            UserId = user.Id,
            Email = user.Email ?? string.Empty,
            DisplayName = profile.DisplayName,
            Role = role,
            EmailConfirmed = user.EmailConfirmed,
            Workspaces = workspaces.Select(w => new WorkspaceMembershipInfo(w.Id, w.Name, w.Role)).ToList()
        };
    }

    // ---------- Email 驗證 ----------

    public async Task ConfirmEmailAsync(ConfirmEmailInput input, CancellationToken ct = default)
    {
        var user = string.IsNullOrWhiteSpace(input.UserId) ? null : await _users.FindByIdAsync(input.UserId);
        if (user is null)
            throw new AppException("CONFIRM_FAILED", "驗證連結無效，請重寄驗證信");
        if (user.EmailConfirmed)
            return;
        var result = await _users.ConfirmEmailAsync(user, input.Token ?? "");
        if (!result.Succeeded)
            throw new AppException("CONFIRM_FAILED", "驗證連結無效或已經過期，請重寄驗證信");
    }

    public async Task ResendConfirmationAsync(string email, CancellationToken ct = default)
    {
        var user = string.IsNullOrWhiteSpace(email) ? null : await _users.FindByEmailAsync(email.Trim());
        if (user is null || user.EmailConfirmed)
            return;   // 不透露這個 Email 有沒有註冊
        var name = await _db.UserProfiles.Where(p => p.IdentityUserId == user.Id).Select(p => p.DisplayName).FirstOrDefaultAsync(ct);
        await SendConfirmationAsync(user, name ?? "", ct);
    }

    private async Task SendConfirmationAsync(ApplicationUser user, string displayName, CancellationToken ct)
    {
        var token = await _users.GenerateEmailConfirmationTokenAsync(user);
        var link = _url.Combine($"verify-email?userId={Uri.EscapeDataString(user.Id)}&token={Uri.EscapeDataString(token)}");
        await SendSafelyAsync(EmailTemplates.ConfirmEmail(user.Email!, string.IsNullOrWhiteSpace(displayName) ? "" : displayName, link), ct);
    }

    // ---------- 密碼 ----------

    public async Task ForgotPasswordAsync(string email, CancellationToken ct = default)
    {
        var user = string.IsNullOrWhiteSpace(email) ? null : await _users.FindByEmailAsync(email.Trim());
        if (user is null || IsSharedDemoAccount(user))
            return;   // 不透露這個 Email 有沒有註冊；共用的展示帳號不能重設密碼
        var token = await _users.GeneratePasswordResetTokenAsync(user);
        var link = _url.Combine($"reset-password?userId={Uri.EscapeDataString(user.Id)}&token={Uri.EscapeDataString(token)}");
        await SendSafelyAsync(EmailTemplates.ResetPassword(user.Email!, link), ct);
    }

    public async Task ResetPasswordAsync(ResetPasswordInput input, CancellationToken ct = default)
    {
        var user = string.IsNullOrWhiteSpace(input.UserId) ? null : await _users.FindByIdAsync(input.UserId);
        if (user is null || IsSharedDemoAccount(user))
            throw new AppException("RESET_FAILED", "重設連結無效，請重新申請");

        var result = await _users.ResetPasswordAsync(user, input.Token ?? "", input.NewPassword ?? "");
        if (!result.Succeeded)
        {
            var invalidToken = result.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.InvalidToken));
            throw new AppException("RESET_FAILED", invalidToken ? "重設連結無效或已經過期，請重新申請" : Describe(result));
        }

        // 能從信箱點連結重設，代表信箱是他的：順便算驗證過，並解除鎖定
        if (!user.EmailConfirmed)
        {
            user.EmailConfirmed = true;
            await _users.UpdateAsync(user);
        }
        await _users.ResetAccessFailedCountAsync(user);
        await _users.SetLockoutEndDateAsync(user, null);
        _stamps.Invalidate(user.Id);   // 重設密碼會換安全戳記：所有裝置的登入失效
    }

    public async Task<LoginResult> ChangePasswordAsync(ChangePasswordInput input, CancellationToken ct = default)
    {
        var user = await RequireCurrentUserAsync();
        EnsureNotSharedDemoAccount(user);
        var result = await _users.ChangePasswordAsync(user, input.CurrentPassword ?? "", input.NewPassword ?? "");
        if (!result.Succeeded)
            throw new AppException("CHANGE_PASSWORD_FAILED", Describe(result));
        _stamps.Invalidate(user.Id);
        // 其他裝置登出；這個裝置換一張新的憑證，不用重新登入
        return await IssueAsync(user, ct);
    }

    public async Task SignOutEverywhereAsync(CancellationToken ct = default)
    {
        var user = await RequireCurrentUserAsync();
        EnsureNotSharedDemoAccount(user);
        await _users.UpdateSecurityStampAsync(user);
        _stamps.Invalidate(user.Id);
    }

    // ---------- 工具 ----------

    /// <summary>展示模式的展示帳號大家共用：不能改密碼、重設密碼、登出所有裝置（不然別人就進不來了）</summary>
    private bool IsSharedDemoAccount(ApplicationUser user) =>
        _runtime.Mode == AppMode.Demo && string.Equals(user.Email, Demo.DemoData.Email, StringComparison.OrdinalIgnoreCase);

    private void EnsureNotSharedDemoAccount(ApplicationUser user)
    {
        if (IsSharedDemoAccount(user))
            throw new AppException("DEMO_ACCOUNT_READONLY", "展示帳號大家共用，不能改密碼或登出所有裝置。想試這些功能，請自己註冊一個帳號。");
    }

    private async Task<ApplicationUser> RequireCurrentUserAsync()
    {
        var id = _currentUser.IdentityUserId ?? throw new AppException("UNAUTHENTICATED", "請先登入");
        return await _users.FindByIdAsync(id) ?? throw new AppException("UNAUTHENTICATED", "請先登入");
    }

    /// <summary>寄信失敗不讓整個請求失敗（例如註冊已經完成），記下來，使用者可以按「重寄」</summary>
    private async Task SendSafelyAsync(EmailMessage message, CancellationToken ct)
    {
        try
        {
            await _email.SendAsync(message, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "寄信失敗：{Subject}", message.Subject);
        }
    }

    private static string Describe(IdentityResult result) => string.Join("；", result.Errors.Select(e => e.Description));

    private static void Check(IdentityResult result, string code)
    {
        if (!result.Succeeded)
            throw new AppException(code, Describe(result));
    }
}
