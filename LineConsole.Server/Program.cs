using System.Text.Json.Serialization;
using LineConsole.Application;
using LineConsole.Application.Common.Interfaces;
using LineConsole.Infrastructure;
using LineConsole.Infrastructure.Identity;
using LineConsole.Infrastructure.Logging;
using LineConsole.Server.Middlewares;
using LineConsole.Server.Models.Api;
using LineConsole.Server.Security;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.IdentityModel.Tokens;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

// 正式環境的機密（資料庫連線、JWT 金鑰、CloudFront 驗證標頭…）放在 AWS SSM Parameter Store，不寫進檔案或映像檔。
// 設定 LineConsole__Ssm__Path（例如 /protogonos/lineconsole/prod）就從那裡讀：
// 參數名稱用 / 分層，例如 /protogonos/lineconsole/prod/Jwt/Key 對應設定 Jwt:Key。
var ssmPath = builder.Configuration["LineConsole:Ssm:Path"];
if (!string.IsNullOrWhiteSpace(ssmPath))
    builder.Configuration.AddSystemsManager(ssmPath);

// 執行模式：Demo（預設：模擬 LINE＋展示資料，資料庫預設 SQLite 記憶體）或 Live（PostgreSQL＋真的 LINE）
var mode = builder.Configuration.GetAppMode();

// 正式模式的日誌一律輸出成 JSON 到標準輸出，由容器送到 CloudWatch Logs；展示、開發模式維持好讀的文字和檔案
builder.Host.UseSerilog((context, services, configuration) =>
    SerilogConfigurator.Configure(configuration, jsonToConsole: mode == AppMode.Live));

#region 服務
// 列舉（角色、狀態）在 JSON 裡用文字表示，例如 "Admin"，前端好讀
builder.Services.AddControllers()
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration, mode);

builder.Services.AddLineConsoleRateLimiting(builder.Configuration);

// 目前的使用者（從 JWT 取，給應用層做存取控制）
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();

// JWT：簽發和驗證共用同一份設定。金鑰從環境變數 Jwt__Key 或 user-secrets 讀（不放 appsettings.json）；
// 展示模式、開發環境沒設時自動產生暫時金鑰
var jwtSettings = JwtSettings.FromConfiguration(
    builder.Configuration, allowEphemeral: builder.Environment.IsDevelopment() || mode == AppMode.Demo);
builder.Services.AddSingleton(jwtSettings);

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtSettings.Issuer,
            ValidateAudience = true,
            ValidAudience = jwtSettings.Audience,
            ValidateLifetime = true,
            ClockSkew = TimeSpan.Zero,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(jwtSettings.Key)
        };
        // 瀏覽器用 httpOnly Cookie（見 SessionCookie）；每個請求比對安全戳記，改密碼後舊的登入立刻失效
        options.Events = SessionCookie.Events();
    });

// 預設所有 API 都要登入；不用登入的（登入、註冊、系統資訊、前端頁面）個別標 AllowAnonymous
builder.Services.AddAuthorization(options =>
{
    options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
});
#endregion

var app = builder.Build();

app.Logger.LogInformation("LineConsole 以 {Mode} 模式啟動", mode);
if (jwtSettings.IsEphemeral)
    app.Logger.LogWarning("沒有設定 Jwt:Key，先用暫時金鑰：重開程式後要重新登入。");

await app.Services.InitializeDatabaseAsync();

#region 中介層
// 只接受 CloudFront 轉來的請求、取得訪客真實 IP（見 EdgeProxyMiddleware）。要放最前面，後面的日誌、限流才拿得到真實 IP
var originSecret = app.Configuration["LineConsole:Edge:OriginSecret"];
if (!string.IsNullOrWhiteSpace(originSecret))
    app.UseMiddleware<EdgeProxyMiddleware>(originSecret);
else if (mode == AppMode.Live)
    app.Logger.LogWarning("沒有設定 LineConsole:Edge:OriginSecret：不檢查請求是否來自 CloudFront。正式環境請設定。");

app.UseMiddleware<SecurityHeadersMiddleware>();
app.UseSerilogRequestLogging();

// HTTPS 在 CloudFront、Caddy 處理，這裡不再轉址；正式模式告訴瀏覽器以後一律用 HTTPS
if (mode == AppMode.Live)
    app.UseHsts();

// 前端（Vite 建置到 wwwroot）
app.UseDefaultFiles();
app.UseStaticFiles();

if (app.Environment.IsDevelopment() || mode == AppMode.Demo)
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseRouting();
app.UseRateLimiter();

app.UseMiddleware<ApiExceptionMiddleware>();
app.UseMiddleware<CsrfProtectionMiddleware>();
app.UseAuthentication();
app.UseMiddleware<SessionRefreshMiddleware>();
app.UseAuthorization();

app.MapControllers();

// 健康檢查：/healthz 只代表程式活著；/readyz 還會確認連得到資料庫（反向代理、監控、部署後檢查用）
app.MapHealthChecks("/healthz", new HealthCheckOptions { Predicate = _ => false }).AllowAnonymous().DisableRateLimiting();
app.MapHealthChecks("/readyz", new HealthCheckOptions { Predicate = c => c.Tags.Contains("ready") }).AllowAnonymous().DisableRateLimiting();

// 沒有對應的 /api 路徑回 404 JSON，不要回前端頁面
app.MapFallback("/api/{**path}", () =>
        Results.Json(ApiResponse<ApiEmptyResult>.FailResponse("NOT_FOUND", "找不到這個 API"), statusCode: StatusCodes.Status404NotFound))
    .AllowAnonymous();

// 其他路徑都交給前端路由（React Router）
app.MapFallbackToFile("index.html").AllowAnonymous();
#endregion

app.Run();

/// <summary>給整合測試（WebApplicationFactory）用</summary>
public partial class Program;
