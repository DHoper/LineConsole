using Amazon.S3;
using LineConsole.Application.Audit;
using LineConsole.Application.AutoReplies;
using LineConsole.Application.Broadcasts;
using LineConsole.Application.Common.Interfaces;
using LineConsole.Application.Friends;
using LineConsole.Application.Infrastructure.Interfaces;
using LineConsole.Application.Jobs;
using LineConsole.Application.LineOfficialAccounts.Interfaces;
using LineConsole.Application.RichMenus.Interfaces;
using LineConsole.Application.Tags;
using LineConsole.Application.UserProfiles.Interfaces;
using LineConsole.Application.Webhooks;
using LineConsole.Application.Workspaces;
using LineConsole.Infrastructure.AutoReplies;
using LineConsole.Infrastructure.AutoReplies.Ai;
using LineConsole.Infrastructure.Broadcasts;
using LineConsole.Application.Admin;
using LineConsole.Infrastructure.Admin;
using LineConsole.Infrastructure.Data;
using LineConsole.Infrastructure.Data.Repositories;
using LineConsole.Infrastructure.Demo;
using LineConsole.Infrastructure.Demo.FakeLine;
using LineConsole.Infrastructure.Email;
using LineConsole.Infrastructure.ExternalClients;
using LineConsole.Infrastructure.Http;
using LineConsole.Infrastructure.Identity;
using LineConsole.Infrastructure.Jobs;
using LineConsole.Infrastructure.Media;
using LineConsole.Infrastructure.Scheduling;
using LineConsole.Infrastructure.Security;
using LineConsole.Infrastructure.Tags;
using LineConsole.Infrastructure.Webhooks;
using LineConsole.Infrastructure.Workspaces;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace LineConsole.Infrastructure;

/// <summary>
/// 基礎設施層的服務註冊。展示／正式模式的差別都集中在這裡：
/// 只換掉「資料庫」和「LINE 客戶端」兩個實作，應用層和 API 完全一樣。
/// </summary>
public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration, AppMode mode)
    {
        services.AddSingleton(new RuntimeInfo(mode));
        services.AddSingleton(TimeProvider.System);
        // 儀表板「今天」「每日」用哪個時區算（預設台北）
        services.AddSingleton(new ReportingTimeZone(TimeZoneInfo.FindSystemTimeZoneById(configuration["LineConsole:TimeZone"] ?? "Asia/Taipei")));

        // 資料庫：有連線字串就用 PostgreSQL，沒有就用 SQLite 記憶體資料庫（只有展示模式允許）。
        // 展示模式也可以接 PostgreSQL：CI 用這個方式，拿展示資料和整套整合測試驗證 PostgreSQL 與 migration。
        var connectionString = configuration.GetConnectionString("DefaultConnection");
        var database = string.IsNullOrWhiteSpace(connectionString) ? DatabaseKind.SqliteMemory : DatabaseKind.Postgres;
        if (mode == AppMode.Live && database != DatabaseKind.Postgres)
            throw new InvalidOperationException("Live 模式需要 ConnectionStrings:DefaultConnection（PostgreSQL）。");
        services.AddSingleton(new DatabaseInfo(database));

        if (database == DatabaseKind.Postgres)
        {
            // 連線短暫中斷（資料庫重開、維護切換）時自動重試
            services.AddDbContext<ApplicationDbContext>(o =>
                o.UseNpgsql(connectionString, npgsql => npgsql.EnableRetryOnFailure()));
        }
        else
        {
            var demoDb = new DemoDatabase();
            services.AddSingleton(demoDb);
            services.AddDbContext<ApplicationDbContext>(o => o.UseSqlite(demoDb.ConnectionString));
        }

        if (mode == AppMode.Demo)
        {
            services.AddSingleton<FakeLineStore>();
            services.AddScoped<ILineClient, FakeLineClient>();
            services.AddSingleton<DemoWebhookLog>();
            services.AddScoped<DemoWebhookSimulator>();
        }
        else
        {
            services.AddHttpClient();
            services.AddScoped<IExternalHttpClient, ExternalHttpClient>();
            services.AddScoped<ILineClient, LineClient>();
        }

        // 健康檢查：/readyz 會確認連得到資料庫（給反向代理、監控用）
        services.AddHealthChecks().AddDbContextCheck<ApplicationDbContext>("database", tags: ["ready"]);

        // 身分驗證（ASP.NET Identity，資料存在同一個資料庫）
        // 密碼至少 8 碼、要有數字；錯 5 次鎖 15 分鐘
        services.AddIdentityCore<ApplicationUser>(options =>
            {
                options.Password.RequireNonAlphanumeric = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireLowercase = false;
                options.Password.RequireDigit = true;
                options.Password.RequiredLength = 8;
                options.User.RequireUniqueEmail = true;
                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            })
            .AddRoles<IdentityRole>()
            .AddEntityFrameworkStores<ApplicationDbContext>()
            .AddSignInManager()
            .AddDefaultTokenProviders()
            .AddErrorDescriber<ChineseIdentityErrorDescriber>();
        // 驗證信、重設密碼連結 24 小時內有效
        services.Configure<DataProtectionTokenProviderOptions>(o => o.TokenLifespan = TimeSpan.FromHours(24));

        services.AddMemoryCache();
        services.AddSingleton<SecurityStampCache>();
        // 註冊：正式環境預設只開放受邀者（內部測試期間）；展示、開發預設開放
        services.AddSingleton(new RegistrationOptions(configuration.GetValue("LineConsole:Registration:InviteOnly", mode == AppMode.Live)));
        services.AddSingleton(new AuthOptions(configuration.GetValue("LineConsole:Auth:RequireConfirmedEmail", mode == AppMode.Live)));

        // 寄信：正式模式用 AWS SES；其他模式（或設定 LineConsole:Email:Provider=outbox）存在記憶體，展示模式畫面上看得到
        services.AddSingleton<IPublicUrl>(new PublicUrl(configuration, simulatedLine: mode == AppMode.Demo));
        services.AddSingleton<DevEmailOutbox>();
        var emailProvider = configuration["LineConsole:Email:Provider"] ?? (mode == AppMode.Live ? "ses" : "outbox");
        if (string.Equals(emailProvider, "ses", StringComparison.OrdinalIgnoreCase))
            services.AddSingleton<IEmailSender, SesEmailSender>();
        else
            services.AddSingleton<IEmailSender, OutboxEmailSender>();

        // 工作區、團隊、操作紀錄
        services.AddScoped<ICurrentWorkspace, CurrentWorkspace>();
        services.AddScoped<WorkspaceService>();
        services.AddScoped<IWorkspaceService>(sp => sp.GetRequiredService<WorkspaceService>());
        services.AddScoped<IWorkspaceProvisioning>(sp => sp.GetRequiredService<WorkspaceService>());
        services.AddScoped<IAuditLog, AuditLog>();

        // 標籤、分眾、分眾圖文選單
        services.AddScoped<ITagService, TagService>();
        services.AddScoped<ISegmentService, SegmentService>();
        services.AddScoped<ISegmentMenuService, SegmentMenuService>();
        services.AddScoped<ISegmentMenuSync, SegmentMenuSync>();
        services.AddScoped<IAutoTagger, AutoTagger>();
        services.AddScoped<IRichMenuUsage, RichMenuUsage>();
        services.AddScoped<IJobHandler, SegmentMenuSyncJob>();

        // 推播
        // 推播圖片：有設 S3 bucket（正式環境，從 SSM 讀）就放 S3，CloudFront /media/* 直接給；不然存在資料庫
        var mediaBucket = configuration["LineConsole:Media:Bucket"];
        if (!string.IsNullOrWhiteSpace(mediaBucket))
        {
            services.AddSingleton<IAmazonS3>(_ => new AmazonS3Client());
            services.AddSingleton<IMediaStore>(sp => new S3MediaStore(sp.GetRequiredService<IAmazonS3>(), mediaBucket,
                sp.GetRequiredService<ILogger<S3MediaStore>>()));
        }
        else
        {
            // 在 CloudFront 後面（正式環境）時 /media/* 是從 S3 給的：圖片存在資料庫的話，LINE 和瀏覽器都會抓不到
            if (mode == AppMode.Live && !string.IsNullOrWhiteSpace(configuration["LineConsole:Edge:OriginSecret"]))
                throw new InvalidOperationException(
                    "正式環境（有設 LineConsole:Edge:OriginSecret）需要 LineConsole:Media:Bucket：CloudFront 的 /media/* 會去 S3 找推播圖片。");
            services.AddScoped<IMediaStore, DatabaseMediaStore>();
        }
        services.AddScoped<IBroadcastService, BroadcastService>();
        services.AddScoped<IBroadcastPublic, BroadcastPublic>();
        services.AddScoped<IJobHandler, BroadcastSendJob>();

        // 自動回覆：歡迎訊息、關鍵字、營業時間外、AI 客服
        // AI：展示模式用假的（不連網、不花錢）；正式環境用 LineConsole:Ai:Provider 選的那一家（預設 DeepSeek，可換 Claude），
        // 那一家的金鑰（SSM LineConsole/Ai/DeepSeek/ApiKey 或 LineConsole/Ai/Claude/ApiKey）沒設就不能開
        services.AddAiResponder(mode == AppMode.Demo, AiOptions.From(configuration));
        services.AddScoped<AiQuota>();
        services.AddScoped<LineReplySender>();
        services.AddScoped<IAutoReplyService, AutoReplyService>();
        services.AddScoped<IAutoReplier, AutoReplier>();
        services.AddSingleton<AiReplySignal>();
        services.AddScoped<AiReplyRunner>();
        services.AddScoped<IAiReplyRunner>(sp => sp.GetRequiredService<AiReplyRunner>());
        services.AddScoped<AiReplyProcessor>();
        services.AddHostedService<AiReplyWorker>();

        // 背景工作佇列（存在資料庫）
        services.AddSingleton<JobSignal>();
        services.AddScoped<IJobQueue, JobQueue>();
        services.AddScoped<IJobRunner, JobRunner>();
        services.AddHostedService<JobWorker>();

        // 加密官方帳號憑證用的金鑰存在資料庫：容器重開、換機器都還解得開
        services.AddDataProtection()
            .SetApplicationName("LineConsole")
            .PersistKeysToDbContext<ApplicationDbContext>();
        services.AddSingleton<CredentialProtector>();

        services.AddScoped<IAccountManager, AccountManager>();
        services.AddScoped<IPlatformAdminService, PlatformAdminService>();
        services.AddScoped<ITokenGenerator, JwtTokenGenerator>();
        services.AddScoped<IPasswordHasher, PasswordHasherAdapter>();

        // 資料存取
        services.AddScoped<ILineOfficialAccountRepository, LineOfficialAccountRepository>();
        services.AddScoped<IRichMenuRepository, RichMenuRepository>();
        services.AddScoped<IUserProfileRepository, UserProfileRepository>();
        services.AddScoped<IRichMenuScheduleRepository, RichMenuScheduleRepository>();
        services.AddScoped<IFriendRepository, FriendRepository>();
        services.AddScoped<IWebhookInboxRepository, WebhookInboxRepository>();

        // 背景服務：定時處理到期的圖文選單排程
        services.AddHostedService<RichMenuScheduleWorker>();

        // Webhook 收件匣：收到就先存、馬上回 200，背景服務再慢慢處理
        services.AddSingleton<WebhookInboxNotifier>();
        services.AddSingleton<IWebhookInboxNotifier>(sp => sp.GetRequiredService<WebhookInboxNotifier>());
        if (configuration.GetValue("LineConsole:Webhook:WorkerEnabled", true))
            services.AddHostedService<WebhookInboxWorker>();

        return services;
    }

    /// <summary>
    /// 啟動時準備資料庫。PostgreSQL 套用 migration，SQLite 記憶體資料庫直接建表；展示模式再放入展示資料，正式模式建立角色。
    /// </summary>
    public static async Task InitializeDatabaseAsync(this IServiceProvider services, CancellationToken ct = default)
    {
        using var scope = services.CreateScope();
        var provider = scope.ServiceProvider;
        var db = provider.GetRequiredService<ApplicationDbContext>();

        // PostgreSQL 一律套用 migration（展示模式接 PostgreSQL 時也是，順便驗證 migration）；
        // SQLite 記憶體資料庫只在展示模式使用，直接照模型建表
        if (provider.GetRequiredService<DatabaseInfo>().Kind == DatabaseKind.Postgres)
            await db.Database.MigrateAsync(ct);
        else
            await db.Database.EnsureCreatedAsync(ct);

        if (provider.GetRequiredService<RuntimeInfo>().Mode == AppMode.Demo)
            await DemoSeeder.SeedAsync(provider, ct);
        else
            await IdentityInitializer.SeedRolesAndAdminAsync(provider);
    }
}
