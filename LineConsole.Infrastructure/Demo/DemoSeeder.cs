using LineConsole.Application.Audit;
using LineConsole.Application.Common.Interfaces;
using LineConsole.Application.Common.Models;
using LineConsole.Application.Friends;
using LineConsole.Application.Infrastructure.Interfaces;
using LineConsole.Application.Jobs;
using LineConsole.Application.LineOfficialAccounts;
using LineConsole.Application.LineOfficialAccounts.Interfaces;
using LineConsole.Application.LineOfficialAccounts.Models;
using LineConsole.Application.RichMenus;
using LineConsole.Application.RichMenus.Interfaces;
using LineConsole.Application.RichMenus.Models;
using LineConsole.Application.Tags;
using LineConsole.Application.Webhooks;
using LineConsole.Application.Workspaces;
using LineConsole.Domain.Entities;
using LineConsole.Infrastructure.Data;
using LineConsole.Infrastructure.Demo.FakeLine;
using LineConsole.Infrastructure.Identity;
using LineConsole.Infrastructure.Tags;
using LineConsole.Infrastructure.Workspaces;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LineConsole.Infrastructure.Demo;

/// <summary>
/// 建立展示資料。全部走正式的流程，而不是直接寫資料表：
/// 註冊（AccountManager，同時開工作區）→ 新增官方帳號（OfficialAccountService：向 LINE 驗證 token、設定 Webhook、排匯入好友）
/// → 建立圖文選單（RichMenuService）→ 設預設 → 建立排程（RichMenuScheduleService）
/// → 30 天的好友事件（簽章後送進 Webhook，再由事件處理器更新好友名單）→ 跑匯入好友的背景工作 → 邀請一位員工。
/// 所以每次啟動展示模式，等於把主要流程完整跑一遍。
/// </summary>
public static class DemoSeeder
{
    public static async Task SeedAsync(IServiceProvider services, CancellationToken ct = default)
    {
        await IdentityInitializer.SeedRolesAndAdminAsync(services);

        var registered = await services.GetRequiredService<IAccountManager>().RegisterAsync(new RegisterInput
        {
            Email = DemoData.Email,
            Password = DemoData.Password,
            DisplayName = DemoData.DisplayName,
            WorkspaceName = DemoData.WorkspaceName
        }, ct);

        // 展示帳號大家共用：Email 算驗證過、不會因為有人打錯密碼被鎖住
        var users = services.GetRequiredService<UserManager<ApplicationUser>>();
        var demoUser = await users.FindByIdAsync(registered.UserId) ?? throw new InvalidOperationException("展示帳號建立失敗");
        demoUser.EmailConfirmed = true;
        demoUser.LockoutEnabled = false;
        await users.UpdateAsync(demoUser);

        // 以展示帳號的身分操作（沒有 HTTP 請求，自己組出「目前使用者」相關的服務）
        var me = new SeedUser(registered.UserId);
        var workspace = ActivatorUtilities.CreateInstance<CurrentWorkspace>(services, me);
        var audit = ActivatorUtilities.CreateInstance<AuditLog>(services, me, workspace);
        var accountRepo = services.GetRequiredService<ILineOfficialAccountRepository>();
        var access = new OfficialAccountAccess(me, accountRepo);
        var accounts = ActivatorUtilities.CreateInstance<OfficialAccountService>(services, workspace, (IOfficialAccountAccess)access, (IAuditLog)audit);
        var team = ActivatorUtilities.CreateInstance<WorkspaceService>(services, me, workspace, (IAuditLog)audit);

        var line = services.GetRequiredService<ILineClient>();
        var store = services.GetRequiredService<FakeLineStore>();
        var menuRepo = services.GetRequiredService<IRichMenuRepository>();
        var richMenus = new RichMenuService(line, access, menuRepo);
        var time = services.GetRequiredService<TimeProvider>();
        var schedules = new RichMenuScheduleService(access, menuRepo, services.GetRequiredService<IRichMenuScheduleRepository>(), time);
        var now = time.GetUtcNow();
        var simulator = new DemoWebhookSimulator(accountRepo, services.GetRequiredService<ILineWebhookService>(), services.GetRequiredService<IFriendRepository>(),
            access, time, services.GetRequiredService<DemoWebhookLog>());
        var zone = services.GetRequiredService<ReportingTimeZone>().Zone;
        var tags = ActivatorUtilities.CreateInstance<TagService>(services, (IOfficialAccountAccess)access, (IAuditLog)audit);
        var segments = ActivatorUtilities.CreateInstance<SegmentService>(services, (IOfficialAccountAccess)access, (IAuditLog)audit);
        var segmentMenus = ActivatorUtilities.CreateInstance<SegmentMenuService>(services, (IOfficialAccountAccess)access, (IAuditLog)audit);
        var tagIds = new Dictionary<Guid, Dictionary<string, Guid>>();

        var created = new List<(Guid Id, DemoData.Account Demo)>();
        foreach (var demo in DemoData.Accounts)
        {
            store[demo.AccessToken].IsVerified = demo.Verified;
            var account = await accounts.CreateAsync(new CreateOfficialAccountInput
            {
                ChannelName = demo.ChannelName,
                ChannelId = demo.ChannelId,
                ChannelSecret = demo.ChannelSecret,
                ChannelAccessToken = demo.AccessToken
            }, ct);
            created.Add((account.Id, demo));

            foreach (var menu in demo.Menus)
            {
                await using var image = OpenImage(menu.Image);
                var richMenu = await richMenus.CreateRichMenuWithImageAsync(account.Id, ToDto(menu), image, "image/jpeg", ct);
                if (menu.IsDefault)
                    await richMenus.SetDefaultRichMenuAsync(account.Id, richMenu.RichMenuId, ct);

                if (menu.Schedule is { } s)
                {
                    var start = now.AddMinutes(s.StartAfterMinutes);
                    await schedules.CreateAsync(account.Id, new CreateRichMenuScheduleInput
                    {
                        RichMenuId = richMenu.RichMenuId,
                        StartTime = start,
                        EndTime = start.AddMinutes(s.DurationMinutes)
                    }, ct);
                }
            }

            // 標籤和自動貼標規則要在好友歷史之前建好：歷史訊息裡有關鍵字，處理時就會自動貼上標籤
            if (demo.Tags)
                tagIds[account.Id] = await SeedTagsAsync(tags, account.Id, ct);

            await simulator.SeedHistoryAsync(account.Id, demo.Audience, zone, ct);
        }

        // 收件匣裡的事件馬上處理完（這時背景服務還沒啟動），一打開儀表板就有資料
        var processor = services.GetRequiredService<IWebhookEventProcessor>();
        while (await processor.ProcessPendingAsync(500, ct) > 0)
        {
        }

        // 假 LINE 的好友名單＝目前追蹤中的好友＋幾位「綁定前加好友、之後沒互動」的人；再跑新增帳號時排好的匯入工作
        var db = services.GetRequiredService<ApplicationDbContext>();
        foreach (var (id, demo) in created)
        {
            var following = await db.LineFriends.AsNoTracking()
                .Where(f => f.AccountId == id && f.Status == LineFriendStatus.Following)
                .Select(f => f.LineUserId).ToListAsync(ct);
            var silent = Enumerable.Range(1, demo.SilentFollowers).Select(i => $"U{demo.ChannelId}{i:D22}");
            store[demo.AccessToken].AddFollowers(following.Concat(silent));
        }

        // 手動標籤、點選單貼標、分眾、分眾選單（套用分眾選單是背景工作，跟匯入好友一起在下面跑）
        foreach (var (id, ids) in tagIds)
            await SeedSegmentsAsync(id, ids, tags, segments, segmentMenus, simulator, processor, db, time, ct);

        var runner = services.GetRequiredService<IJobRunner>();
        while (await runner.RunDueAsync(10, ct) > 0)
        {
        }

        await team.InviteAsync(new InviteMemberInput { Email = DemoData.InvitedStaffEmail, Role = WorkspaceRole.Member }, ct);
    }

    private static async Task<Dictionary<string, Guid>> SeedTagsAsync(TagService tags, Guid accountId, CancellationToken ct)
    {
        var ids = new Dictionary<string, Guid>();
        foreach (var (name, color) in DemoData.TagList)
            ids[name] = (await tags.CreateAsync(accountId, new SaveTagInput(name, color), ct)).Id;
        foreach (var (keyword, tag) in DemoData.KeywordRules)
            await tags.CreateRuleAsync(accountId, new SaveTagRuleInput(ids[tag], AutoTagTrigger.Keyword, keyword, KeywordMatch.Contains), ct);
        await tags.CreateRuleAsync(accountId, new SaveTagRuleInput(ids["想邀請朋友"], AutoTagTrigger.Postback, DemoData.InvitePostback), ct);
        return ids;
    }

    private static async Task SeedSegmentsAsync(Guid accountId, Dictionary<string, Guid> tagIds, TagService tags, SegmentService segments,
        SegmentMenuService segmentMenus, DemoWebhookSimulator simulator, IWebhookEventProcessor processor, ApplicationDbContext db, TimeProvider time,
        CancellationToken ct)
    {
        var rng = new Random(7);
        var following = await db.LineFriends.AsNoTracking()
            .Where(f => f.AccountId == accountId && f.Status == LineFriendStatus.Following)
            .OrderBy(f => f.LineUserId).Select(f => new { f.Id, f.LineUserId }).ToListAsync(ct);
        var shuffled = following.OrderBy(_ => rng.Next()).ToList();

        // 店員手動標的常客、VIP
        var regulars = shuffled.Take(DemoData.Regulars).Select(f => f.Id).ToList();
        await tags.ChangeFriendTagsAsync(accountId, new ChangeFriendTagsInput(regulars, [tagIds["常客"]], null), ct);
        await tags.ChangeFriendTagsAsync(accountId, new ChangeFriendTagsInput(regulars.Take(DemoData.Vips).ToList(), [tagIds["VIP"]], null), ct);

        // 幾位好友點了會員選單的「邀請好友」（Postback）→ 規則自動貼「想邀請朋友」
        var now = time.GetUtcNow().UtcDateTime;
        var clicks = shuffled.Skip(DemoData.Regulars).Take(6)
            .Select((f, i) => DemoWebhookSimulator.Event("postback", f.LineUserId, now.AddMinutes(-90 + i * 7), rng, postbackData: DemoData.InvitePostback))
            .ToList();
        await simulator.SendAsync(accountId, clicks, ct);
        while (await processor.ProcessPendingAsync(500, ct) > 0)
        {
        }

        var members = await segments.CreateAsync(accountId, new SaveSegmentInput(DemoData.MemberSegment,
            new SegmentConditions { AnyOf = [tagIds["VIP"], tagIds["常客"]] }), ct);
        await segments.CreateAsync(accountId, new SaveSegmentInput("對優惠有興趣、還不是常客",
            new SegmentConditions { AllOf = [tagIds["對優惠有興趣"]], NoneOf = [tagIds["常客"]] }), ct);
        await segments.CreateAsync(accountId, new SaveSegmentInput("最近 7 天加入", new SegmentConditions { FollowedWithinDays = 7 }), ct);

        var memberMenu = await db.RichMenus.AsNoTracking().FirstAsync(m => m.LineOfficialAccountId == accountId && m.Name == DemoData.MemberMenu, ct);
        await segmentMenus.CreateRuleAsync(accountId, new SaveSegmentMenuRuleInput(members.Id, memberMenu.LineRichMenuId), ct);
    }

    private static RichMenuDTO ToDto(DemoData.Menu m) => new()
    {
        Name = m.Name,
        ChatBarText = m.ChatBarText,
        Selected = m.IsDefault,
        Size = new MenuSize { Width = m.Width, Height = m.Height },
        Areas = m.Areas.Select(a => new MenuArea
        {
            Bounds = new MenuBounds { X = a.X, Y = a.Y, Width = a.Width, Height = a.Height },
            Action = new MenuAction { Type = a.Type, Text = a.Text, Uri = a.Uri, Data = a.Data }
        }).ToList()
    };

    private static Stream OpenImage(string name) =>
        typeof(DemoSeeder).Assembly.GetManifestResourceStream($"LineConsole.Infrastructure.Demo.Images.{name}.jpg")
        ?? throw new InvalidOperationException($"找不到展示圖片 {name}.jpg（內嵌資源）");

    private sealed class SeedUser(string identityUserId) : ICurrentUser
    {
        public string? IdentityUserId { get; } = identityUserId;
    }
}
