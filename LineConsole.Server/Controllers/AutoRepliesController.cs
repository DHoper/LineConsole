using LineConsole.Application.AutoReplies;
using LineConsole.Application.Friends;
using LineConsole.Server.Models.Api;
using Microsoft.AspNetCore.Mvc;

namespace LineConsole.Server.Controllers;

/// <summary>自動回覆：歡迎訊息、關鍵字回覆、營業時間外回覆、AI 客服、回覆紀錄</summary>
[ApiController]
[Route("api/accounts/{accountId:guid}/auto-reply")]
public class AutoRepliesController : ControllerBase
{
    private readonly IAutoReplyService _service;

    public AutoRepliesController(IAutoReplyService service)
    {
        _service = service;
    }

    [HttpGet]
    public async Task<ApiResponse<AutoReplySettingsView>> GetAsync([FromRoute] Guid accountId, CancellationToken ct) =>
        ApiResponse<AutoReplySettingsView>.SuccessResponse(await _service.GetSettingsAsync(accountId, ct));

    [HttpPut("welcome")]
    public async Task<ApiResponse<AutoReplySettingsView>> SaveWelcomeAsync([FromRoute] Guid accountId, [FromBody] SaveWelcomeInput input, CancellationToken ct) =>
        ApiResponse<AutoReplySettingsView>.SuccessResponse(await _service.SaveWelcomeAsync(accountId, input, ct));

    [HttpPut("away")]
    public async Task<ApiResponse<AutoReplySettingsView>> SaveAwayAsync([FromRoute] Guid accountId, [FromBody] SaveAwayInput input, CancellationToken ct) =>
        ApiResponse<AutoReplySettingsView>.SuccessResponse(await _service.SaveAwayAsync(accountId, input, ct));

    [HttpPut("ai")]
    public async Task<ApiResponse<AutoReplySettingsView>> SaveAiAsync([FromRoute] Guid accountId, [FromBody] SaveAiInput input, CancellationToken ct) =>
        ApiResponse<AutoReplySettingsView>.SuccessResponse(await _service.SaveAiAsync(accountId, input, ct));

    /// <summary>用已儲存的店家資料試問 AI（不會傳給客人，但算一次 AI 回覆）</summary>
    [HttpPost("ai/test")]
    public async Task<ApiResponse<AiTestResult>> TestAiAsync([FromRoute] Guid accountId, [FromBody] AiTestInput input, CancellationToken ct) =>
        ApiResponse<AiTestResult>.SuccessResponse(await _service.TestAiAsync(accountId, input, ct));

    [HttpGet("rules")]
    public async Task<ApiResponse<List<AutoReplyRuleView>>> ListRulesAsync([FromRoute] Guid accountId, CancellationToken ct) =>
        ApiResponse<List<AutoReplyRuleView>>.SuccessResponse(await _service.ListRulesAsync(accountId, ct));

    [HttpPost("rules")]
    public async Task<ApiResponse<AutoReplyRuleView>> CreateRuleAsync([FromRoute] Guid accountId, [FromBody] SaveAutoReplyRuleInput input, CancellationToken ct) =>
        ApiResponse<AutoReplyRuleView>.SuccessResponse(await _service.CreateRuleAsync(accountId, input, ct));

    [HttpPut("rules/{ruleId:guid}")]
    public async Task<ApiResponse<AutoReplyRuleView>> UpdateRuleAsync([FromRoute] Guid accountId, [FromRoute] Guid ruleId,
        [FromBody] SaveAutoReplyRuleInput input, CancellationToken ct) =>
        ApiResponse<AutoReplyRuleView>.SuccessResponse(await _service.UpdateRuleAsync(accountId, ruleId, input, ct));

    [HttpDelete("rules/{ruleId:guid}")]
    public async Task<ApiResponse<ApiEmptyResult>> DeleteRuleAsync([FromRoute] Guid accountId, [FromRoute] Guid ruleId, CancellationToken ct)
    {
        await _service.DeleteRuleAsync(accountId, ruleId, ct);
        return ApiResponse<ApiEmptyResult>.SuccessResponse(new ApiEmptyResult());
    }

    /// <summary>重新排序（由上到下先比對）</summary>
    [HttpPut("rules/order")]
    public async Task<ApiResponse<List<AutoReplyRuleView>>> ReorderAsync([FromRoute] Guid accountId, [FromBody] ReorderRulesInput input, CancellationToken ct) =>
        ApiResponse<List<AutoReplyRuleView>>.SuccessResponse(await _service.ReorderRulesAsync(accountId, input, ct));

    [HttpGet("logs")]
    public async Task<ApiResponse<PagedResult<AutoReplyLogView>>> ListLogsAsync([FromRoute] Guid accountId, [FromQuery] AutoReplyKind? kind,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 30, CancellationToken ct = default) =>
        ApiResponse<PagedResult<AutoReplyLogView>>.SuccessResponse(await _service.ListLogsAsync(accountId, kind, page, pageSize, ct));
}
