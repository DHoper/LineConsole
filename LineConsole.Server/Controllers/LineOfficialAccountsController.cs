using LineConsole.Application.LineOfficialAccounts.Interfaces;
using LineConsole.Application.LineOfficialAccounts.Models;
using LineConsole.Server.Models.Api;
using Microsoft.AspNetCore.Mvc;

namespace LineConsole.Server.Controllers;

/// <summary>
/// 目前工作區的 LINE 官方帳號：列表、新增（會向 LINE 驗證 token、自動設定 Webhook、匯入好友）、解除綁定。
/// 新增、解除、重新設定要管理員以上。
/// </summary>
[ApiController]
[Route("api/accounts")]
public class LineOfficialAccountsController : ControllerBase
{
    private readonly IOfficialAccountService _accounts;

    public LineOfficialAccountsController(IOfficialAccountService accounts)
    {
        _accounts = accounts;
    }

    [HttpGet]
    public async Task<ApiResponse<List<OfficialAccountSummary>>> ListAsync(CancellationToken ct) =>
        ApiResponse<List<OfficialAccountSummary>>.SuccessResponse(await _accounts.ListAsync(ct));

    [HttpPost]
    public async Task<ApiResponse<OfficialAccountSummary>> CreateAsync([FromBody] CreateOfficialAccountInput input, CancellationToken ct) =>
        ApiResponse<OfficialAccountSummary>.SuccessResponse(await _accounts.CreateAsync(input, ct));

    /// <summary>解除綁定：只刪本地資料，LINE 上的圖文選單不會被刪</summary>
    [HttpDelete("{lineOfficialAccountId:guid}")]
    public async Task<ApiResponse<ApiEmptyResult>> DeleteAsync([FromRoute] Guid lineOfficialAccountId, CancellationToken ct)
    {
        await _accounts.DeleteAsync(lineOfficialAccountId, ct);
        return ApiResponse<ApiEmptyResult>.SuccessResponse(new ApiEmptyResult());
    }

    /// <summary>重新向 LINE 設定 Webhook 網址並測試連線</summary>
    [HttpPost("{lineOfficialAccountId:guid}/webhook")]
    public async Task<ApiResponse<OfficialAccountSummary>> ConfigureWebhookAsync([FromRoute] Guid lineOfficialAccountId, CancellationToken ct) =>
        ApiResponse<OfficialAccountSummary>.SuccessResponse(await _accounts.ConfigureWebhookAsync(lineOfficialAccountId, ct));

    /// <summary>重新向 LINE 檢查帳號狀態（認證帳號、@ID）</summary>
    [HttpPost("{lineOfficialAccountId:guid}/check")]
    public async Task<ApiResponse<OfficialAccountSummary>> CheckAsync([FromRoute] Guid lineOfficialAccountId, CancellationToken ct) =>
        ApiResponse<OfficialAccountSummary>.SuccessResponse(await _accounts.CheckCapabilitiesAsync(lineOfficialAccountId, ct));

    /// <summary>店家設定 LINE 方案、確認已關掉 LINE 自己的自動回應</summary>
    [HttpPut("{lineOfficialAccountId:guid}/setup")]
    public async Task<ApiResponse<OfficialAccountSummary>> UpdateSetupAsync([FromRoute] Guid lineOfficialAccountId, [FromBody] UpdateAccountSetupInput input, CancellationToken ct) =>
        ApiResponse<OfficialAccountSummary>.SuccessResponse(await _accounts.UpdateSetupAsync(lineOfficialAccountId, input, ct));

    /// <summary>開始匯入好友（背景進行）</summary>
    [HttpPost("{lineOfficialAccountId:guid}/friends/import")]
    public async Task<ApiResponse<FollowerImportStatus>> StartImportAsync([FromRoute] Guid lineOfficialAccountId, CancellationToken ct) =>
        ApiResponse<FollowerImportStatus>.SuccessResponse(await _accounts.StartFollowerImportAsync(lineOfficialAccountId, ct));

    /// <summary>最近一次匯入好友的進度</summary>
    [HttpGet("{lineOfficialAccountId:guid}/friends/import")]
    public async Task<ApiResponse<FollowerImportStatus>> ImportStatusAsync([FromRoute] Guid lineOfficialAccountId, CancellationToken ct) =>
        ApiResponse<FollowerImportStatus>.SuccessResponse(await _accounts.GetFollowerImportAsync(lineOfficialAccountId, ct));
}
