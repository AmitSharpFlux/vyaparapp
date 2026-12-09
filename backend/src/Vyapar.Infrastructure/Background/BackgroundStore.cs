using Microsoft.EntityFrameworkCore;
using Vyapar.Infrastructure.Persistence;

namespace Vyapar.Infrastructure.Background;

/// <summary>An active shop of an active tenant, with the time zone its local dates are read in.</summary>
public sealed record ActiveShop(Guid TenantId, Guid ShopId, string? TimeZone);

/// <summary>Outbox counts by status, for monitoring.</summary>
public sealed record OutboxStatusCount(string Status, string EventType, int Count, DateTimeOffset? Oldest, int MaxAttempts);

/// <summary>
/// Cross-tenant bookkeeping for the worker: scheduled-job claims, heartbeats and the list of shops to work on. These
/// tables carry no tenant data; tenant data is only ever touched through <see cref="Notifications.TenantWorkRunner"/>.
/// </summary>
public sealed class BackgroundStore(VyaparDbContext db)
{
    /// <summary>
    /// Claims one run of a job for a period. The unique (job, run key) row makes the claim atomic across worker
    /// instances: exactly one claim wins. A failed run is claimed again after a back-off until the attempt limit; a
    /// run left "running" by a crashed worker is claimed again once it is stale. Returns null when not claimed.
    /// </summary>
    public async Task<Guid?> TryClaimRunAsync(string jobName, string runKey, string workerId, int maxAttempts, int staleMinutes, CancellationToken cancellationToken)
    {
        var id = Guid.CreateVersion7();
        var claimed = await db.Database.SqlQuery<Guid>($"""
            INSERT INTO scheduled_job_runs (scheduled_job_run_id, job_name, run_key, status, attempts, worker_id, started_at)
            VALUES ({id}, {jobName}, {runKey}, 'running', 1, {workerId}, now())
            ON CONFLICT (job_name, run_key) DO UPDATE
            SET status = 'running', attempts = scheduled_job_runs.attempts + 1, worker_id = EXCLUDED.worker_id, started_at = now(),
                finished_at = NULL, duration_ms = NULL, items_processed = NULL, error = NULL
            WHERE (scheduled_job_runs.status = 'failed' AND scheduled_job_runs.attempts < {maxAttempts}
                   AND scheduled_job_runs.finished_at < now() - scheduled_job_runs.attempts * interval '5 minutes')
               OR (scheduled_job_runs.status = 'running' AND scheduled_job_runs.started_at < now() - make_interval(mins => {staleMinutes}))
            RETURNING scheduled_job_run_id AS "Value"
            """).ToListAsync(cancellationToken);
        return claimed.Count == 0 ? null : claimed[0];
    }

    /// <summary>Records the outcome; only the worker holding the run may finish it.</summary>
    public async Task FinishRunAsync(Guid runId, string workerId, bool succeeded, int itemsProcessed, int durationMs, string? error, CancellationToken cancellationToken)
    {
        var status = succeeded ? "succeeded" : "failed";
        var message = error is null ? null : error.Length > 2000 ? error[..2000] : error;
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE scheduled_job_runs
            SET status = {status}, finished_at = now(), duration_ms = {durationMs}, items_processed = {itemsProcessed}, error = {message}
            WHERE scheduled_job_run_id = {runId} AND worker_id = {workerId} AND status = 'running'
            """, cancellationToken);
    }

    public async Task HeartbeatAsync(string workerId, string hostName, int processId, DateTimeOffset startedAt, CancellationToken cancellationToken) =>
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO worker_instances (worker_id, host_name, process_id, started_at, last_seen_at)
            VALUES ({workerId}, {hostName}, {processId}, {startedAt}, now())
            ON CONFLICT (worker_id) DO UPDATE SET last_seen_at = now()
            """, cancellationToken);

    public async Task RemoveWorkerAsync(string workerId, CancellationToken cancellationToken) =>
        await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM worker_instances WHERE worker_id = {workerId}", cancellationToken);

    /// <summary>Active shops of active tenants (read through a SECURITY DEFINER function, as no tenant is in scope yet).</summary>
    public async Task<List<ActiveShop>> ActiveShopsAsync(CancellationToken cancellationToken) =>
        await db.Database.SqlQuery<ActiveShop>($"""SELECT tenant_id AS "TenantId", shop_id AS "ShopId", time_zone AS "TimeZone" FROM worker_active_shops()""")
            .ToListAsync(cancellationToken);

    /// <summary>Outbox totals across tenants, for the system monitor.</summary>
    public async Task<List<OutboxStatusCount>> OutboxStatsAsync(CancellationToken cancellationToken) =>
        await db.Database.SqlQuery<OutboxStatusCount>($"""
            SELECT status AS "Status", event_type AS "EventType", message_count AS "Count", oldest AS "Oldest", max_attempts AS "MaxAttempts"
            FROM outbox_stats()
            """).ToListAsync(cancellationToken);

    /// <summary>Deletes operational data past its retention. Returns the number of rows removed.</summary>
    public async Task<int> CleanupExpiredDataAsync(Configuration.RetentionOptions retention, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(retention);
        var removed = await db.Database.SqlQuery<int>($"""
            SELECT cleanup_expired_data({retention.ProcessedOutboxDays}, {retention.DeadLetterOutboxDays}, {retention.ReadNotificationDays},
                {retention.UnreadNotificationDays}, {retention.EmailDays}, {retention.JobRunDays}, {retention.AuthTokenDays}) AS "Value"
            """).ToListAsync(cancellationToken);
        return removed.Count == 0 ? 0 : removed[0];
    }
}
