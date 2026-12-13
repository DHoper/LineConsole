using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Npgsql;

namespace LineConsole.Tests;

/// <summary>
/// 整合測試用哪個資料庫。預設是展示模式的 SQLite 記憶體資料庫。
/// 設了環境變數 LINECONSOLE_TEST_POSTGRES（PostgreSQL 連線字串，Database 可以不填）就改用 PostgreSQL：
/// 每個測試主機各自開一個新的資料庫，啟動時套用 migration、放入展示資料，整套整合測試照跑一遍。
/// CI 用這個方式驗證 PostgreSQL 和 migration（正式環境用的就是 PostgreSQL）。
/// </summary>
public static class TestEnvironment
{
    public const string EnvironmentVariable = "LINECONSOLE_TEST_POSTGRES";

    public static bool UsesPostgres => !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(EnvironmentVariable));

    /// <summary>
    /// 測試主機的共用設定：資料庫（見上），以及放寬限流。
    /// 整合測試全部從同一個「IP」送出、一個測試類別裡會註冊登入很多次，照正式的限流數字會被擋；
    /// 要測限流的測試自己再設定較小的數字（後設定的會覆蓋）。
    /// </summary>
    public static IWebHostBuilder UseTestEnvironment(this IWebHostBuilder builder)
    {
        builder.UseSetting("LineConsole:RateLimit:AuthPerMinute", "100000")
            .UseSetting("LineConsole:RateLimit:ApiPerMinute", "100000")
            .UseSetting("LineConsole:RateLimit:LinkPerMinute", "100000");

        var baseConnectionString = Environment.GetEnvironmentVariable(EnvironmentVariable);
        if (string.IsNullOrWhiteSpace(baseConnectionString))
            return builder;

        var csb = new NpgsqlConnectionStringBuilder(baseConnectionString) { Database = $"lc_test_{Guid.NewGuid():N}" };
        return builder.UseSetting("ConnectionStrings:DefaultConnection", csb.ConnectionString);
    }

    /// <summary>
    /// 測試用的 HTTP 客戶端：不保存 Cookie。登入後的 Cookie 會讓之後「沒帶 token」的請求也算登入，
    /// 大部分測試用 Bearer token 明確指定是誰；要測 Cookie 登入的測試自己開會存 Cookie 的客戶端。
    /// </summary>
    public static HttpClient CreateApiClient(this WebApplicationFactory<Program> app) =>
        app.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
}
