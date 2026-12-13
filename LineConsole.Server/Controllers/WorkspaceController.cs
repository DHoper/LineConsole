using LineConsole.Application.Audit;
using LineConsole.Application.Friends;
using LineConsole.Application.Workspaces;
using LineConsole.Server.Models.Api;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using LineConsole.Server.Security;

namespace LineConsole.Server.Controllers;

/// <summary>
/// 目前的工作區（店家）：名稱、團隊成員、邀請、操作紀錄。
/// 要操作哪個工作區由 X-Workspace-Id 標頭指定；沒帶就用第一個。
/// </summary>
[ApiController]
[Route("api/workspace")]
public class WorkspaceController : ControllerBase
{
    private readonly IWorkspaceService _workspaces;
    private readonly IAuditLog _audit;

    public WorkspaceController(IWorkspaceService workspaces, IAuditLog audit)
    {
        _workspaces = workspaces;
        _audit = audit;
    }

    [HttpGet]
    public async Task<ApiResponse<WorkspaceDetail>> GetAsync(CancellationToken ct) =>
        ApiResponse<WorkspaceDetail>.SuccessResponse(await _workspaces.GetCurrentAsync(ct));

    [HttpPut]
    public async Task<ApiResponse<WorkspaceDetail>> RenameAsync([FromBody] RenameWorkspaceInput input, CancellationToken ct) =>
        ApiResponse<WorkspaceDetail>.SuccessResponse(await _workspaces.RenameAsync(input, ct));

    [HttpGet("team")]
    public async Task<ApiResponse<TeamView>> TeamAsync(CancellationToken ct) =>
        ApiResponse<TeamView>.SuccessResponse(await _workspaces.GetTeamAsync(ct));

    /// <summary>邀請成員：會寄信（限流，避免被拿來灌信）</summary>
    [HttpPost("invitations")]
    [EnableRateLimiting(RateLimiting.AuthPolicy)]
    public async Task<ApiResponse<InvitationView>> InviteAsync([FromBody] InviteMemberInput input, CancellationToken ct) =>
        ApiResponse<InvitationView>.SuccessResponse(await _workspaces.InviteAsync(input, ct));

    [HttpDelete("invitations/{invitationId:guid}")]
    public async Task<ApiResponse<ApiEmptyResult>> RevokeAsync([FromRoute] Guid invitationId, CancellationToken ct)
    {
        await _workspaces.RevokeInvitationAsync(invitationId, ct);
        return Done();
    }

    [HttpPut("members/{userProfileId:guid}/role")]
    public async Task<ApiResponse<ApiEmptyResult>> ChangeRoleAsync([FromRoute] Guid userProfileId, [FromBody] ChangeRoleInput input, CancellationToken ct)
    {
        await _workspaces.ChangeRoleAsync(userProfileId, input, ct);
        return Done();
    }

    [HttpDelete("members/{userProfileId:guid}")]
    public async Task<ApiResponse<ApiEmptyResult>> RemoveAsync([FromRoute] Guid userProfileId, CancellationToken ct)
    {
        await _workspaces.RemoveMemberAsync(userProfileId, ct);
        return Done();
    }

    /// <summary>自己離開這個工作區</summary>
    [HttpPost("leave")]
    public async Task<ApiResponse<ApiEmptyResult>> LeaveAsync(CancellationToken ct)
    {
        await _workspaces.LeaveAsync(ct);
        return Done();
    }

    /// <summary>操作紀錄（管理員以上），新的在前面</summary>
    [HttpGet("audit-logs")]
    public async Task<ApiResponse<PagedResult<AuditLogView>>> AuditLogsAsync([FromQuery] int page = 1, [FromQuery] int pageSize = 50, CancellationToken ct = default) =>
        ApiResponse<PagedResult<AuditLogView>>.SuccessResponse(await _audit.ListAsync(page, pageSize, ct));

    private static ApiResponse<ApiEmptyResult> Done() => ApiResponse<ApiEmptyResult>.SuccessResponse(new ApiEmptyResult());
}

/// <summary>邀請連結：打開時不用登入就能看到是哪個店家邀請；接受要登入（或用邀請碼註冊）</summary>
[ApiController]
[Route("api/invitations/{token}")]
public class InvitationsController : ControllerBase
{
    private readonly IWorkspaceService _workspaces;

    public InvitationsController(IWorkspaceService workspaces)
    {
        _workspaces = workspaces;
    }

    [HttpGet]
    [AllowAnonymous, EnableRateLimiting(RateLimiting.AuthPolicy)]
    public async Task<ApiResponse<InvitationPreview>> PreviewAsync([FromRoute] string token, CancellationToken ct) =>
        ApiResponse<InvitationPreview>.SuccessResponse(await _workspaces.PreviewInvitationAsync(token, ct));

    [HttpPost("accept")]
    public async Task<ApiResponse<WorkspaceMembershipResult>> AcceptAsync([FromRoute] string token, CancellationToken ct) =>
        ApiResponse<WorkspaceMembershipResult>.SuccessResponse(await _workspaces.AcceptInvitationAsync(token, ct));
}
