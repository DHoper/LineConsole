using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Caching.Memory;

namespace LineConsole.Infrastructure.Identity;

/// <summary>帳號相關設定</summary>
/// <param name="RequireConfirmedEmail">沒驗證 Email 能不能登入（正式模式預設要驗證；展示模式不用）</param>
public sealed record AuthOptions(bool RequireConfirmedEmail);

/// <summary>
/// 查使用者目前的安全戳記，確認登入憑證還有效（改密碼、登出所有裝置之後，舊的憑證就不能用）。
/// 每個請求都查資料庫太浪費，記在記憶體 1 分鐘；同一台主機上改了密碼會立刻清掉。
/// </summary>
public sealed class SecurityStampCache
{
    private static readonly TimeSpan Ttl = TimeSpan.FromMinutes(1);
    private readonly IMemoryCache _cache;

    public SecurityStampCache(IMemoryCache cache)
    {
        _cache = cache;
    }

    public async Task<string?> GetAsync(string userId, UserManager<ApplicationUser> users)
    {
        if (_cache.TryGetValue(Key(userId), out string? stamp))
            return stamp;
        var user = await users.FindByIdAsync(userId);
        stamp = user?.SecurityStamp;
        _cache.Set(Key(userId), stamp, Ttl);
        return stamp;
    }

    public void Invalidate(string userId) => _cache.Remove(Key(userId));

    private static string Key(string userId) => "sst:" + userId;
}

/// <summary>Identity 的錯誤訊息翻成中文（預設是英文，會直接顯示給使用者）</summary>
public sealed class ChineseIdentityErrorDescriber : IdentityErrorDescriber
{
    public override IdentityError DefaultError() => new() { Code = nameof(DefaultError), Description = "發生錯誤，請再試一次" };
    public override IdentityError PasswordMismatch() => new() { Code = nameof(PasswordMismatch), Description = "密碼不正確" };
    public override IdentityError InvalidToken() => new() { Code = nameof(InvalidToken), Description = "連結無效或已經過期" };
    public override IdentityError InvalidEmail(string? email) => new() { Code = nameof(InvalidEmail), Description = "Email 格式不正確" };
    public override IdentityError InvalidUserName(string? userName) => new() { Code = nameof(InvalidUserName), Description = "Email 格式不正確" };
    public override IdentityError DuplicateEmail(string email) => new() { Code = nameof(DuplicateEmail), Description = "這個 Email 已經註冊過了，請直接登入或用「忘記密碼」" };
    public override IdentityError DuplicateUserName(string userName) => new() { Code = nameof(DuplicateUserName), Description = "這個 Email 已經註冊過了，請直接登入或用「忘記密碼」" };
    public override IdentityError PasswordTooShort(int length) => new() { Code = nameof(PasswordTooShort), Description = $"密碼至少要 {length} 個字元" };
    public override IdentityError PasswordRequiresDigit() => new() { Code = nameof(PasswordRequiresDigit), Description = "密碼至少要有一個數字" };
    public override IdentityError PasswordRequiresLower() => new() { Code = nameof(PasswordRequiresLower), Description = "密碼至少要有一個小寫英文字母" };
    public override IdentityError PasswordRequiresUpper() => new() { Code = nameof(PasswordRequiresUpper), Description = "密碼至少要有一個大寫英文字母" };
    public override IdentityError PasswordRequiresNonAlphanumeric() => new() { Code = nameof(PasswordRequiresNonAlphanumeric), Description = "密碼至少要有一個符號" };
    public override IdentityError PasswordRequiresUniqueChars(int uniqueChars) => new() { Code = nameof(PasswordRequiresUniqueChars), Description = $"密碼至少要有 {uniqueChars} 種不同的字元" };
    public override IdentityError UserLockoutNotEnabled() => new() { Code = nameof(UserLockoutNotEnabled), Description = "這個帳號不能鎖定" };
    public override IdentityError ConcurrencyFailure() => new() { Code = nameof(ConcurrencyFailure), Description = "資料剛被別人改過，請重新整理後再試" };
}
