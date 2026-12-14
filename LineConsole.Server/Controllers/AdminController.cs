using LineConsole.Application.Admin;
using LineConsole.Server.Models.Api;
using Microsoft.AspNetCore.Mvc;

namespace LineConsole.Server.Controllers;

/// <summary>
/// 平台管理後台（只有平台管理員）：開店邀請、店家列表與停用、使用者列表、用量。
/// 要登入；是不是平台管理員由服務每次查資料庫確認（不靠登入憑證裡的角色，拿掉管理員權限馬上生效）。
/// </summary>
[ApiController]
[Route("api/admin")]
public class AdminController : ControllerBase
{
    private readonly IPlatformAdminService _admin;

    public AdminController(IPlatformAdminService admin)
    {
        _admin = admin;
    }

    [HttpGet("overview")]
    public async Task<ApiResponse<AdminOverview>> OverviewAsync(CancellationToken ct) =>
        ApiResponse<AdminOverview>.SuccessResponse(await _admin.OverviewAsync(ct));

    [HttpGet("invitations")]
    public async Task<ApiResponse<List<PlatformInvitationView>>> InvitationsAsync(CancellationToken ct) =>
        ApiResponse<List<PlatformInvitationView>>.SuccessResponse(await _admin.ListInvitationsAsync(ct));

    [HttpPost("invitations")]
    public async Task<ApiResponse<PlatformInvitationView>> InviteAsync([FromBody] CreatePlatformInvitationInput input, CancellationToken ct) =>
        ApiResponse<PlatformInvitationView>.SuccessResponse(await _admin.InviteAsync(input, ct));

    [HttpDelete("invitations/{id:guid}")]
    public async Task<ApiResponse<ApiEmptyResult>> RevokeAsync([FromRoute] Guid id, CancellationToken ct)
    {
        await _admin.RevokeInvitationAsync(id, ct);
        return ApiResponse<ApiEmptyResult>.SuccessResponse(new ApiEmptyResult());
    }

    [HttpGet("workspaces")]
    public async Task<ApiResponse<List<AdminWorkspaceView>>> WorkspacesAsync(CancellationToken ct) =>
        ApiResponse<List<AdminWorkspaceView>>.SuccessResponse(await _admin.ListWorkspacesAsync(ct));

    [HttpPost("workspaces/{id:guid}/disable")]
    public async Task<ApiResponse<ApiEmptyResult>> DisableAsync([FromRoute] Guid id, [FromBody] DisableWorkspaceInput input, CancellationToken ct)
    {
        await _admin.DisableWorkspaceAsync(id, input, ct);
        return ApiResponse<ApiEmptyResult>.SuccessResponse(new ApiEmptyResult());
    }

    [HttpPost("workspaces/{id:guid}/enable")]
    public async Task<ApiResponse<ApiEmptyResult>> EnableAsync([FromRoute] Guid id, CancellationToken ct)
    {
        await _admin.EnableWorkspaceAsync(id, ct);
        return ApiResponse<ApiEmptyResult>.SuccessResponse(new ApiEmptyResult());
    }

    [HttpGet("users")]
    public async Task<ApiResponse<List<AdminUserView>>> UsersAsync(CancellationToken ct) =>
        ApiResponse<List<AdminUserView>>.SuccessResponse(await _admin.ListUsersAsync(ct));
}
