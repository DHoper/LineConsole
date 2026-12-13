using Microsoft.Extensions.Configuration;

namespace LineConsole.Infrastructure;

/// <summary>
/// 執行模式（設定 LineConsole:Mode）。
/// Demo：模擬的 LINE＋展示資料，不需要任何帳號。資料庫預設是 SQLite 記憶體資料庫（每次啟動都還原），
///       有設定連線字串時改用 PostgreSQL（CI 用來驗證 PostgreSQL）。
/// Live：PostgreSQL＋真的 LINE Messaging API，啟動時自動套用 migration。
/// </summary>
public enum AppMode
{
    Demo,
    Live
}

/// <summary>讓其他元件（例如系統資訊 API）知道現在的模式</summary>
public sealed record RuntimeInfo(AppMode Mode);

/// <summary>用哪一種資料庫：有連線字串就是 PostgreSQL，沒有就是 SQLite 記憶體資料庫（只限展示模式）</summary>
public enum DatabaseKind
{
    SqliteMemory,
    Postgres
}

public sealed record DatabaseInfo(DatabaseKind Kind);

public static class AppModeExtensions
{
    /// <summary>沒設定就是 Demo：clone 下來直接跑，不需要先準備資料庫和 LINE 帳號</summary>
    public static AppMode GetAppMode(this IConfiguration configuration) =>
        Enum.TryParse<AppMode>(configuration["LineConsole:Mode"], ignoreCase: true, out var mode) ? mode : AppMode.Demo;
}
