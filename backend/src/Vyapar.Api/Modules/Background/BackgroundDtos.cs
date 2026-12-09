namespace Vyapar.Api.Modules.Background;

public sealed record BackgroundEventResponse(
    Guid OutboxMessageId,
    string EventType,
    string Status,
    int Attempts,
    string? LastError,
    DateTimeOffset OccurredAt,
    DateTimeOffset? LastAttemptAt,
    DateTimeOffset? NextAttemptAt,
    DateTimeOffset? ProcessedAt,
    DateTimeOffset? DeadLetteredAt,
    int? DurationMs);

public sealed record BackgroundStatusCount(string Status, int Count);

/// <param name="WorkerOnline">A worker sent a heartbeat recently. When false, background work waits in the queue.</param>
/// <param name="AverageDurationMs">Average handler time of messages processed in the last 24 hours.</param>
public sealed record BackgroundSummaryResponse(
    bool WorkerOnline,
    IReadOnlyList<BackgroundStatusCount> ByStatus,
    int ProcessedLast24Hours,
    int? AverageDurationMs,
    int PendingEmails,
    int FailedEmails,
    IReadOnlyList<BackgroundEventResponse> RecentFailures);

public sealed record WorkerInstanceResponse(string WorkerId, string HostName, int ProcessId, DateTimeOffset StartedAt, DateTimeOffset LastSeenAt, bool IsAlive);

public sealed record ScheduledJobRunResponse(
    string JobName,
    string RunKey,
    string Status,
    int Attempts,
    string WorkerId,
    DateTimeOffset StartedAt,
    DateTimeOffset? FinishedAt,
    int? DurationMs,
    int? ItemsProcessed,
    string? Error);

public sealed record QueueStatResponse(string Status, string EventType, int Count, DateTimeOffset? Oldest, int MaxAttempts);

/// <summary>Platform-wide view for operators (<c>system.monitor</c>): workers, queue totals and job history. No business data.</summary>
public sealed record SystemBackgroundResponse(
    IReadOnlyList<WorkerInstanceResponse> Workers,
    IReadOnlyList<QueueStatResponse> Queue,
    IReadOnlyList<ScheduledJobRunResponse> RecentJobRuns,
    IReadOnlyList<string> Jobs);
