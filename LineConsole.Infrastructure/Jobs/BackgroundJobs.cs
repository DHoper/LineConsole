using System.Text.Json;
using System.Threading.Channels;
using LineConsole.Application.Jobs;
using LineConsole.Infrastructure.Data;
using LineConsole.Infrastructure.Data.EfEntities.Saas;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace LineConsole.Infrastructure.Jobs;

/// <summary>「有新工作」的訊號：放進佇列就叫醒背景服務，不用等下一輪輪詢</summary>
public sealed class JobSignal
{
    private readonly Channel<bool> _signal = Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });

    public void Notify() => _signal.Writer.TryWrite(true);

    internal ChannelReader<bool> Reader => _signal.Reader;
}

public sealed class JobQueue : IJobQueue
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly ApplicationDbContext _db;
    private readonly TimeProvider _time;
    private readonly JobSignal _signal;

    public JobQueue(ApplicationDbContext db, TimeProvider time, JobSignal signal)
    {
        _db = db;
        _time = time;
        _signal = signal;
    }

    public async Task<Guid> EnqueueAsync(string type, object payload, Guid? workspaceId = null, Guid? accountId = null,
        DateTime? runAfter = null, int maxAttempts = 5, CancellationToken ct = default)
    {
        var now = _time.GetUtcNow().UtcDateTime;
        var job = new BackgroundJobEntity
        {
            Id = Guid.NewGuid(),
            Type = type,
            Payload = JsonSerializer.Serialize(payload, Json),
            WorkspaceId = workspaceId,
            AccountId = accountId,
            Status = BackgroundJobStatus.Pending,
            MaxAttempts = Math.Max(1, maxAttempts),
            RunAfter = runAfter ?? now,
            CreatedAt = now
        };
        _db.BackgroundJobs.Add(job);
        await _db.SaveChangesAsync(ct);
        _db.Entry(job).State = EntityState.Detached;
        _signal.Notify();
        return job.Id;
    }

    public async Task<Guid> EnqueueOnceAsync(string type, Guid accountId, object payload, int maxAttempts = 5, CancellationToken ct = default)
    {
        var waiting = await _db.BackgroundJobs.AsNoTracking()
            .Where(j => j.AccountId == accountId && j.Type == type && j.Status == BackgroundJobStatus.Pending)
            .Select(j => (Guid?)j.Id).FirstOrDefaultAsync(ct);
        return waiting ?? await EnqueueAsync(type, payload, accountId: accountId, maxAttempts: maxAttempts, ct: ct);
    }

    public async Task<JobView?> GetAsync(Guid jobId, CancellationToken ct = default)
    {
        var job = await _db.BackgroundJobs.AsNoTracking().FirstOrDefaultAsync(j => j.Id == jobId, ct);
        return job is null ? null : ToView(job);
    }

    public async Task<JobView?> GetLatestAsync(Guid accountId, string type, CancellationToken ct = default)
    {
        var job = await _db.BackgroundJobs.AsNoTracking()
            .Where(j => j.AccountId == accountId && j.Type == type)
            .OrderByDescending(j => j.CreatedAt).FirstOrDefaultAsync(ct);
        return job is null ? null : ToView(job);
    }

    internal static JobView ToView(BackgroundJobEntity j) => new(j.Id, j.Type, j.Status switch
    {
        BackgroundJobStatus.Pending => JobStatus.Pending,
        BackgroundJobStatus.Running => JobStatus.Running,
        BackgroundJobStatus.Succeeded => JobStatus.Succeeded,
        _ => JobStatus.Failed
    }, j.Attempts, j.Result, j.LastError, Utc(j.CreatedAt), j.CompletedAt is null ? null : Utc(j.CompletedAt.Value));

    private static DateTime Utc(DateTime t) => DateTime.SpecifyKind(t, DateTimeKind.Utc);
}

/// <summary>
/// 處理到期的工作。「領工作」用條件更新（狀態沒被別人改過才算領到），
/// 所以就算之後開兩台主機同時跑，同一個工作也只會被一台做。
/// 做到一半程式當掉的工作（鎖超過 10 分鐘），會被重新領走。
/// </summary>
public sealed class JobRunner : IJobRunner
{
    private static readonly TimeSpan StaleLock = TimeSpan.FromMinutes(10);

    private readonly ApplicationDbContext _db;
    private readonly IServiceScopeFactory _scopes;
    private readonly TimeProvider _time;
    private readonly ILogger<JobRunner> _logger;

    public JobRunner(ApplicationDbContext db, IServiceScopeFactory scopes, TimeProvider time, ILogger<JobRunner> logger)
    {
        _db = db;
        _scopes = scopes;
        _time = time;
        _logger = logger;
    }

    private DateTime Now => _time.GetUtcNow().UtcDateTime;

    public async Task<int> RunDueAsync(int max = 10, CancellationToken ct = default)
    {
        var now = Now;
        var stale = now - StaleLock;
        var candidates = await _db.BackgroundJobs.AsNoTracking()
            .Where(j => (j.Status == BackgroundJobStatus.Pending && j.RunAfter <= now)
                        || (j.Status == BackgroundJobStatus.Running && j.LockedAt < stale))
            .OrderBy(j => j.RunAfter)
            .Take(max)
            .Select(j => new { j.Id, j.Status, j.LockedAt })
            .ToListAsync(ct);

        var handled = 0;
        foreach (var c in candidates)
        {
            // 領工作：狀態、鎖跟剛剛查到的一樣才算領到
            var claimed = await _db.BackgroundJobs
                .Where(j => j.Id == c.Id && j.Status == c.Status && j.LockedAt == c.LockedAt)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(j => j.Status, BackgroundJobStatus.Running)
                    .SetProperty(j => j.LockedAt, Now)
                    .SetProperty(j => j.Attempts, j => j.Attempts + 1), ct);
            if (claimed == 0) continue;

            await RunOneAsync(c.Id, ct);
            handled++;
        }
        return handled;
    }

    private async Task RunOneAsync(Guid jobId, CancellationToken ct)
    {
        var job = await _db.BackgroundJobs.AsNoTracking().FirstAsync(j => j.Id == jobId, ct);

        // 每個工作用自己的 DI scope（自己的 DbContext），彼此不互相影響
        using var scope = _scopes.CreateScope();
        var handler = scope.ServiceProvider.GetServices<IJobHandler>().FirstOrDefault(h => h.Type == job.Type);
        if (handler is null)
        {
            await FinishAsync(jobId, BackgroundJobStatus.Failed, $"不認得的工作類型：{job.Type}", ct);
            return;
        }

        var context = new JobContext
        {
            JobId = job.Id,
            Payload = job.Payload,
            Attempt = job.Attempts,
            MaxAttempts = job.MaxAttempts,
            WorkspaceId = job.WorkspaceId,
            AccountId = job.AccountId,
            ReportAsync = async progress =>
            {
                var json = JsonSerializer.Serialize(progress, JobQueue.Json);
                await _db.BackgroundJobs.Where(j => j.Id == jobId)
                    .ExecuteUpdateAsync(s => s.SetProperty(j => j.Result, json).SetProperty(j => j.LockedAt, Now), ct);
            }
        };

        try
        {
            await handler.HandleAsync(context, ct);
            await FinishAsync(jobId, BackgroundJobStatus.Succeeded, null, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // 程式要關了：放回佇列，下次開機再做
            await _db.BackgroundJobs.Where(j => j.Id == jobId)
                .ExecuteUpdateAsync(s => s.SetProperty(j => j.Status, BackgroundJobStatus.Pending)
                    .SetProperty(j => j.LockedAt, (DateTime?)null)
                    .SetProperty(j => j.Attempts, j => j.Attempts - 1), CancellationToken.None);
            throw;
        }
        catch (PermanentJobException ex)
        {
            _logger.LogWarning("背景工作 {Type} {JobId} 失敗（不重試）：{Message}", job.Type, jobId, ex.Message);
            await FinishAsync(jobId, BackgroundJobStatus.Failed, ex.Message, ct);
        }
        catch (Exception ex)
        {
            if (job.Attempts >= job.MaxAttempts)
            {
                _logger.LogError(ex, "背景工作 {Type} {JobId} 失敗 {Attempts} 次，不再重試", job.Type, jobId, job.Attempts);
                await FinishAsync(jobId, BackgroundJobStatus.Failed, ex.Message, ct);
            }
            else
            {
                var delay = RetryDelay(job.Attempts);
                _logger.LogWarning(ex, "背景工作 {Type} {JobId} 第 {Attempts} 次失敗，{Delay} 後重試", job.Type, jobId, job.Attempts, delay);
                var message = Truncate(ex.Message);
                await _db.BackgroundJobs.Where(j => j.Id == jobId)
                    .ExecuteUpdateAsync(s => s.SetProperty(j => j.Status, BackgroundJobStatus.Pending)
                        .SetProperty(j => j.LockedAt, (DateTime?)null)
                        .SetProperty(j => j.RunAfter, Now + delay)
                        .SetProperty(j => j.LastError, message), ct);
            }
        }
    }

    /// <summary>重試間隔：30 秒、1 分、2 分、4 分…最多 1 小時</summary>
    internal static TimeSpan RetryDelay(int attempts) =>
        TimeSpan.FromSeconds(Math.Min(3600, 30 * Math.Pow(2, Math.Max(0, attempts - 1))));

    private async Task FinishAsync(Guid jobId, BackgroundJobStatus status, string? error, CancellationToken ct)
    {
        var message = Truncate(error);
        await _db.BackgroundJobs.Where(j => j.Id == jobId)
            .ExecuteUpdateAsync(s => s.SetProperty(j => j.Status, status)
                .SetProperty(j => j.LockedAt, (DateTime?)null)
                .SetProperty(j => j.CompletedAt, Now)
                .SetProperty(j => j.LastError, j => message ?? j.LastError), ct);
    }

    private static string? Truncate(string? s) => s is { Length: > 2000 } ? s[..2000] : s;
}

/// <summary>
/// 背景服務：有新工作馬上做；沒有訊號也每 5 秒檢查一次（例如等待重試的工作到期）。
/// 設定 LineConsole:Jobs:WorkerEnabled=false 可以關掉（測試自己叫 RunDueAsync）。
/// </summary>
public sealed class JobWorker : BackgroundService
{
    private static readonly TimeSpan Poll = TimeSpan.FromSeconds(5);

    private readonly JobSignal _signal;
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<JobWorker> _logger;
    private readonly bool _enabled;

    public JobWorker(JobSignal signal, IServiceScopeFactory scopes, IConfiguration configuration, ILogger<JobWorker> logger)
    {
        _signal = signal;
        _scopes = scopes;
        _logger = logger;
        _enabled = configuration.GetValue("LineConsole:Jobs:WorkerEnabled", true);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_enabled)
        {
            _logger.LogInformation("背景工作服務已關閉（LineConsole:Jobs:WorkerEnabled=false）");
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                int handled;
                do
                {
                    using var scope = _scopes.CreateScope();
                    handled = await scope.ServiceProvider.GetRequiredService<IJobRunner>().RunDueAsync(10, stoppingToken);
                }
                while (handled == 10);

                using var wait = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                wait.CancelAfter(Poll);
                try
                {
                    await _signal.Reader.ReadAsync(wait.Token);
                }
                catch (OperationCanceledException) when (!stoppingToken.IsCancellationRequested)
                {
                }
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                _logger.LogError(ex, "處理背景工作時發生錯誤");
                await Task.Delay(Poll, stoppingToken);
            }
        }
    }
}
