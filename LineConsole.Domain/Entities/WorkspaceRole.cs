namespace LineConsole.Domain.Entities;

/// <summary>
/// 工作區（一個店家）裡的角色，數字越大權限越多：
/// - Member：日常操作（圖文選單、好友、標籤、推播、自動回覆、對話）。
/// - Admin：再加上綁定／解除官方帳號、邀請與移除成員、看操作紀錄。
/// - Owner：再加上方案與付款、改成員角色為管理員、刪除工作區。每個工作區只有一位。
/// </summary>
public enum WorkspaceRole
{
    Member = 1,
    Admin = 2,
    Owner = 3
}

public static class WorkspaceRoleExtensions
{
    public static bool AtLeast(this WorkspaceRole role, WorkspaceRole required) => role >= required;

    public static string DisplayName(this WorkspaceRole role) => role switch
    {
        WorkspaceRole.Owner => "擁有者",
        WorkspaceRole.Admin => "管理員",
        _ => "成員"
    };
}
