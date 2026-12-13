namespace LineConsole.Application.Jobs;

/// <summary>
/// 背景工作佇列：放進去就馬上回應使用者，背景服務再慢慢做（例如匯入上萬個好友）。
/// 工作存在資料庫，重開機不會掉；失敗會等一下再試，超過次數才標失敗。
/// </summary>
public interface IJobQueue
{
    Task<Guid> EnqueueAsync(string type, object payload, Guid? workspaceId = null, Guid? accountId = null,
        DateTime? runAfter = null, int maxAttempts = 5, CancellationToken ct = default);

    /// <summary>
    /// 同一個帳號同一種工作已經在排隊（還沒開始）就不再排，回傳排隊中那一筆。
    /// 用在「資料變了要重算」：短時間改很多次，只會多做一次。正在跑的不算，所以跑到一半又改也會再排一次。
    /// </summary>
    Task<Guid> EnqueueOnceAsync(string type, Guid accountId, object payload, int maxAttempts = 5, CancellationToken ct = default);

    Task<JobView?> GetAsync(Guid jobId, CancellationToken ct = default);

    /// <summary>某個帳號某種工作最新的一筆（前端顯示「上次匯入」）</summary>
    Task<JobView?> GetLatestAsync(Guid accountId, string type, CancellationToken ct = default);
}

public sealed record JobView(Guid Id, string Type, string Status, int Attempts, string? Result, string? LastError, DateTime CreatedAt, DateTime? CompletedAt);

/// <summary>某一種背景工作的處理程式</summary>
public interface IJobHandler
{
    string Type { get; }

    /// <summary>做這個工作。<paramref name="progress"/> 可以回報進度（JSON 字串，前端顯示）；丟例外代表失敗、稍後重試</summary>
    Task HandleAsync(JobContext context, CancellationToken ct);
}

public sealed class JobContext
{
    public required Guid JobId { get; init; }
    public required string Payload { get; init; }
    public required int Attempt { get; init; }
    public int MaxAttempts { get; init; } = 5;

    /// <summary>這次失敗就不會再重試了（工作要在這時把自己的資料標成失敗）</summary>
    public bool IsLastAttempt => Attempt >= MaxAttempts;
    public Guid? WorkspaceId { get; init; }
    public Guid? AccountId { get; init; }

    /// <summary>回報進度或結果（存起來給前端看）</summary>
    public required Func<object, Task> ReportAsync { get; init; }
}

/// <summary>處理一次到期的工作（背景服務呼叫；測試也直接呼叫）</summary>
public interface IJobRunner
{
    /// <summary>處理最多 <paramref name="max"/> 個到期的工作，回傳處理了幾個</summary>
    Task<int> RunDueAsync(int max = 10, CancellationToken ct = default);
}

/// <summary>重試也不會成功的錯誤（例如 LINE 說這個帳號不能用這個功能）：直接標失敗，不再重試</summary>
public sealed class PermanentJobException(string message) : Exception(message);

/// <summary>工作狀態（給前端看）</summary>
public static class JobStatus
{
    public const string Pending = "pending";
    public const string Running = "running";
    public const string Succeeded = "succeeded";
    public const string Failed = "failed";
}
