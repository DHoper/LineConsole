namespace LineConsole.Application.UserProfiles.Models;

/// <summary>使用者詳細資料</summary>
public record class UserProfileDetails
{
    /// <summary>UserProfile 主鍵</summary>
    public Guid UserProfileId { get; init; }

    /// <summary>IdentityUser 的 Id</summary>
    public string IdentityUserId { get; init; } = string.Empty;

    /// <summary>顯示名稱</summary>
    public string DisplayName { get; init; } = string.Empty;
}
