using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Vyapar.Infrastructure.Configuration;
using Vyapar.Infrastructure.Persistence;

namespace Vyapar.Infrastructure.HealthChecks;

/// <summary>
/// Reports whether a background worker has sent a heartbeat recently (three heartbeat intervals). Degraded, never
/// unhealthy: the API keeps serving without a worker; outbox messages and jobs simply wait until one is back.
/// </summary>
public sealed class WorkerHeartbeatHealthCheck(VyaparDbContext db, IOptions<ScheduleOptions> options, TimeProvider clock) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            var since = clock.GetUtcNow().AddSeconds(-3 * Math.Max(5, options.Value.HeartbeatSeconds));
            var alive = await db.WorkerInstances.AsNoTracking().CountAsync(x => x.LastSeenAt >= since, cancellationToken);
            var data = new Dictionary<string, object> { ["activeWorkers"] = alive };
            return alive > 0
                ? HealthCheckResult.Healthy($"{alive} background worker(s) active", data)
                : HealthCheckResult.Degraded("No background worker heartbeat; background work is queued until a worker runs", data: data);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return HealthCheckResult.Degraded("Worker heartbeats could not be read", exception);
        }
    }
}
