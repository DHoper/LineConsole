using LineConsole.Application.Tags;
using LineConsole.Server.Models.Api;
using Microsoft.AspNetCore.Mvc;

namespace LineConsole.Server.Controllers;

/// <summary>好友標籤：標籤本身、幫好友貼／撕標籤、自動貼標規則、CSV 匯入匯出</summary>
[ApiController]
[Route("api/accounts/{accountId:guid}")]
public class TagsController : ControllerBase
{
    private readonly ITagService _tags;

    public TagsController(ITagService tags)
    {
        _tags = tags;
    }

    [HttpGet("tags")]
    public async Task<ApiResponse<List<TagView>>> ListAsync([FromRoute] Guid accountId, CancellationToken ct) =>
        ApiResponse<List<TagView>>.SuccessResponse(await _tags.ListAsync(accountId, ct));

    [HttpPost("tags")]
    public async Task<ApiResponse<TagView>> CreateAsync([FromRoute] Guid accountId, [FromBody] SaveTagInput input, CancellationToken ct) =>
        ApiResponse<TagView>.SuccessResponse(await _tags.CreateAsync(accountId, input, ct));

    [HttpPut("tags/{tagId:guid}")]
    public async Task<ApiResponse<TagView>> UpdateAsync([FromRoute] Guid accountId, [FromRoute] Guid tagId, [FromBody] SaveTagInput input, CancellationToken ct) =>
        ApiResponse<TagView>.SuccessResponse(await _tags.UpdateAsync(accountId, tagId, input, ct));

    [HttpDelete("tags/{tagId:guid}")]
    public async Task<ApiResponse<ApiEmptyResult>> DeleteAsync([FromRoute] Guid accountId, [FromRoute] Guid tagId, CancellationToken ct)
    {
        await _tags.DeleteAsync(accountId, tagId, ct);
        return ApiResponse<ApiEmptyResult>.SuccessResponse(new ApiEmptyResult());
    }

    /// <summary>幫勾選的好友貼上／移除標籤</summary>
    [HttpPost("friends/tags")]
    public async Task<ApiResponse<ChangeFriendTagsResult>> ChangeFriendTagsAsync([FromRoute] Guid accountId, [FromBody] ChangeFriendTagsInput input,
        CancellationToken ct) =>
        ApiResponse<ChangeFriendTagsResult>.SuccessResponse(await _tags.ChangeFriendTagsAsync(accountId, input, ct));

    /// <summary>上傳 CSV 幫好友貼標籤（欄位：LINE userId、標籤；多個標籤用分號隔開）</summary>
    [HttpPost("friends/tags/import")]
    [RequestSizeLimit(6 * 1024 * 1024)]   // CSV 最多 5 MB，多留一點給表單欄位
    public async Task<ApiResponse<TagImportResult>> ImportAsync([FromRoute] Guid accountId, IFormFile file, CancellationToken ct)
    {
        await using var stream = file.OpenReadStream();
        return ApiResponse<TagImportResult>.SuccessResponse(await _tags.ImportCsvAsync(accountId, stream, ct));
    }

    /// <summary>下載好友名單＋標籤（CSV，Excel 打得開）</summary>
    [HttpGet("friends/export")]
    public async Task<IActionResult> ExportAsync([FromRoute] Guid accountId, CancellationToken ct)
    {
        var file = await _tags.ExportCsvAsync(accountId, ct);
        return File(file.Content, "text/csv; charset=utf-8", file.FileName);
    }

    [HttpGet("tag-rules")]
    public async Task<ApiResponse<List<TagRuleView>>> ListRulesAsync([FromRoute] Guid accountId, CancellationToken ct) =>
        ApiResponse<List<TagRuleView>>.SuccessResponse(await _tags.ListRulesAsync(accountId, ct));

    [HttpPost("tag-rules")]
    public async Task<ApiResponse<TagRuleView>> CreateRuleAsync([FromRoute] Guid accountId, [FromBody] SaveTagRuleInput input, CancellationToken ct) =>
        ApiResponse<TagRuleView>.SuccessResponse(await _tags.CreateRuleAsync(accountId, input, ct));

    [HttpPut("tag-rules/{ruleId:guid}")]
    public async Task<ApiResponse<TagRuleView>> UpdateRuleAsync([FromRoute] Guid accountId, [FromRoute] Guid ruleId, [FromBody] SaveTagRuleInput input,
        CancellationToken ct) =>
        ApiResponse<TagRuleView>.SuccessResponse(await _tags.UpdateRuleAsync(accountId, ruleId, input, ct));

    [HttpDelete("tag-rules/{ruleId:guid}")]
    public async Task<ApiResponse<ApiEmptyResult>> DeleteRuleAsync([FromRoute] Guid accountId, [FromRoute] Guid ruleId, CancellationToken ct)
    {
        await _tags.DeleteRuleAsync(accountId, ruleId, ct);
        return ApiResponse<ApiEmptyResult>.SuccessResponse(new ApiEmptyResult());
    }

    /// <summary>圖文選單上設成 Postback 的區塊（建立「點選單貼標」規則時選）</summary>
    [HttpGet("tag-rules/postback-options")]
    public async Task<ApiResponse<List<PostbackOption>>> PostbackOptionsAsync([FromRoute] Guid accountId, CancellationToken ct) =>
        ApiResponse<List<PostbackOption>>.SuccessResponse(await _tags.ListPostbackOptionsAsync(accountId, ct));
}
