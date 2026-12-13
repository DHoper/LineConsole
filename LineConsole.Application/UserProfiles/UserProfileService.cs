using LineConsole.Application.UserProfiles.Interfaces;
using LineConsole.Application.UserProfiles.Models;
using LineConsole.Domain.Entities;
using LineConsole.Application.Common.Models;

namespace LineConsole.Application.UserProfiles;

/// <summary>
/// 提供使用者擴充資料的註冊、查詢、刪除等應用層邏輯（非帳號登入）
/// </summary>
public class UserProfileService : IUserProfileService
{
    private readonly IUserProfileRepository _userRepository;

    public UserProfileService(IUserProfileRepository userRepository)
    {
        _userRepository = userRepository;
    }

    /// <summary>
    /// 註冊新的 UserProfile（IdentityUser 剛建立完成後呼叫）。
    /// 官方帳號不在註冊時綁：之後從「官方帳號」新增，會先向 LINE 驗證 token
    /// </summary>
    public async Task<CreateUserProfileResult> RegisterAsync(CreateUserProfileInput input)
    {
        var userProfile = UserProfile.Create(
            input.IdentityUserId,
            input.DisplayName,
            input.AvatarUrl,
            input.OrganizationCode
        );
        await _userRepository.AddAsync(userProfile);
        return new CreateUserProfileResult { Id = userProfile.Id };
    }

    /// <summary>
    /// 根據 IdentityUserId 查詢使用者擴充資料（不包含 LINE 官方帳號）
    /// </summary>
    public async Task<UserProfileDTO?> GetByIdentityUserIdAsync(string identityUserId)
    {
        var user = await _userRepository.FindByIdentityUserIdAsync(identityUserId);
        if (user is null) return null;

        return new UserProfileDTO
        {
            Id = user.Id,
            IdentityUserId = user.IdentityUserId,
            DisplayName = user.DisplayName,
            AvatarUrl = user.AvatarUrl,
            OrganizationCode = user.OrganizationCode,
            CreatedAt = user.CreatedAt,
            UpdatedAt = user.UpdatedAt
        };
    }

    /// <summary>
    /// 刪除指定的 UserProfile 資料
    /// </summary>
    public async Task DeleteAsync(Guid userProfileId)
    {
        await _userRepository.DeleteAsync(userProfileId);
    }

    /// <summary>回傳使用者詳細資料</summary>
    public async Task<UserProfileDetails?> GetDetailsByIdentityUserIdAsync(string identityUserId)
    {
        var user = await _userRepository.FindByIdentityUserIdAsync(identityUserId);
        if (user is null) return null;

        return new UserProfileDetails
        {
            UserProfileId = user.Id,
            IdentityUserId = user.IdentityUserId,
            DisplayName = user.DisplayName
        };
    }
}
