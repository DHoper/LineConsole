using LineConsole.Domain.Entities;
namespace LineConsole.Infrastructure.Demo;

/// <summary>
/// 展示模式的初始資料。帳密會顯示在登入頁和 README：這是公開的展示帳號，資料都是假的。
/// 圖文選單的圖片在 Demo/Images（內嵌資源），點擊區塊跟圖上的分格一致。
/// </summary>
public static class DemoData
{
    public const string Email = "demo@lineconsole.dev";
    public const string Password = "Demo1234";
    public const string DisplayName = "展示帳號";

    public sealed record Area(int X, int Y, int Width, int Height, string Type, string? Text = null, string? Uri = null, string? Data = null);

    /// <summary>排程：啟動後幾分鐘開始、持續幾分鐘</summary>
    public sealed record Schedule(int StartAfterMinutes, int DurationMinutes);

    public sealed record Menu(string Image, string Name, string ChatBarText, int Width, int Height, bool IsDefault, Area[] Areas, Schedule? Schedule = null);

    /// <summary>
    /// 好友的模擬參數：視窗開始前已經有多少好友、每天加入幾人（平日／週末）、每天封鎖的比例、哪一天辦活動（加入暴增）。
    /// Seed 固定，所以每次啟動的數字都一樣（截圖、展示腳本才對得上）。
    /// </summary>
    public sealed record Audience(int ExistingFriends, int WeekdayFollows, int WeekendFollows, double DailyChurn, int CampaignDaysAgo, int Seed);

    /// <param name="SilentFollowers">綁定前就加好友、之後都沒互動的人：只有「匯入好友」才找得到（展示匯入功能）</param>
    /// <param name="Verified">認證帳號才能用好友名單 API；未認證的帳號匯入會失敗（展示失敗時的說明）</param>
    /// <param name="Tags">展示標籤、自動貼標規則、分眾、分眾選單（只有咖啡館有）</param>
    /// <param name="Plan">LINE 訊息方案：咖啡館中用量（3,000 則）、選物店輕用量（200 則，展示「則數快用完」「功能被鎖」的提醒）</param>
    /// <param name="QuotaUsed">本月已經用掉的則數（展示用）</param>
    /// <param name="LineAutoReplyOff">店家確認過已關掉 LINE 自己的自動回應（選物店沒有，展示提醒）</param>
    public sealed record Account(string ChannelName, string ChannelId, string AccessToken, string ChannelSecret, Menu[] Menus, Audience Audience,
        int SilentFollowers = 0, bool Verified = true, bool Tags = false,
        LinePlan Plan = LinePlan.Standard, int QuotaUsed = 0, bool LineAutoReplyOff = true);

    /// <summary>展示標籤：名稱、顏色</summary>
    public static readonly (string Name, string Color)[] TagList =
    [
        ("常客", "green"), ("VIP", "amber"), ("對優惠有興趣", "red"), ("想訂位", "blue"), ("集點卡", "teal"), ("想邀請朋友", "purple"),
        (HandoffTag, "orange"),
    ];

    /// <summary>AI 客服答不了、客人要找真人時自動貼的標籤</summary>
    public const string HandoffTag = "需要真人回覆";

    /// <summary>自動貼標：關鍵字（訊息裡有這個字）→ 標籤。展示的好友訊息裡就有這些字，啟動後就會看到自動貼好的標籤</summary>
    public static readonly (string Keyword, string Tag)[] KeywordRules = [("優惠", "對優惠有興趣"), ("訂位", "想訂位"), ("集點", "集點卡")];

    /// <summary>自動貼標：點了「會員專區選單」的「邀請好友」（Postback）</summary>
    public const string InvitePostback = "invite-friend";

    /// <summary>手動貼標：常客幾位、其中 VIP 幾位（固定亂數種子）</summary>
    public const int Regulars = 30, Vips = 8;

    /// <summary>分眾選單：VIP 與常客看「會員專區選單」</summary>
    public const string MemberSegment = "VIP 與常客";
    public const string MemberMenu = "會員專區選單";

    /// <summary>
    /// 展示推播：幾天前發出、點擊率多少（點擊數＝收件人數 × 比例），沒有天數的是預約或草稿。
    /// 有 <paramref name="ClickTag"/> 的：每人拿到自己的連結，點了自動貼標籤（展示時真的去「點」那些連結）。
    /// </summary>
    public sealed record DemoBroadcast(string Name, string? Segment, string Text, string? Url, int? SentDaysAgo, double ClickRate = 0,
        int? ScheduleDaysAhead = null, bool WithCard = false, string? ClickTag = null);

    public static readonly DemoBroadcast[] Broadcasts =
    [
        new("三週年慶開跑", null, "LineConsole 咖啡館三週年 🎉\n全品項 85 折，滿 300 再送手作餅乾一片！\n活動詳情：https://example.com/anniversary",
            "https://example.com/anniversary", SentDaysAgo: 10, ClickRate: 0.22),
        new("會員限定：拿鐵第二杯半價", MemberSegment, "謝謝你常常來坐坐 ☕\n這週末會員限定，拿鐵第二杯半價。出示這則訊息就可以使用。",
            "https://example.com/member", SentDaysAgo: 3, ClickRate: 0.41, WithCard: true, ClickTag: "對優惠有興趣"),
        new("聖誕節預購開跑", "對優惠有興趣、還不是常客", "聖誕蛋糕開放預購 🎄\n12/20 前預訂享早鳥 9 折：https://example.com/xmas",
            "https://example.com/xmas", SentDaysAgo: null, ScheduleDaysAhead: 1),
        new("新品試喝（草稿）", null, "冬季新品「黑糖肉桂拿鐵」上市，來店試喝免費！", null, SentDaysAgo: null),
    ];

    /// <summary>自動回覆：歡迎訊息（{name} 會換成好友的名字）</summary>
    public const string WelcomeText = "{name} 你好，歡迎加入 LineConsole 咖啡館 ☕\n點下方選單可以看菜單、集點卡；有任何問題直接傳訊息問我們就可以了！";

    public const string ShopWelcomeText = "{name} 你好，謝謝加入 LineConsole 選物店 🛍️\n新品和限時特賣都會第一時間通知你。";

    public const string AwayText = "謝謝你的訊息 🙏 現在是休息時間，開店後店員會盡快回覆你。";

    /// <summary>營業時間：週二公休、平日 08:00–20:00、週末 09:00–21:00（0＝週日）</summary>
    public static readonly (int Day, string? Start, string? End)[] Hours =
    [
        (0, "09:00", "21:00"), (1, "08:00", "20:00"), (2, null, null), (3, "08:00", "20:00"),
        (4, "08:00", "20:00"), (5, "08:00", "20:00"), (6, "09:00", "21:00"),
    ];

    /// <summary>關鍵字回覆：名稱、關鍵字、完全相同才回（否則包含就回）、回覆內容、順便貼的標籤</summary>
    public sealed record DemoReplyRule(string Name, string[] Keywords, bool Exact, string Reply, string? Tag = null);

    public static readonly DemoReplyRule[] ReplyRules =
    [
        new("菜單", ["菜單", "menu"], true,
            "今日飲品 ☕\n・美式咖啡 90\n・拿鐵 120（可換燕麥奶 +15）\n・黑糖肉桂拿鐵 150（冬季限定）\n・手作餅乾 60\n完整菜單：https://example.com/menu"),
        new("營業時間", ["營業時間", "幾點開", "幾點關", "公休"], false,
            "營業時間 🕗\n週一、週三～週五 08:00–20:00\n週六、週日 09:00–21:00\n週二公休"),
        new("集點卡", ["集點", "點數"], false,
            "每消費 100 元集 1 點，集滿 10 點換任一杯飲品 🎁\n結帳時出示會員條碼就可以集點。", "集點卡"),
        new("訂位", ["訂位", "包場"], false,
            "{name} 你好！線上訂位請點：https://example.com/booking\n6 人以上或包場，請留下日期、時間和人數，店員會盡快回覆你。", "想訂位"),
        new("本週優惠", ["本週優惠"], true,
            "本週優惠 🎉\n週年慶全品項 85 折，滿 300 再送手作餅乾一片！"),
    ];

    /// <summary>AI 客服的店家資料：AI 只會照這些內容回答，沒寫到的就請店員處理</summary>
    public const string AiKnowledge = """
        店名：LineConsole 咖啡館
        地址：台北市中正區示範路 123 號（捷運台北車站 M3 出口步行 5 分鐘）
        座位：室內 32 個座位，靠窗座位有插座，提供免費 Wi-Fi（密碼在櫃台）
        低消：每人一杯飲品，假日限時 2 小時
        飲品：美式咖啡 90 元、拿鐵 120 元、黑糖肉桂拿鐵 150 元（冬季限定）
        燕麥奶：拿鐵可以換燕麥奶，加 15 元
        甜點：手作餅乾 60 元、巴斯克乳酪蛋糕 140 元，每天限量
        寵物：可以帶寵物，請使用寵物推車或提籠
        停車：附近有市府停車場，店裡沒有停車位
        外帶外送：可以外帶；外送請用 Uber Eats 或 foodpanda 搜尋店名
        付款：現金、信用卡、LINE Pay、街口支付都可以
        """;

    /// <summary>展示時「剛剛」傳進來的訊息：分別示範關鍵字回覆、AI 回答、AI 轉給真人</summary>
    public static readonly string[] LiveMessages = ["請問營業時間？", "靠窗座位有插座嗎？", "拿鐵可以換燕麥奶嗎？", "我上週買的蛋糕有問題，想客訴"];

    public const string WorkspaceName = "LineConsole 示範店家";

    /// <summary>展示用的待接受邀請（團隊頁面有東西看）</summary>
    public const string InvitedStaffEmail = "staff@example.com";
    public const string InvitedTesterEmail = "tester@example.com";

    private const int W = 2500, H = 1686, Half = 843;

    public static readonly Account[] Accounts =
    [
        new("LineConsole 咖啡館", "2000000001", "demo-token-cafe", "demo-secret-cafe",
        [
            new("cafe-main", "咖啡館主選單", "點我看選單", W, H, IsDefault: true,
            [
                new(0, 0, 833, Half, "message", Text: "菜單"),
                new(833, 0, 833, Half, "message", Text: "集點卡"),
                new(1666, 0, 834, Half, "uri", Uri: "https://example.com/booking"),
                new(0, Half, 833, Half, "message", Text: "本週優惠"),
                new(833, Half, 833, Half, "uri", Uri: "https://example.com/store"),
                new(1666, Half, 834, Half, "message", Text: "聯絡客服"),
            ]),
            // 啟動 2 分鐘後自動換成週年慶選單，10 分鐘後還原成主選單：展示時開著畫面就看得到排程生效
            new("cafe-anniversary", "週年慶活動選單", "週年慶開跑", W, Half, IsDefault: false,
            [
                new(0, 0, 1250, Half, "message", Text: "週年慶"),
                new(1250, 0, 1250, Half, "message", Text: "抽獎活動"),
            ], Schedule: new(StartAfterMinutes: 2, DurationMinutes: 10)),
            new("cafe-member", "會員專區選單", "會員專區", W, H, IsDefault: false,
            [
                new(0, 0, 1250, H, "uri", Uri: "https://example.com/member"),
                new(1250, 0, 1250, Half, "message", Text: "我的優惠券"),
                new(1250, Half, 1250, Half, "postback", Data: InvitePostback),
            ]),
        ], new Audience(ExistingFriends: 120, WeekdayFollows: 4, WeekendFollows: 9, DailyChurn: 0.012, CampaignDaysAgo: 9, Seed: 11), SilentFollowers: 18,
            Tags: true),
        new("LineConsole 選物店", "2000000002", "demo-token-shop", "demo-secret-shop",
        [
            new("shop-main", "選物店主選單", "逛逛選物店", W, H, IsDefault: true,
            [
                new(0, 0, 1250, Half, "uri", Uri: "https://example.com/new"),
                new(1250, 0, 1250, Half, "uri", Uri: "https://example.com/top"),
                new(0, Half, 1250, Half, "message", Text: "訂單查詢"),
                new(1250, Half, 1250, Half, "message", Text: "客服中心"),
            ]),
            new("shop-sale", "限時特賣選單", "限時特賣中", W, Half, IsDefault: false,
            [
                new(0, 0, 833, Half, "uri", Uri: "https://example.com/sale"),
                new(833, 0, 833, Half, "message", Text: "免運門檻"),
                new(1666, 0, 834, Half, "message", Text: "滿額贈"),
            ], Schedule: new(StartAfterMinutes: 7 * 24 * 60, DurationMinutes: 3 * 24 * 60)),
        ], new Audience(ExistingFriends: 45, WeekdayFollows: 2, WeekendFollows: 4, DailyChurn: 0.02, CampaignDaysAgo: 20, Seed: 23), Verified: false,
            Plan: LinePlan.Light, QuotaUsed: 168, LineAutoReplyOff: false),
    ];
}
