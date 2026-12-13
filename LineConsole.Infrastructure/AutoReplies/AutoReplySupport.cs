using System.Globalization;
using System.Text;
using System.Text.Json;
using LineConsole.Application.AutoReplies;
using LineConsole.Application.Broadcasts;
using LineConsole.Application.Common.Models;
using LineConsole.Application.Tags;

namespace LineConsole.Infrastructure.AutoReplies;

/// <summary>營業時間：檢查、現在有沒有營業、白話說明</summary>
public static class BusinessHoursRules
{
    public const int MaxRangesPerDay = 3;
    private static readonly string[] DayNames = ["週日", "週一", "週二", "週三", "週四", "週五", "週六"];
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>預設：每天 10:00–21:00</summary>
    public static BusinessHours Default() =>
        new(Enumerable.Range(0, 7).Select(d => new BusinessDay(d, true, [new TimeRange("10:00", "21:00")])).ToList());

    public static string Serialize(BusinessHours h) => JsonSerializer.Serialize(h, Json);

    public static BusinessHours Deserialize(string json)
    {
        try
        {
            var h = JsonSerializer.Deserialize<BusinessHours>(json, Json);
            return h?.Days is { Count: 7 } ? h : Default();
        }
        catch (JsonException)
        {
            return Default();
        }
    }

    /// <summary>整理使用者送來的營業時間：7 天都要有、時間格式對、營業的日子至少一段</summary>
    public static BusinessHours Normalize(BusinessHours? input)
    {
        if (input?.Days is null || input.Days.Count != 7 || input.Days.Select(d => d.Day).Distinct().Count() != 7 || input.Days.Any(d => d.Day is < 0 or > 6))
            throw new AppException("HOURS_INVALID", "營業時間要設定星期日到星期六，每天一筆");

        var days = new List<BusinessDay>();
        foreach (var d in input.Days.OrderBy(d => d.Day))
        {
            var name = DayNames[d.Day];
            var ranges = d.Ranges ?? [];
            if (!d.Open)
            {
                days.Add(new BusinessDay(d.Day, false, []));
                continue;
            }
            if (ranges.Count == 0)
                throw new AppException("HOURS_INVALID", $"{name}有營業，請填營業時間（或改成休息）");
            if (ranges.Count > MaxRangesPerDay)
                throw new AppException("HOURS_INVALID", $"{name}最多 {MaxRangesPerDay} 個時段");
            var cleaned = new List<TimeRange>();
            foreach (var r in ranges)
            {
                if (!TryParse(r.Start, allow24: false, out var start) || !TryParse(r.End, allow24: true, out var end))
                    throw new AppException("HOURS_INVALID", $"{name}的時間格式不對，請用 10:00 這樣的寫法");
                if (start == end || (end == TimeSpan.FromHours(24) && start == TimeSpan.Zero && ranges.Count > 1))
                    throw new AppException("HOURS_INVALID", $"{name}的開始和結束時間不能一樣");
                cleaned.Add(new TimeRange(Format(start), Format(end)));
            }
            days.Add(new BusinessDay(d.Day, true, cleaned.OrderBy(r => r.Start, StringComparer.Ordinal).ToList()));
        }
        return new BusinessHours(days);
    }

    /// <summary>這個當地時間有沒有在營業（含前一天跨夜的時段）</summary>
    public static bool IsOpen(BusinessHours hours, DateTime local)
    {
        var t = local.TimeOfDay;
        var today = (int)local.DayOfWeek;
        var yesterday = (today + 6) % 7;
        foreach (var d in hours.Days)
        {
            if (!d.Open) continue;
            foreach (var r in d.Ranges)
            {
                if (!TryParse(r.Start, false, out var s) || !TryParse(r.End, true, out var e)) continue;
                var overnight = e <= s;
                if (d.Day == today && (overnight ? t >= s : t >= s && t < e)) return true;
                if (d.Day == yesterday && overnight && t < e) return true;
            }
        }
        return false;
    }

    /// <summary>白話說明，例如「週一～週五 10:00–21:00；週六、週日 休息」</summary>
    public static string Describe(BusinessHours hours)
    {
        // 從週一開始排（台灣習慣），相同時段的連續日子合併
        var order = new[] { 1, 2, 3, 4, 5, 6, 0 };
        var byDay = hours.Days.ToDictionary(d => d.Day);
        string Text(BusinessDay d) => d.Open ? string.Join("、", d.Ranges.Select(r => $"{r.Start}–{(IsBefore(r.End, r.Start) ? "隔天 " : "")}{r.End}")) : "休息";

        var groups = new List<(List<int> Days, string Text)>();
        foreach (var day in order)
        {
            var text = byDay.TryGetValue(day, out var d) ? Text(d) : "休息";
            if (groups.Count > 0 && groups[^1].Text == text) groups[^1].Days.Add(day);
            else groups.Add(([day], text));
        }
        if (groups.Count == 1) return $"每天 {groups[0].Text}";
        return string.Join("；", groups.Select(g => $"{DayRange(g.Days)} {g.Text}"));

        static string DayRange(List<int> days) => days.Count switch
        {
            1 => DayNames[days[0]],
            2 => $"{DayNames[days[0]]}、{DayNames[days[1]]}",
            _ => $"{DayNames[days[0]]}～{DayNames[days[^1]]}"
        };
        static bool IsBefore(string end, string start) => TryParse(end, true, out var e) && TryParse(start, false, out var s) && e <= s;
    }

    private static bool TryParse(string? value, bool allow24, out TimeSpan time)
    {
        time = default;
        if (string.IsNullOrWhiteSpace(value)) return false;
        var v = value.Trim();
        if (allow24 && v == "24:00")
        {
            time = TimeSpan.FromHours(24);
            return true;
        }
        if (!TimeOnly.TryParseExact(v, ["H:mm", "HH:mm"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var t)) return false;
        time = t.ToTimeSpan();
        return true;
    }

    private static string Format(TimeSpan t) => t == TimeSpan.FromHours(24) ? "24:00" : $"{(int)t.TotalHours:00}:{t.Minutes:00}";
}

/// <summary>關鍵字比對：不分大小寫、全形半形視為一樣（例如「ＶＩＰ」＝「vip」）</summary>
public static class KeywordMatcher
{
    public const int MaxKeywords = 10;
    public const int MaxKeywordLength = 50;

    public static string Normalize(string value) => value.Normalize(NormalizationForm.FormKC).Trim().ToLowerInvariant();

    public static bool Matches(IEnumerable<string> keywords, KeywordMatch match, string text)
    {
        var t = Normalize(text);
        if (t.Length == 0) return false;
        foreach (var k in keywords)
        {
            var key = Normalize(k);
            if (key.Length == 0) continue;
            if (match == KeywordMatch.Exact ? t == key : t.Contains(key, StringComparison.Ordinal)) return true;
        }
        return false;
    }

    /// <summary>整理關鍵字：去空白、去重複、限制數量和長度</summary>
    public static List<string> Clean(List<string>? keywords)
    {
        var list = new List<string>();
        foreach (var k in keywords ?? [])
        {
            var v = (k ?? "").Trim();
            if (v.Length == 0) continue;
            if (v.Length > MaxKeywordLength)
                throw new AppException("KEYWORD_TOO_LONG", $"關鍵字「{v[..10]}…」太長，最多 {MaxKeywordLength} 字");
            if (!list.Any(x => Normalize(x) == Normalize(v))) list.Add(v);
        }
        if (list.Count == 0)
            throw new AppException("KEYWORD_EMPTY", "至少要有一個關鍵字");
        if (list.Count > MaxKeywords)
            throw new AppException("KEYWORD_TOO_MANY", $"一條規則最多 {MaxKeywords} 個關鍵字");
        return list;
    }
}

/// <summary>自動回覆訊息的小工具</summary>
public static class AutoReplyText
{
    /// <summary>文字裡的 {name} 換成好友的名字（不知道名字就用「朋友」）</summary>
    public const string NamePlaceholder = "{name}";

    public static List<MessageItem> Personalize(List<MessageItem> messages, string? name)
    {
        var who = string.IsNullOrWhiteSpace(name) ? "朋友" : name.Trim();
        return messages.Select(m => m.Type == MessageKinds.Text && m.Text is not null && m.Text.Contains(NamePlaceholder, StringComparison.Ordinal)
            ? m with { Text = m.Text.Replace(NamePlaceholder, who, StringComparison.Ordinal) }
            : m).ToList();
    }

    public static string? Truncate(string? s, int max) => s is null ? null : s.Length > max ? s[..max] : s;
}
