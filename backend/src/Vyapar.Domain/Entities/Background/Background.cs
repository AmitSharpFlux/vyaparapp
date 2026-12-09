namespace Vyapar.Domain.Entities.Background;

public static class ScheduledJobRunStatuses
{
    public const string Running = "running";
    public const string Succeeded = "succeeded";
    public const string Failed = "failed";
}

/// <summary>
/// One execution of a scheduled job for one period (<see cref="RunKey"/>, such as the date for a daily job). The pair
/// (job, run key) is unique, so however many workers run, each period is claimed by exactly one of them; failed runs
/// are re-claimed with back-off until the attempt limit. Platform-wide: not tenant data.
/// </summary>
public sealed class ScheduledJobRun
{
    public Guid ScheduledJobRunId { get; set; } = Guid.CreateVersion7();
    public required string JobName { get; set; }
    public required string RunKey { get; set; }
    public string Status { get; set; } = ScheduledJobRunStatuses.Running;
    public int Attempts { get; set; } = 1;
    public required string WorkerId { get; set; }
    public DateTimeOffset StartedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? FinishedAt { get; set; }
    public int? DurationMs { get; set; }
    public int? ItemsProcessed { get; set; }
    public string? Error { get; set; }
}

/// <summary>A running worker process, refreshed by its heartbeat. Used for health checks and monitoring.</summary>
public sealed class WorkerInstance
{
    public required string WorkerId { get; set; }
    public required string HostName { get; set; }
    public int ProcessId { get; set; }
    public DateTimeOffset StartedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset LastSeenAt { get; set; } = DateTimeOffset.UtcNow;
}
