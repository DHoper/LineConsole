namespace LineConsole.Application.RichMenus.Interfaces;

/// <summary>圖文選單是不是被其他功能用到（例如分眾圖文選單），用到的不能直接刪</summary>
public interface IRichMenuUsage
{
    /// <summary>有被用到就回傳給使用者看的說明，沒有就回傳 null</summary>
    Task<string?> FindUsageAsync(Guid accountId, string lineRichMenuId, CancellationToken ct = default);
}
