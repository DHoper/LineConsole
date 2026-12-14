using LineConsole.Application.Audit;
using LineConsole.Application.AutoReplies;
using LineConsole.Application.Broadcasts;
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
using LineConsole.Infrastructure.AutoReplies;
using LineConsole.Infrastructure.Broadcasts;
using LineConsole.Application.Admin;
using LineConsole.Infrastructure.Admin;
using LineConsole.Infrastructure.Data;
using LineConsole.Infrastructure.Data.EfEntities.Broadcasts;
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

        var registered = await ((AccountManager)services.GetRequiredService<IAccountManager>()).RegisterTrustedAsync(new RegisterInput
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
        // 展示帳號同時是平台管理員，看得到「平台管理」（開店邀請、店家列表）
        await users.AddToRoleAsync(demoUser, RoleNames.Admin);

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
            store[demo.AccessToken].QuotaLimit = demo.Plan == LinePlan.Light ? 200 : 3000;
            store[demo.AccessToken].QuotaUsed = demo.QuotaUsed;
            var account = await accounts.CreateAsync(new CreateOfficialAccountInput
            {
                ChannelName = demo.ChannelName,
                ChannelId = demo.ChannelId,
                ChannelSecret = demo.ChannelSecret,
                ChannelAccessToken = demo.AccessToken
            }, ct);
            created.Add((account.Id, demo));
            await accounts.UpdateSetupAsync(account.Id, new UpdateAccountSetupInput { Plan = demo.Plan, LineAutoReplyOffConfirmed = demo.LineAutoReplyOff }, ct);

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

        // 推播：真的按「立即發送」，由下面的背景工作送到假 LINE，送完再把時間改成幾天前、補上點擊數
        var broadcasts = ActivatorUtilities.CreateInstance<BroadcastService>(services, (IOfficialAccountAccess)access, (IAuditLog)audit);
        var sentBroadcasts = new List<(Guid Id, DemoData.DemoBroadcast Demo)>();
        foreach (var (id, ids) in tagIds)
            sentBroadcasts.AddRange(await SeedBroadcastsAsync(id, ids, broadcasts, db, zone, now, ct));

        var runner = services.GetRequiredService<IJobRunner>();
        while (await runner.RunDueAsync(10, ct) > 0)
        {
        }

        // 推播是背景工作（另一個資料庫連線）送的：先丟掉這裡記住的舊狀態，才讀得到送完的數字
        db.ChangeTracker.Clear();
        var clicks = services.GetRequiredService<IBroadcastPublic>();
        foreach (var (id, demo) in sentBroadcasts)
            await BackdateBroadcastAsync(db, clicks, id, demo, now.UtcDateTime, ct);

        // 自動回覆：設好之後「剛剛」有人加好友、傳訊息，回覆紀錄裡就看得到關鍵字、AI、轉真人的例子
        var autoReplies = ActivatorUtilities.CreateInstance<AutoReplyService>(services, (IOfficialAccountAccess)access, (IAuditLog)audit);
        foreach (var (id, demo) in created)
            await SeedAutoRepliesAsync(id, demo, tagIds.GetValueOrDefault(id), autoReplies, simulator, processor, db, time, ct);
        await services.GetRequiredService<IAiReplyRunner>().RunPendingAsync(DemoData.LiveMessages.Length, ct);

        await team.InviteAsync(new InviteMemberInput { Email = DemoData.InvitedStaffEmail, Role = WorkspaceRole.Member }, ct);
        // 平台管理：一封還沒用掉的開店邀請
        var admin = ActivatorUtilities.CreateInstance<PlatformAdminService>(services, (ICurrentUser)me, (IAuditLog)audit);
        await admin.InviteAsync(new CreatePlatformInvitationInput(DemoData.InvitedTesterEmail, "內部測試：網拍店"), ct);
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

    private static async Task SeedAutoRepliesAsync(Guid accountId, DemoData.Account demo, Dictionary<string, Guid>? tagIds,
        AutoReplyService autoReplies, DemoWebhookSimulator simulator, IWebhookEventProcessor processor, ApplicationDbContext db, TimeProvider time,
        CancellationToken ct)
    {
        static List<MessageItem> Text(string text) => [new MessageItem { Type = MessageKinds.Text, Text = text }];

        if (tagIds is null)
        {
            await autoReplies.SaveWelcomeAsync(accountId, new SaveWelcomeInput(true, Text(DemoData.ShopWelcomeText)), ct);
            return;
        }

        await autoReplies.SaveWelcomeAsync(accountId, new SaveWelcomeInput(true, Text(DemoData.WelcomeText)), ct);
        var hours = new BusinessHours(DemoData.Hours
            .Select(h => new BusinessDay(h.Day, h.Start is not null, h.Start is null ? [] : [new TimeRange(h.Start, h.End!)]))
            .ToList());
        await autoReplies.SaveAwayAsync(accountId, new SaveAwayInput(true, Text(DemoData.AwayText), hours), ct);
        foreach (var rule in DemoData.ReplyRules)
            await autoReplies.CreateRuleAsync(accountId, new SaveAutoReplyRuleInput(rule.Name, [.. rule.Keywords],
                rule.Exact ? KeywordMatch.Exact : KeywordMatch.Contains, Text(rule.Reply), rule.Tag is null ? null : [tagIds[rule.Tag]]), ct);
        await autoReplies.SaveAiAsync(accountId, new SaveAiInput(true, DemoData.AiKnowledge, tagIds[DemoData.HandoffTag]), ct);

        // 「剛剛」一位新朋友加入（歡迎訊息），幾位好友傳訊息（關鍵字、AI 回答、AI 轉真人）
        var rng = new Random(31);
        var now = time.GetUtcNow().UtcDateTime;
        var senders = await db.LineFriends.AsNoTracking()
            .Where(f => f.AccountId == accountId && f.Status == LineFriendStatus.Following)
            .OrderBy(f => f.LineUserId).Select(f => f.LineUserId).Take(40).ToListAsync(ct);
        var events = new List<System.Text.Json.Nodes.JsonObject>
        {
            DemoWebhookSimulator.Event("follow", DemoWebhookSimulator.NewUserId(rng), now.AddSeconds(-20), rng)
        };
        events.AddRange(DemoData.LiveMessages.Select((text, i) =>
            DemoWebhookSimulator.Event("message", senders[(i * 7 + 3) % senders.Count], now.AddSeconds(-15 + i * 3), rng, text: text)));
        await simulator.SendAsync(accountId, events, ct);
        while (await processor.ProcessPendingAsync(500, ct) > 0)
        {
        }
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

    private static async Task<List<(Guid, DemoData.DemoBroadcast)>> SeedBroadcastsAsync(Guid accountId, Dictionary<string, Guid> tagIds,
        BroadcastService broadcasts, ApplicationDbContext db, TimeZoneInfo zone, DateTimeOffset now, CancellationToken ct)
    {
        var segmentIds = await db.Segments.AsNoTracking().Where(s => s.AccountId == accountId).ToDictionaryAsync(s => s.Name, s => s.Id, ct);
        var sent = new List<(Guid, DemoData.DemoBroadcast)>();
        foreach (var demo in DemoData.Broadcasts)
        {
            List<MessageItem> messages = [new MessageItem { Type = MessageKinds.Text, Text = demo.Text }];
            if (demo.WithCard)
                messages.Add(new MessageItem
                {
                    Type = MessageKinds.Buttons, Title = "會員專區", Text = "查看你的集點和優惠券",
                    Buttons = [new MessageButton("打開會員專區", ButtonActions.Uri, demo.Url), new MessageButton("我的優惠券", ButtonActions.Message, "我的優惠券")]
                });
            var segmentId = demo.Segment is null ? (Guid?)null : segmentIds[demo.Segment];
            var draft = await broadcasts.CreateAsync(accountId, new SaveBroadcastInput(demo.Name,
                segmentId is null ? BroadcastAudience.All : BroadcastAudience.Segment, segmentId, messages,
                ClickTagId: demo.ClickTag is null ? null : tagIds[demo.ClickTag]), ct);

            if (demo.SentDaysAgo is not null)
            {
                await broadcasts.ScheduleAsync(accountId, draft.Id, new ScheduleBroadcastInput(null), ct);
                sent.Add((draft.Id, demo));
            }
            else if (demo.ScheduleDaysAhead is { } days)
            {
                // 預約在 N 天後早上 10 點（台灣時間）
                var local = TimeZoneInfo.ConvertTime(now, zone).Date.AddDays(days).AddHours(10);
                var at = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), zone);
                await broadcasts.ScheduleAsync(accountId, draft.Id, new ScheduleBroadcastInput(DateTime.SpecifyKind(at, DateTimeKind.Utc)), ct);
            }
        }
        return sent;
    }

    /// <summary>
    /// 把剛送出的展示推播改成「N 天前送的」，點擊數按比例補上（只有展示資料會這樣做）。
    /// 個人連結的推播：照比例挑收件人，真的去點他們的連結（記下是誰、貼上標籤），三個人裡有一個點兩次。
    /// </summary>
    private static async Task BackdateBroadcastAsync(ApplicationDbContext db, IBroadcastPublic clicks, Guid broadcastId, DemoData.DemoBroadcast demo,
        DateTime now, CancellationToken ct)
    {
        var b = await db.Broadcasts.FirstAsync(x => x.Id == broadcastId, ct);
        if (b.PersonalLinks)
        {
            var users = (await db.BroadcastBatches.AsNoTracking().Where(x => x.BroadcastId == b.Id && x.Status == BroadcastBatchStatus.Sent)
                    .Select(x => x.UserIds).ToListAsync(ct))
                .SelectMany(json => System.Text.Json.JsonSerializer.Deserialize<string[]>(json) ?? []).ToList();
            var friendIds = await db.LineFriends.AsNoTracking().Where(f => f.AccountId == b.AccountId && users.Contains(f.LineUserId))
                .OrderBy(f => f.LineUserId).Select(f => f.Id).ToListAsync(ct);
            var codes = await db.TrackedLinks.AsNoTracking().Where(x => x.BroadcastId == b.Id).Select(x => x.Code).ToListAsync(ct);
            var clickers = friendIds.Take((int)Math.Round(friendIds.Count * demo.ClickRate)).ToList();
            for (var i = 0; i < clickers.Count; i++)
            {
                var token = ClickToken.Create(b.ClickSecret!, clickers[i]);
                foreach (var code in codes)
                    for (var n = 0; n < (i % 3 == 0 ? 2 : 1); n++)
                        await clicks.ClickAsync(code, token, PhoneUserAgent, ct);
            }
            await db.Entry(b).ReloadAsync(ct);
        }
        var sentAt = now.AddDays(-demo.SentDaysAgo!.Value).Date.AddHours(3);   // 台灣時間上午 11 點
        var shift = sentAt - (b.StartedAt ?? now);
        b.CreatedAt = sentAt.AddHours(-20);
        b.UpdatedAt = sentAt;
        b.ScheduledAt = sentAt;
        b.StartedAt = sentAt;
        b.CompletedAt = (b.CompletedAt ?? now) + shift;

        foreach (var batch in await db.BroadcastBatches.Where(x => x.BroadcastId == broadcastId).ToListAsync(ct))
            batch.SentAt = batch.SentAt + shift;

        var links = await db.TrackedLinks.Where(x => x.BroadcastId == broadcastId).ToListAsync(ct);
        foreach (var link in links)
        {
            link.CreatedAt = sentAt;
            if (!b.PersonalLinks)
                link.Clicks = (int)Math.Round(b.SentCount * demo.ClickRate / links.Count);
            link.LastClickedAt = link.Clicks > 0 ? sentAt.AddHours(30) : null;
        }
        var rng = new Random(5);
        foreach (var click in await db.TrackedLinkClicks.Where(x => x.BroadcastId == broadcastId).OrderBy(x => x.FriendId).ToListAsync(ct))
            click.ClickedAt = sentAt.AddMinutes(rng.Next(3, 30 * 60));

        var audit = await db.AuditLogs.Where(a => a.Action == AuditActions.BroadcastScheduled && a.Target == b.Name).ToListAsync(ct);
        foreach (var entry in audit)
            entry.CreatedAt = sentAt;
        await db.SaveChangesAsync(ct);
    }

    private const string PhoneUserAgent = "Mozilla/5.0 (iPhone; CPU iPhone OS 18_0 like Mac OS X) AppleWebKit/605.1.15 Line/14.0.0";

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
