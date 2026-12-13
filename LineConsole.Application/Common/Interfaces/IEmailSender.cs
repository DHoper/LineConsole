namespace LineConsole.Application.Common.Interfaces;

/// <summary>寄信。正式環境用 AWS SES；展示、開發、測試模式只存在記憶體（展示模式可以在畫面上看）</summary>
public interface IEmailSender
{
    Task SendAsync(EmailMessage message, CancellationToken ct = default);
}

public sealed record EmailMessage(string To, string Subject, string HtmlBody, string TextBody);

/// <summary>對外網址（寄信的連結、LINE Webhook 網址、金流回傳網址都用它組）</summary>
public interface IPublicUrl
{
    /// <summary>例如 https://lineconsole.protogonosstudio.com（結尾沒有 /）</summary>
    string BaseUrl { get; }

    /// <summary>LINE、綠界從外面連得到嗎（localhost 連不到，就不自動設定 Webhook）</summary>
    bool IsReachableFromInternet { get; }

    string Combine(string path) => BaseUrl + "/" + path.TrimStart('/');
}
