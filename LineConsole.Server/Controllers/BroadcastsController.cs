using LineConsole.Application.Broadcasts;
using LineConsole.Application.Friends;
using LineConsole.Server.Models.Api;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LineConsole.Server.Controllers;

/// <summary>推播：草稿、預約、立即發送、取消、測試發送、發送紀錄、剩餘則數、上傳圖片</summary>
[ApiController]
[Route("api/accounts/{accountId:guid}")]
public class BroadcastsController : ControllerBase
{
    private readonly IBroadcastService _broadcasts;

    public BroadcastsController(IBroadcastService broadcasts)
    {
        _broadcasts = broadcasts;
    }

    [HttpGet("broadcasts")]
    public async Task<ApiResponse<PagedResult<BroadcastView>>> ListAsync([FromRoute] Guid accountId, [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20, CancellationToken ct = default) =>
        ApiResponse<PagedResult<BroadcastView>>.SuccessResponse(await _broadcasts.ListAsync(accountId, page, pageSize, ct));

    [HttpGet("broadcasts/{broadcastId:guid}")]
    public async Task<ApiResponse<BroadcastDetail>> GetAsync([FromRoute] Guid accountId, [FromRoute] Guid broadcastId, CancellationToken ct) =>
        ApiResponse<BroadcastDetail>.SuccessResponse(await _broadcasts.GetAsync(accountId, broadcastId, ct));

    [HttpPost("broadcasts")]
    public async Task<ApiResponse<BroadcastView>> CreateAsync([FromRoute] Guid accountId, [FromBody] SaveBroadcastInput input, CancellationToken ct) =>
        ApiResponse<BroadcastView>.SuccessResponse(await _broadcasts.CreateAsync(accountId, input, ct));

    [HttpPut("broadcasts/{broadcastId:guid}")]
    public async Task<ApiResponse<BroadcastView>> UpdateAsync([FromRoute] Guid accountId, [FromRoute] Guid broadcastId,
        [FromBody] SaveBroadcastInput input, CancellationToken ct) =>
        ApiResponse<BroadcastView>.SuccessResponse(await _broadcasts.UpdateAsync(accountId, broadcastId, input, ct));

    [HttpDelete("broadcasts/{broadcastId:guid}")]
    public async Task<ApiResponse<ApiEmptyResult>> DeleteAsync([FromRoute] Guid accountId, [FromRoute] Guid broadcastId, CancellationToken ct)
    {
        await _broadcasts.DeleteAsync(accountId, broadcastId, ct);
        return ApiResponse<ApiEmptyResult>.SuccessResponse(new ApiEmptyResult());
    }

    [HttpPost("broadcasts/{broadcastId:guid}/duplicate")]
    public async Task<ApiResponse<BroadcastView>> DuplicateAsync([FromRoute] Guid accountId, [FromRoute] Guid broadcastId, CancellationToken ct) =>
        ApiResponse<BroadcastView>.SuccessResponse(await _broadcasts.DuplicateAsync(accountId, broadcastId, ct));

    /// <summary>立即發送（scheduledAt 不填）或預約</summary>
    [HttpPost("broadcasts/{broadcastId:guid}/schedule")]
    public async Task<ApiResponse<BroadcastView>> ScheduleAsync([FromRoute] Guid accountId, [FromRoute] Guid broadcastId,
        [FromBody] ScheduleBroadcastInput input, CancellationToken ct) =>
        ApiResponse<BroadcastView>.SuccessResponse(await _broadcasts.ScheduleAsync(accountId, broadcastId, input, ct));

    [HttpPost("broadcasts/{broadcastId:guid}/cancel")]
    public async Task<ApiResponse<BroadcastView>> CancelAsync([FromRoute] Guid accountId, [FromRoute] Guid broadcastId, CancellationToken ct) =>
        ApiResponse<BroadcastView>.SuccessResponse(await _broadcasts.CancelAsync(accountId, broadcastId, ct));

    /// <summary>大約會發給幾位</summary>
    [HttpPost("broadcasts/estimate")]
    public async Task<ApiResponse<AudienceEstimate>> EstimateAsync([FromRoute] Guid accountId, [FromBody] EstimateAudienceInput input, CancellationToken ct) =>
        ApiResponse<AudienceEstimate>.SuccessResponse(await _broadcasts.EstimateAsync(accountId, input, ct));

    /// <summary>官方帳號本月的 LINE 訊息則數</summary>
    [HttpGet("broadcasts/quota")]
    public async Task<ApiResponse<MessageQuotaView>> QuotaAsync([FromRoute] Guid accountId, CancellationToken ct) =>
        ApiResponse<MessageQuotaView>.SuccessResponse(await _broadcasts.QuotaAsync(accountId, ct));

    [HttpPost("broadcasts/test")]
    public async Task<ApiResponse<TestSendResult>> TestAsync([FromRoute] Guid accountId, [FromBody] TestSendInput input, CancellationToken ct) =>
        ApiResponse<TestSendResult>.SuccessResponse(await _broadcasts.TestSendAsync(accountId, input, ct));

    /// <summary>上傳推播用的圖片（JPG、PNG，1 MB 以內；網頁會先縮小再上傳）</summary>
    [HttpPost("message-images")]
    [RequestSizeLimit(2 * 1024 * 1024)]
    public async Task<ApiResponse<MessageImageView>> UploadImageAsync([FromRoute] Guid accountId, IFormFile file, CancellationToken ct)
    {
        await using var stream = file.OpenReadStream();
        return ApiResponse<MessageImageView>.SuccessResponse(await _broadcasts.UploadImageAsync(accountId, stream, ct));
    }
}

/// <summary>
/// 不用登入：LINE 來抓推播圖片、好友點推播裡的連結。
/// 放在 /api 外面：不吃 API 的限流（LINE 從同一批 IP 來抓），也不會被當成前端頁面。
/// </summary>
[ApiController]
[AllowAnonymous]
public class BroadcastPublicController : ControllerBase
{
    private readonly IBroadcastPublic _public;

    public BroadcastPublicController(IBroadcastPublic @public)
    {
        _public = @public;
    }

    [HttpGet("media/{imageId:guid}")]
    public async Task<IActionResult> ImageAsync([FromRoute] Guid imageId, CancellationToken ct)
    {
        var image = await _public.GetImageAsync(imageId, ct);
        if (image is null)
            return NotFound();
        // 圖片上傳後不會再改：讓 CloudFront、LINE、瀏覽器都快取
        Response.Headers.CacheControl = "public, max-age=31536000, immutable";
        return File(image.Value.Data, image.Value.ContentType);
    }

    /// <summary>追蹤連結；個人連結多一段 token（知道是誰點的）</summary>
    [HttpGet("r/{code}")]
    [HttpGet("r/{code}/{token}")]
    public async Task<IActionResult> RedirectAsync([FromRoute] string code, [FromRoute] string? token, CancellationToken ct)
    {
        var url = await _public.ClickAsync(code, token, Request.Headers.UserAgent.ToString(), ct);
        if (url is null)
            return new ContentResult { StatusCode = StatusCodes.Status404NotFound, Content = "找不到這個連結，可能已經失效。", ContentType = "text/plain; charset=utf-8" };
        Response.Headers.CacheControl = "no-store";   // 每次點都要回到這裡才算得到
        return Redirect(url);
    }
}
