using Microsoft.Extensions.Options;
using Vyapar.Infrastructure.Background;
using Vyapar.Infrastructure.Configuration;

namespace Vyapar.Worker.BackgroundJobs.SystemHealth;

/// <summary>
/// Records that this worker is alive in <c>worker_instances</c>; the API's health check and the system monitor read
/// it. The row is removed on graceful shutdown; a crashed worker's row simply goes stale.
/// </summary>
public sealed partial class WorkerHeartbeatService(
    IServiceScopeFactory scopes,
    WorkerIdentity identity,
    IOptions<ScheduleOptions> options,
    ILogger<WorkerHeartbeatService> logger) : BackgroundService
{
    private readonly DateTimeOffset startedAt = DateTimeOffset.UtcNow;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Max(5, options.Value.HeartbeatSeconds)));
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<BackgroundStore>()
                    .HeartbeatAsync(identity.WorkerId, Environment.MachineName, Environment.ProcessId, startedAt, stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                HeartbeatFailed(logger, ex);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<BackgroundStore>().RemoveWorkerAsync(identity.WorkerId, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            HeartbeatFailed(logger, ex);
        }
    }

    [LoggerMessage(EventId = 2200, Level = LogLevel.Warning, Message = "Could not record the worker heartbeat")]
    private static partial void HeartbeatFailed(ILogger logger, Exception exception);
}
