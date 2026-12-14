using System.Net;
using LineConsole.Application.Common.Interfaces;

namespace LineConsole.Infrastructure.Email;

/// <summary>系統寄出的信（繁體中文、簡單排版，手機也好讀）</summary>
public static class EmailTemplates
{
    public static EmailMessage ConfirmEmail(string to, string displayName, string link) => Build(to,
        "請驗證你的 Email｜LineConsole",
        $"{displayName} 你好：",
        "感謝註冊 LineConsole。請按下面的按鈕驗證 Email，驗證後就能登入。",
        "驗證 Email", link,
        "連結 24 小時內有效。如果不是你註冊的，忽略這封信就好。");

    public static EmailMessage ResetPassword(string to, string link) => Build(to,
        "重設密碼｜LineConsole",
        "你好：",
        "我們收到重設密碼的申請。請按下面的按鈕設定新密碼。",
        "設定新密碼", link,
        "連結 24 小時內有效。如果不是你申請的，忽略這封信就好，密碼不會改變。");

    public static EmailMessage Invitation(string to, string workspaceName, string inviterName, string roleName, string link) => Build(to,
        $"{inviterName} 邀請你加入「{workspaceName}」｜LineConsole",
        "你好：",
        $"{inviterName} 邀請你以「{roleName}」的身分加入「{workspaceName}」，一起管理 LINE 官方帳號。",
        "接受邀請", link,
        "邀請 7 天內有效。還沒有帳號的話，打開連結就能註冊。");

    public static EmailMessage PlatformInvitation(string to, string link) => Build(to,
        "邀請你試用 LineConsole",
        "你好：",
        "邀請你參加 LineConsole 的內部測試：用一個後台管理你的 LINE 官方帳號（圖文選單、好友標籤、推播、自動回覆和 AI 客服）。測試期間免費。按下面的按鈕註冊，就能開始綁定你的官方帳號。",
        "註冊並開始使用", link,
        "邀請 14 天內有效，只能用收到這封信的 Email 註冊。如果你不認識我們，忽略這封信就好。");

    private static EmailMessage Build(string to, string subject, string greeting, string body, string button, string link, string footer)
    {
        string E(string s) => WebUtility.HtmlEncode(s);
        var html = $"""
            <!DOCTYPE html>
            <html lang="zh-Hant"><body style="margin:0;padding:24px;background:#f5f7f6;font-family:'Noto Sans TC','PingFang TC','Microsoft JhengHei',sans-serif;color:#0b0b10">
            <div style="max-width:520px;margin:0 auto;background:#fff;border-radius:12px;padding:32px">
              <p style="font-size:18px;font-weight:700;color:#06c755;margin:0 0 24px">LineConsole</p>
              <p style="margin:0 0 12px">{E(greeting)}</p>
              <p style="margin:0 0 24px;line-height:1.7">{E(body)}</p>
              <p style="margin:0 0 24px"><a href="{E(link)}" style="display:inline-block;background:#06c755;color:#fff;text-decoration:none;padding:12px 24px;border-radius:8px;font-weight:700">{E(button)}</a></p>
              <p style="margin:0 0 8px;font-size:13px;color:#5b6168">按鈕沒反應的話，複製這個網址到瀏覽器：</p>
              <p style="margin:0 0 24px;font-size:13px;word-break:break-all"><a href="{E(link)}" style="color:#06c755">{E(link)}</a></p>
              <p style="margin:0;font-size:13px;color:#5b6168">{E(footer)}</p>
            </div></body></html>
            """;
        var text = $"{greeting}\n\n{body}\n\n{button}：{link}\n\n{footer}\n\n— LineConsole";
        return new EmailMessage(to, subject, html, text);
    }
}
