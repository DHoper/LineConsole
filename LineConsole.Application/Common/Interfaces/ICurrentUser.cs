namespace LineConsole.Application.Common.Interfaces;

/// <summary>
/// 目前登入的使用者。由 Server 層從 JWT 取出，應用層用它做授權判斷，不直接碰 HttpContext。
/// </summary>
public interface ICurrentUser
{
    /// <summary>ASP.NET Identity 的使用者 ID；沒有登入時是 null</summary>
    string? IdentityUserId { get; }

    /// <summary>前端指定要操作的工作區（標頭 X-Workspace-Id）；沒指定是 null，用使用者的第一個工作區</summary>
    Guid? RequestedWorkspaceId => null;

    /// <summary>訪客 IP（記在操作紀錄裡）</summary>
    string? IpAddress => null;
}
