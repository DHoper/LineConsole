namespace LineConsole.Application.Common.Models;

/// <summary>
/// 可攜帶錯誤代碼與訊息的應用層例外（預設對應 HTTP 400）
/// </summary>
public class AppException : Exception
{
    public string Code { get; }

    public AppException(string code, string message) : base(message)
    {
        Code = code;
    }
}

/// <summary>
/// 找不到資源，或資源不屬於目前的使用者（對應 HTTP 404）。
/// 不屬於自己的資源也回「找不到」，不透露資源是否存在。
/// </summary>
public class NotFoundException : AppException
{
    public NotFoundException(string code, string message) : base(code, message)
    {
    }
}

/// <summary>
/// 有登入、也看得到資源，但角色權限不夠（對應 HTTP 403）。例如一般成員想解除綁定官方帳號。
/// </summary>
public class ForbiddenException : AppException
{
    public ForbiddenException(string message, string code = "FORBIDDEN") : base(code, message)
    {
    }
}
