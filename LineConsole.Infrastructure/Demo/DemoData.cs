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
    public sealed record Account(string ChannelName, string ChannelId, string AccessToken, string ChannelSecret, Menu[] Menus, Audience Audience,
        int SilentFollowers = 0, bool Verified = true, bool Tags = false);

    /// <summary>展示標籤：名稱、顏色</summary>
    public static readonly (string Name, string Color)[] TagList =
    [
        ("常客", "green"), ("VIP", "amber"), ("對優惠有興趣", "red"), ("想訂位", "blue"), ("集點卡", "teal"), ("想邀請朋友", "purple"),
    ];

    /// <summary>自動貼標：關鍵字（訊息裡有這個字）→ 標籤。展示的好友訊息裡就有這些字，啟動後就會看到自動貼好的標籤</summary>
    public static readonly (string Keyword, string Tag)[] KeywordRules = [("優惠", "對優惠有興趣"), ("訂位", "想訂位"), ("集點", "集點卡")];

    /// <summary>自動貼標：點了「會員專區選單」的「邀請好友」（Postback）</summary>
    public const string InvitePostback = "invite-friend";

    /// <summary>手動貼標：常客幾位、其中 VIP 幾位（固定亂數種子）</summary>
    public const int Regulars = 30, Vips = 8;

    /// <summary>分眾選單：VIP 與常客看「會員專區選單」</summary>
    public const string MemberSegment = "VIP 與常客";
    public const string MemberMenu = "會員專區選單";

    /// <summary>展示推播：幾天前發出、點擊率多少（點擊數＝收件人數 × 比例），沒有天數的是預約或草稿</summary>
    public sealed record DemoBroadcast(string Name, string? Segment, string Text, string? Url, int? SentDaysAgo, double ClickRate = 0,
        int? ScheduleDaysAhead = null, bool WithCard = false);

    public static readonly DemoBroadcast[] Broadcasts =
    [
        new("三週年慶開跑", null, "LineConsole 咖啡館三週年 🎉\n全品項 85 折，滿 300 再送手作餅乾一片！\n活動詳情：https://example.com/anniversary",
            "https://example.com/anniversary", SentDaysAgo: 10, ClickRate: 0.22),
        new("會員限定：拿鐵第二杯半價", MemberSegment, "謝謝你常常來坐坐 ☕\n這週末會員限定，拿鐵第二杯半價。出示這則訊息就可以使用。",
            "https://example.com/member", SentDaysAgo: 3, ClickRate: 0.41, WithCard: true),
        new("聖誕節預購開跑", "對優惠有興趣、還不是常客", "聖誕蛋糕開放預購 🎄\n12/20 前預訂享早鳥 9 折：https://example.com/xmas",
            "https://example.com/xmas", SentDaysAgo: null, ScheduleDaysAhead: 1),
        new("新品試喝（草稿）", null, "冬季新品「黑糖肉桂拿鐵」上市，來店試喝免費！", null, SentDaysAgo: null),
    ];

    public const string WorkspaceName = "LineConsole 示範店家";

    /// <summary>展示用的待接受邀請（團隊頁面有東西看）</summary>
    public const string InvitedStaffEmail = "staff@example.com";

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
        ], new Audience(ExistingFriends: 45, WeekdayFollows: 2, WeekendFollows: 4, DailyChurn: 0.02, CampaignDaysAgo: 20, Seed: 23), Verified: false),
    ];
}
