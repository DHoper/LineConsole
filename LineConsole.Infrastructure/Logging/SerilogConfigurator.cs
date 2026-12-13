using Serilog;
using Serilog.Events;
using Serilog.Formatting.Compact;

namespace LineConsole.Infrastructure.Logging;

public static class SerilogConfigurator
{
    /// <param name="jsonToConsole">
    /// 正式環境：只輸出 JSON 到標準輸出（容器的日誌驅動送到 CloudWatch Logs，可以依欄位搜尋），不寫檔案。
    /// 容器重開檔案就不見了，寫檔沒有意義。
    /// </param>
    public static void Configure(LoggerConfiguration configuration, bool jsonToConsole = false)
    {
        if (jsonToConsole)
        {
            configuration
                .MinimumLevel.Information()
                .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
                .MinimumLevel.Override("Microsoft.Hosting.Lifetime", LogEventLevel.Information)
                .MinimumLevel.Override("System", LogEventLevel.Warning)
                .Enrich.FromLogContext()
                .WriteTo.Console(new RenderedCompactJsonFormatter());
            return;
        }

        var formatter = new TimeZoneAwareTextFormatter("yyyy-MM-dd HH:mm:ss", "Asia/Taipei");

        configuration
            .MinimumLevel.Information()
            .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
            .MinimumLevel.Override("Microsoft.Hosting.Lifetime", LogEventLevel.Information)
            .MinimumLevel.Override("System", LogEventLevel.Warning)
            .Enrich.FromLogContext()
            .WriteTo.Console()
            .WriteTo.File(
                formatter: formatter,
                path: "log/info/log-.txt",
                rollingInterval: RollingInterval.Day,
                restrictedToMinimumLevel: LogEventLevel.Information
            )
            .WriteTo.Logger(lc => lc
                .Filter.ByIncludingOnly(logEvent =>
                    logEvent.Properties.TryGetValue("SourceContext", out var source) &&
                    source.ToString().Contains("LineConsole.Infrastructure.ExternalClients.LineClient")
                )
                .WriteTo.File(
                    formatter: formatter,
                    path: "log/errors/lineclient/error-.txt",
                    rollingInterval: RollingInterval.Day,
                    restrictedToMinimumLevel: LogEventLevel.Error
                )
            )
            .WriteTo.Logger(lc => lc
                .Filter.ByIncludingOnly(logEvent =>
                    logEvent.Level == LogEventLevel.Error &&
                    (!logEvent.Properties.TryGetValue("SourceContext", out var _) ||
                     !logEvent.Properties["SourceContext"].ToString()!.Contains("LineConsole.Infrastructure.ExternalClients.LineClient"))
                )
                .WriteTo.File(
                    formatter: formatter,
                    path: "log/errors/system/error-.txt",
                    rollingInterval: RollingInterval.Day,
                    restrictedToMinimumLevel: LogEventLevel.Error
                )
            );
    }
}
