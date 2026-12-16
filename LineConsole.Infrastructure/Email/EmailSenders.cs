using System.Collections.Concurrent;
using Amazon.SimpleEmailV2;
using Amazon.SimpleEmailV2.Model;
using LineConsole.Application.Common.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace LineConsole.Infrastructure.Email;

/// <summary>
/// 展示、開發、測試用：信不寄出去，存在記憶體（最近 200 封）並寫日誌。
/// 展示模式的畫面可以打開「寄出的信」看驗證信、邀請信，點裡面的連結。
/// </summary>
public sealed class DevEmailOutbox
{
    private readonly ConcurrentQueue<SentEmail> _sent = new();

    public void Add(EmailMessage message)
    {
        _sent.Enqueue(new SentEmail(Guid.NewGuid(), message.To, message.Subject, message.HtmlBody, message.TextBody, DateTime.UtcNow));
        while (_sent.Count > 200 && _sent.TryDequeue(out _))
        {
        }
    }

    public List<SentEmail> List(string? to = null) =>
        _sent.Reverse().Where(e => to is null || string.Equals(e.To, to, StringComparison.OrdinalIgnoreCase)).ToList();
}

public sealed record SentEmail(Guid Id, string To, string Subject, string HtmlBody, string TextBody, DateTime SentAt);

public sealed class OutboxEmailSender(DevEmailOutbox outbox, ILogger<OutboxEmailSender> logger) : IEmailSender
{
    public Task SendAsync(EmailMessage message, CancellationToken ct = default)
    {
        outbox.Add(message);
        logger.LogInformation("（沒有真的寄出）寄信給 {To}：{Subject}", message.To, message.Subject);
        return Task.CompletedTask;
    }
}

/// <summary>正式環境：用 AWS SES 寄信（主機權限只能用 @protogonosstudio.com 寄件）</summary>
public sealed class SesEmailSender : IEmailSender
{
    private readonly IAmazonSimpleEmailServiceV2 _ses;
    private readonly string _from;
    private readonly ILogger<SesEmailSender> _logger;

    public SesEmailSender(IConfiguration configuration, ILogger<SesEmailSender> logger)
    {
        _from = configuration["LineConsole:Email:From"] ?? "LineConsole <no-reply@protogonosstudio.com>";
        _ses = new AmazonSimpleEmailServiceV2Client();
        _logger = logger;
    }

    public async Task SendAsync(EmailMessage message, CancellationToken ct = default)
    {
        var request = new SendEmailRequest
        {
            FromEmailAddress = _from,
            Destination = new Destination { ToAddresses = [message.To] },
            Content = new EmailContent
            {
                Simple = new Message
                {
                    Subject = new Content { Data = message.Subject, Charset = "UTF-8" },
                    Body = new Body
                    {
                        Html = new Content { Data = message.HtmlBody, Charset = "UTF-8" },
                        Text = new Content { Data = message.TextBody, Charset = "UTF-8" }
                    }
                }
            }
        };
        await _ses.SendEmailAsync(request, ct);
        _logger.LogInformation("已寄信給 {To}：{Subject}", message.To, message.Subject);
    }
}

/// <summary>
/// 對外網址：設定 LineConsole:PublicUrl；沒設就用本機網址（這時 LINE 連不到，不自動設定 Webhook）。
/// 展示模式的 LINE 是模擬的，不會真的連過來，所以當成連得到，畫面才看得到 Webhook 設定成功的樣子。
/// </summary>
public sealed class PublicUrl : IPublicUrl
{
    public PublicUrl(IConfiguration configuration) : this(configuration, simulatedLine: false) { }

    public PublicUrl(IConfiguration configuration, bool simulatedLine)
    {
        BaseUrl = (configuration["LineConsole:PublicUrl"] ?? "http://localhost:5294").TrimEnd('/');
        IsReachableFromInternet = simulatedLine || Uri.TryCreate(BaseUrl, UriKind.Absolute, out var uri)
                                  && uri.Scheme == Uri.UriSchemeHttps
                                  && !uri.IsLoopback
                                  && !uri.Host.EndsWith(".local", StringComparison.OrdinalIgnoreCase);
    }

    public string BaseUrl { get; }
    public bool IsReachableFromInternet { get; }
}

public static class EmailSenderExtensions
{
    /// <summary>
    /// 寄信，失敗不中斷（邀請這類有別的送達方式的信用）：回傳有沒有寄出。
    /// 例如 AWS 寄信還在試用模式時，寄給沒驗證過的信箱會失敗；邀請照樣建立，畫面給連結讓人自己傳。
    /// </summary>
    public static async Task<bool> TrySendAsync(this IEmailSender sender, EmailMessage message, ILogger logger, CancellationToken ct = default)
    {
        try
        {
            await sender.SendAsync(message, ct);
            return true;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "信沒寄出去：{Subject}", message.Subject);
            return false;
        }
    }
}
