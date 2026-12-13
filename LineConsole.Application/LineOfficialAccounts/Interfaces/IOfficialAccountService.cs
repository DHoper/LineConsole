using LineConsole.Application.LineOfficialAccounts.Models;

namespace LineConsole.Application.LineOfficialAccounts.Interfaces;

/// <summary>目前工作區的官方帳號管理</summary>
public interface IOfficialAccountService
{
    /// <summary>目前工作區的官方帳號（成員以上都看得到）</summary>
    Task<List<OfficialAccountSummary>> ListAsync(CancellationToken ct = default);

    /// <summary>
    /// 新增（管理員以上）：先向 LINE 驗證 Access Token（GET /v2/bot/info），驗證過才存，憑證加密存放。
    /// 存好後自動向 LINE 設定 Webhook 網址並測試連線，再排一個背景工作匯入現有好友。
    /// </summary>
    Task<OfficialAccountSummary> CreateAsync(CreateOfficialAccountInput input, CancellationToken ct = default);

    /// <summary>解除綁定（管理員以上）：刪掉本地的帳號、圖文選單紀錄、排程、好友。LINE 上的圖文選單不會被刪</summary>
    Task DeleteAsync(Guid lineOfficialAccountId, CancellationToken ct = default);

    /// <summary>重新設定 Webhook（管理員以上）：例如店家在 LINE 後台改過設定、或第一次設定失敗</summary>
    Task<OfficialAccountSummary> ConfigureWebhookAsync(Guid lineOfficialAccountId, CancellationToken ct = default);

    /// <summary>開始匯入好友（管理員以上）。已經有一個在跑就回傳那一個</summary>
    Task<FollowerImportStatus> StartFollowerImportAsync(Guid lineOfficialAccountId, CancellationToken ct = default);

    /// <summary>最近一次好友匯入的狀態（成員以上）</summary>
    Task<FollowerImportStatus> GetFollowerImportAsync(Guid lineOfficialAccountId, CancellationToken ct = default);
}
