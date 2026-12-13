using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace LineConsole.Infrastructure.Broadcasts;

/// <summary>
/// 個人連結：/r/{code}/{token}，token＝好友 ID（22 碼）＋簽章（12 碼）。
/// 簽章用這則推播自己的金鑰算，所以別人改不出「別人的連結」，也不會因為轉傳而貼錯人（轉傳的人點了，算原本那位）。
/// </summary>
public static class ClickToken
{
    /// <summary>發送前的訊息裡先放這個，一位一位發的時候換成各自的 token</summary>
    public const string Placeholder = "/__lc_click__";

    private const int IdLength = 22, SignatureBytes = 9;
    public const int Length = IdLength + SignatureBytes / 3 * 4;

    public static string NewSecret() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));

    public static string Create(string secret, Guid friendId) => Base64Url.EncodeToString(friendId.ToByteArray()) + Sign(secret, friendId);

    /// <summary>驗證通過回傳好友 ID；被改過、格式不對回傳 null</summary>
    public static Guid? Verify(string secret, string? token)
    {
        // 亂打的、被截斷的：解碼前先擋掉（不合法的字元解碼時會丟例外）
        if (token is null || token.Length != Length || !token.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
            return null;
        Span<byte> id = stackalloc byte[16];
        if (!Base64Url.TryDecodeFromChars(token.AsSpan(0, IdLength), id, out var written) || written != 16)
            return null;
        var friendId = new Guid(id);
        var expected = Encoding.ASCII.GetBytes(Sign(secret, friendId));
        return CryptographicOperations.FixedTimeEquals(expected, Encoding.ASCII.GetBytes(token[IdLength..])) ? friendId : null;
    }

    /// <summary>
    /// 一位一位發時，每個人的重試金鑰：從批次金鑰和 userId 算出來（固定的），
    /// 重試整批時已經送過的人 LINE 回 409，不會收到兩次。
    /// </summary>
    public static Guid RetryKey(Guid batchKey, string userId)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{batchKey:N}:{userId}"));
        var bytes = hash.AsSpan(0, 16);
        bytes[6] = (byte)((bytes[6] & 0x0F) | 0x40);   // 標成 UUID 第 4 版
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);
        return new Guid(bytes, bigEndian: true);
    }

    private static string Sign(string secret, Guid friendId) =>
        Base64Url.EncodeToString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), friendId.ToByteArray()).AsSpan(0, SignatureBytes));
}
