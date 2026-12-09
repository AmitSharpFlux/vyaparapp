using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Vyapar.Api.Modules.Authorization;
using Vyapar.Application.Common.Exceptions;
using Vyapar.Application.Common.Interfaces;
using Vyapar.Application.Common.Models;
using Vyapar.Application.Inventory;
using Vyapar.Domain.Entities.Inventory;
using Vyapar.Domain.Entities.Notifications;
using Vyapar.Infrastructure.Background;
using Vyapar.Infrastructure.Configuration;
using Vyapar.Infrastructure.Persistence;

namespace Vyapar.Api.Modules.Background;

/// <summary>
/// Monitoring of background work. A business sees its own events (row-level security) for the current shop and can
/// send failed or dead-lettered ones back to the queue; platform operators see workers, queue totals and job runs.
/// </summary>
public sealed class BackgroundMonitorService(
    VyaparDbContext db,
    BackgroundStore store,
    IEnumerable<IScheduledJob> jobs,
    IOutboxSignal signal,
    ITenantContext tenant,
    PermissionGuard guard,
    IOptions<ScheduleOptions> schedule,
    TimeProvider clock)
{
    public const int MaxPageSize = 100;

    public async Task<BackgroundSummaryResponse> SummaryAsync(CancellationToken ct)
    {
        await guard.RequireAsync(PermissionCodes.BackgroundJobsView, ct);
        var events = Events();
        var byStatus = await events.GroupBy(x => x.Status).Select(g => new BackgroundStatusCount(g.Key, g.Count())).ToListAsync(ct);
        var since = clock.GetUtcNow().AddHours(-24);
        var recent = events.Where(x => x.Status == OutboxMessageStatuses.Processed && x.ProcessedAt >= since);
        var processed = new { Count = await recent.CountAsync(ct), Average = await recent.AverageAsync(x => (double?)x.DurationMs, ct) };
        var shopId = ShopId();
        var pendingEmails = await db.EmailMessages.CountAsync(x => x.ShopId == shopId && x.Status == EmailMessageStatuses.Pending, ct);
        var failedEmails = await db.EmailMessages.CountAsync(x => x.ShopId == shopId && x.Status == EmailMessageStatuses.Failed, ct);
        var failures = await events.Where(x => x.Status == OutboxMessageStatuses.Failed || x.Status == OutboxMessageStatuses.DeadLetter)
            .OrderByDescending(x => x.LastAttemptAt).Take(10).Select(Map()).ToListAsync(ct);
        return new BackgroundSummaryResponse(await WorkerOnlineAsync(ct), byStatus, processed.Count,
            processed.Average is double average ? (int)Math.Round(average) : null, pendingEmails, failedEmails, failures);
    }

    public async Task<PagedResult<BackgroundEventResponse>> EventsAsync(string? status, string? eventType, int page, int pageSize, CancellationToken ct)
    {
        await guard.RequireAsync(PermissionCodes.BackgroundJobsView, ct);
        var query = Events();
        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!OutboxMessageStatuses.All.Contains(status)) throw new RequestValidationException(nameof(status), "Unknown status.");
            query = query.Where(x => x.Status == status);
        }

        if (!string.IsNullOrWhiteSpace(eventType)) query = query.Where(x => x.EventType == eventType);
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);
        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(x => x.OccurredAt).Skip((page - 1) * pageSize).Take(pageSize).Select(Map()).ToListAsync(ct);
        return new PagedResult<BackgroundEventResponse>(items, page, pageSize, total);
    }

    /// <summary>
    /// Sends a failed or dead-lettered event back to the queue with a fresh set of attempts. Handlers are idempotent,
    /// so a retry never repeats an effect that already happened.
    /// </summary>
    public async Task<BackgroundEventResponse> RetryAsync(Guid outboxMessageId, CancellationToken ct)
    {
        await guard.RequireAsync(PermissionCodes.BackgroundJobsManage, ct);
        var message = await Events().AsTracking().FirstOrDefaultAsync(x => x.OutboxMessageId == outboxMessageId, ct)
            ?? throw new ResourceNotFoundException("Background event not found.");
        if (message.Status is not (OutboxMessageStatuses.Failed or OutboxMessageStatuses.DeadLetter))
            throw new BusinessRuleViolationException("Only failed or dead-lettered events can be retried.", "not_retryable");

        message.Status = OutboxMessageStatuses.Pending;
        message.Attempts = 0;
        message.NextAttemptAt = null;
        message.DeadLetteredAt = null;
        await db.SaveChangesAsync(ct);
        await signal.NotifyAsync(ct);
        return Map().Compile()(message);
    }

    public async Task<SystemBackgroundResponse> SystemAsync(CancellationToken ct)
    {
        await guard.RequireAsync(PermissionCodes.SystemMonitor, ct);
        var aliveSince = AliveSince();
        var workers = await db.WorkerInstances.AsNoTracking().OrderByDescending(x => x.LastSeenAt)
            .Select(x => new WorkerInstanceResponse(x.WorkerId, x.HostName, x.ProcessId, x.StartedAt, x.LastSeenAt, x.LastSeenAt >= aliveSince))
            .ToListAsync(ct);
        var queue = (await store.OutboxStatsAsync(ct)).Select(x => new QueueStatResponse(x.Status, x.EventType, x.Count, x.Oldest, x.MaxAttempts)).ToList();
        var runs = await db.ScheduledJobRuns.AsNoTracking().OrderByDescending(x => x.StartedAt).Take(50)
            .Select(x => new ScheduledJobRunResponse(x.JobName, x.RunKey, x.Status, x.Attempts, x.WorkerId, x.StartedAt, x.FinishedAt, x.DurationMs, x.ItemsProcessed, x.Error))
            .ToListAsync(ct);
        return new SystemBackgroundResponse(workers, queue, runs, jobs.Select(j => j.Name).ToList());
    }

    private IQueryable<OutboxMessage> Events()
    {
        var shopId = ShopId();
        return db.OutboxMessages.AsNoTracking().Where(x => x.ShopId == shopId || x.ShopId == null);
    }

    private async Task<bool> WorkerOnlineAsync(CancellationToken ct)
    {
        var since = AliveSince();
        return await db.WorkerInstances.AsNoTracking().AnyAsync(x => x.LastSeenAt >= since, ct);
    }

    private DateTimeOffset AliveSince() => clock.GetUtcNow().AddSeconds(-3 * Math.Max(5, schedule.Value.HeartbeatSeconds));

    private static System.Linq.Expressions.Expression<Func<OutboxMessage, BackgroundEventResponse>> Map() => x =>
        new BackgroundEventResponse(x.OutboxMessageId, x.EventType, x.Status, x.Attempts, x.LastError, x.OccurredAt, x.LastAttemptAt,
            x.NextAttemptAt, x.ProcessedAt, x.DeadLetteredAt, x.DurationMs);

    private Guid ShopId() => tenant.CurrentShopId ?? throw new PermissionDeniedException("Select a business before performing this action.");
}
