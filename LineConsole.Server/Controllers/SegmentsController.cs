using LineConsole.Application.Tags;
using LineConsole.Server.Models.Api;
using Microsoft.AspNetCore.Mvc;

namespace LineConsole.Server.Controllers;

/// <summary>分眾（標籤條件組合）和依分眾顯示不同圖文選單</summary>
[ApiController]
[Route("api/accounts/{accountId:guid}")]
public class SegmentsController : ControllerBase
{
    private readonly ISegmentService _segments;
    private readonly ISegmentMenuService _menus;

    public SegmentsController(ISegmentService segments, ISegmentMenuService menus)
    {
        _segments = segments;
        _menus = menus;
    }

    [HttpGet("segments")]
    public async Task<ApiResponse<List<SegmentView>>> ListAsync([FromRoute] Guid accountId, CancellationToken ct) =>
        ApiResponse<List<SegmentView>>.SuccessResponse(await _segments.ListAsync(accountId, ct));

    [HttpPost("segments")]
    public async Task<ApiResponse<SegmentView>> CreateAsync([FromRoute] Guid accountId, [FromBody] SaveSegmentInput input, CancellationToken ct) =>
        ApiResponse<SegmentView>.SuccessResponse(await _segments.CreateAsync(accountId, input, ct));

    [HttpPut("segments/{segmentId:guid}")]
    public async Task<ApiResponse<SegmentView>> UpdateAsync([FromRoute] Guid accountId, [FromRoute] Guid segmentId, [FromBody] SaveSegmentInput input,
        CancellationToken ct) =>
        ApiResponse<SegmentView>.SuccessResponse(await _segments.UpdateAsync(accountId, segmentId, input, ct));

    [HttpDelete("segments/{segmentId:guid}")]
    public async Task<ApiResponse<ApiEmptyResult>> DeleteAsync([FromRoute] Guid accountId, [FromRoute] Guid segmentId, CancellationToken ct)
    {
        await _segments.DeleteAsync(accountId, segmentId, ct);
        return ApiResponse<ApiEmptyResult>.SuccessResponse(new ApiEmptyResult());
    }

    /// <summary>還沒存的條件：先算人數、看幾個範例</summary>
    [HttpPost("segments/preview")]
    public async Task<ApiResponse<SegmentPreview>> PreviewAsync([FromRoute] Guid accountId, [FromBody] SegmentConditions conditions, CancellationToken ct) =>
        ApiResponse<SegmentPreview>.SuccessResponse(await _segments.PreviewAsync(accountId, conditions, ct));

    [HttpGet("segment-menus")]
    public async Task<ApiResponse<SegmentMenuStatus>> MenusAsync([FromRoute] Guid accountId, CancellationToken ct) =>
        ApiResponse<SegmentMenuStatus>.SuccessResponse(await _menus.GetAsync(accountId, ct));

    [HttpPost("segment-menus")]
    public async Task<ApiResponse<SegmentMenuRuleView>> CreateMenuRuleAsync([FromRoute] Guid accountId, [FromBody] SaveSegmentMenuRuleInput input,
        CancellationToken ct) =>
        ApiResponse<SegmentMenuRuleView>.SuccessResponse(await _menus.CreateRuleAsync(accountId, input, ct));

    [HttpDelete("segment-menus/{ruleId:guid}")]
    public async Task<ApiResponse<ApiEmptyResult>> DeleteMenuRuleAsync([FromRoute] Guid accountId, [FromRoute] Guid ruleId, CancellationToken ct)
    {
        await _menus.DeleteRuleAsync(accountId, ruleId, ct);
        return ApiResponse<ApiEmptyResult>.SuccessResponse(new ApiEmptyResult());
    }

    /// <summary>調整優先順序：依序傳所有規則的 ID</summary>
    [HttpPut("segment-menus/order")]
    public async Task<ApiResponse<SegmentMenuStatus>> ReorderAsync([FromRoute] Guid accountId, [FromBody] List<Guid> ruleIds, CancellationToken ct) =>
        ApiResponse<SegmentMenuStatus>.SuccessResponse(await _menus.ReorderAsync(accountId, ruleIds, ct));

    [HttpPost("segment-menus/sync")]
    public async Task<ApiResponse<SegmentMenuStatus>> SyncAsync([FromRoute] Guid accountId, CancellationToken ct) =>
        ApiResponse<SegmentMenuStatus>.SuccessResponse(await _menus.SyncNowAsync(accountId, ct));
}
