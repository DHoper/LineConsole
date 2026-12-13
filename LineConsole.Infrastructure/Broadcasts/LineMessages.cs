using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using LineConsole.Application.Broadcasts;
using LineConsole.Application.Common.Models;

namespace LineConsole.Infrastructure.Broadcasts;

/// <summary>
/// 編輯器的訊息 ⇄ LINE 的訊息格式。
/// 檢查用 LINE 文件上的上限（超過 LINE 會整批拒收），錯誤訊息說清楚是第幾則、哪裡不對。
/// </summary>
public static partial class LineMessages
{
    public const int MaxMessages = 5;
    public const int MaxTextLength = 5000;
    public const int MaxTitleLength = 40;
    public const int MaxCardText = 160;
    public const int MaxCardTextWithHeader = 60;
    public const int MaxButtons = 4;
    public const int MaxLabelLength = 20;
    public const int MaxActionValue = 300;
    public const int MaxUrlLength = 1000;

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// 檢查並整理（去前後空白、去空按鈕）。不合格丟 <see cref="AppException"/>。
    /// <paramref name="draft"/>：存草稿時還沒寫完也可以存（空的文字、還沒放圖、還沒加按鈕），但長度、格式一樣要對。
    /// </summary>
    public static List<MessageItem> Normalize(List<MessageItem>? items, bool draft = false)
    {
        items ??= [];
        if (items.Count == 0 && !draft)
            throw new AppException("MESSAGE_EMPTY", "至少要有一則訊息");
        if (items.Count > MaxMessages)
            throw new AppException("MESSAGE_TOO_MANY", $"一次最多 {MaxMessages} 則訊息");

        var result = new List<MessageItem>();
        for (var i = 0; i < items.Count; i++)
        {
            var m = items[i];
            var n = i + 1;
            switch (m.Type)
            {
                case MessageKinds.Text:
                {
                    var text = (m.Text ?? "").Trim();
                    if (text.Length == 0 && !draft) throw Invalid(n, "文字不能是空的");
                    if (text.Length > MaxTextLength) throw Invalid(n, $"文字最多 {MaxTextLength} 字");
                    result.Add(new MessageItem { Type = MessageKinds.Text, Text = text });
                    break;
                }
                case MessageKinds.Image:
                    if ((m.ImageId is null || m.ImageId == Guid.Empty) && !draft) throw Invalid(n, "請上傳圖片");
                    result.Add(new MessageItem { Type = MessageKinds.Image, ImageId = m.ImageId == Guid.Empty ? null : m.ImageId });
                    break;
                case MessageKinds.Buttons:
                {
                    var title = string.IsNullOrWhiteSpace(m.Title) ? null : m.Title.Trim();
                    var text = (m.Text ?? "").Trim();
                    var imageId = m.ImageId == Guid.Empty ? null : m.ImageId;
                    if (title is { Length: > MaxTitleLength }) throw Invalid(n, $"卡片標題最多 {MaxTitleLength} 字");
                    if (text.Length == 0 && !draft) throw Invalid(n, "卡片的說明文字不能是空的");
                    var max = title is not null || imageId is not null ? MaxCardTextWithHeader : MaxCardText;
                    if (text.Length > max) throw Invalid(n, $"卡片的說明文字最多 {max} 字（有圖或標題時 {MaxCardTextWithHeader} 字）");

                    var buttons = (m.Buttons ?? []).Where(b => !string.IsNullOrWhiteSpace(b.Label) || !string.IsNullOrWhiteSpace(b.Value)).ToList();
                    if (buttons.Count == 0 && !draft) throw Invalid(n, "卡片至少要有一個按鈕");
                    if (buttons.Count > MaxButtons) throw Invalid(n, $"卡片最多 {MaxButtons} 個按鈕");
                    var cleaned = new List<MessageButton>();
                    foreach (var b in buttons)
                    {
                        var label = (b.Label ?? "").Trim();
                        var value = (b.Value ?? "").Trim();
                        if (label.Length == 0 && !draft) throw Invalid(n, "按鈕文字不能是空的");
                        if (label.Length > MaxLabelLength) throw Invalid(n, $"按鈕「{label}」太長，最多 {MaxLabelLength} 字");
                        switch (b.Action)
                        {
                            case ButtonActions.Uri:
                                if (!IsWebUrl(value) && !(draft && value.Length == 0)) throw Invalid(n, $"按鈕「{label}」的網址要是 https:// 或 http:// 開頭的完整網址");
                                if (value.Length > MaxUrlLength) throw Invalid(n, $"按鈕「{label}」的網址太長");
                                break;
                            case ButtonActions.Message:
                            case ButtonActions.Postback:
                                if (value.Length == 0 && !draft) throw Invalid(n, $"按鈕「{label}」要填{(b.Action == ButtonActions.Message ? "送出的文字" : "資料")}");
                                if (value.Length > MaxActionValue) throw Invalid(n, $"按鈕「{label}」的內容最多 {MaxActionValue} 字");
                                break;
                            default:
                                throw Invalid(n, $"按鈕「{label}」的動作不正確");
                        }
                        cleaned.Add(new MessageButton(label, b.Action, value));
                    }
                    result.Add(new MessageItem { Type = MessageKinds.Buttons, Title = title, Text = text, ImageId = imageId, Buttons = cleaned });
                    break;
                }
                default:
                    throw Invalid(n, "不支援的訊息類型");
            }
        }
        return result;
    }

    public static IEnumerable<Guid> ImageIds(IEnumerable<MessageItem> items) =>
        items.Where(m => m.ImageId is { } id && id != Guid.Empty).Select(m => m.ImageId!.Value).Distinct();

    /// <summary>訊息裡所有網址（文字裡的、按鈕的），追蹤點擊用</summary>
    public static IEnumerable<string> Urls(IEnumerable<MessageItem> items) =>
        items.SelectMany(m => m.Type switch
        {
            MessageKinds.Text => UrlsInText(m.Text ?? ""),
            MessageKinds.Buttons => m.Buttons.Where(b => b.Action == ButtonActions.Uri && b.Value is not null).Select(b => b.Value!),
            _ => []
        }).Distinct();

    /// <summary>轉成 LINE 的訊息物件。<paramref name="link"/> 把原本的網址換成追蹤網址（不追蹤就原樣傳回）</summary>
    public static JsonArray Build(IEnumerable<MessageItem> items, Func<Guid, string> imageUrl, Func<string, string> link)
    {
        var result = new JsonArray();
        foreach (var m in items)
        {
            switch (m.Type)
            {
                case MessageKinds.Text:
                    result.Add(new JsonObject { ["type"] = "text", ["text"] = UrlPattern().Replace(m.Text ?? "", x => ReplaceUrl(x.Value, link)) });
                    break;
                case MessageKinds.Image:
                {
                    var url = imageUrl(m.ImageId!.Value);
                    result.Add(new JsonObject { ["type"] = "image", ["originalContentUrl"] = url, ["previewImageUrl"] = url });
                    break;
                }
                case MessageKinds.Buttons:
                {
                    var template = new JsonObject { ["type"] = "buttons" };
                    if (m.ImageId is { } img)
                    {
                        template["thumbnailImageUrl"] = imageUrl(img);
                        template["imageAspectRatio"] = "rectangle";
                        template["imageSize"] = "cover";
                    }
                    if (m.Title is not null) template["title"] = m.Title;
                    template["text"] = m.Text;
                    template["actions"] = new JsonArray(m.Buttons.Select(b => (JsonNode)(b.Action switch
                    {
                        ButtonActions.Uri => new JsonObject { ["type"] = "uri", ["label"] = b.Label, ["uri"] = link(b.Value!) },
                        ButtonActions.Message => new JsonObject { ["type"] = "message", ["label"] = b.Label, ["text"] = b.Value },
                        _ => new JsonObject { ["type"] = "postback", ["label"] = b.Label, ["data"] = b.Value, ["displayText"] = b.Label }
                    })).ToArray());
                    // 舊手機、通知列看到的替代文字
                    var alt = m.Title is null ? m.Text! : $"{m.Title}：{m.Text}";
                    result.Add(new JsonObject { ["type"] = "template", ["altText"] = alt.Length > 400 ? alt[..400] : alt, ["template"] = template });
                    break;
                }
            }
        }
        return result;
    }

    /// <summary>通知、列表上看的一句話摘要</summary>
    public static string Preview(IEnumerable<MessageItem> items)
    {
        var first = items.FirstOrDefault();
        return first?.Type switch
        {
            MessageKinds.Text => first.Text ?? "",
            MessageKinds.Image => "［圖片］",
            MessageKinds.Buttons => first.Title ?? first.Text ?? "［卡片］",
            _ => ""
        };
    }

    public static bool IsWebUrl(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp) && !string.IsNullOrEmpty(uri.Host);

    private static IEnumerable<string> UrlsInText(string text) =>
        UrlPattern().Matches(text).Select(m => TrimUrl(m.Value).Url).Where(IsWebUrl);

    private static string ReplaceUrl(string match, Func<string, string> link)
    {
        var (url, tail) = TrimUrl(match);
        return IsWebUrl(url) ? link(url) + tail : match;
    }

    /// <summary>網址後面常接標點（「詳見 https://a.tw/x。」），句尾的標點不算網址</summary>
    private static (string Url, string Tail) TrimUrl(string value)
    {
        var end = value.Length;
        while (end > 0 && ".,;:!?)]'\"".Contains(value[end - 1])) end--;
        return (value[..end], value[end..]);
    }

    private static AppException Invalid(int number, string message) => new("MESSAGE_INVALID", $"第 {number} 則：{message}");

    /// <summary>網址只認 ASCII：中文、全形標點、空白都當成網址結束</summary>
    [GeneratedRegex(@"https?://[A-Za-z0-9\-._~:/?#\[\]@!$&'()*+,;=%]+", RegexOptions.IgnoreCase)]
    private static partial Regex UrlPattern();
}
