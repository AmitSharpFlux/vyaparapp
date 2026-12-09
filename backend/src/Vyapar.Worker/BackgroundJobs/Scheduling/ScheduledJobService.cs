using Microsoft.Extensions.Options;
using Vyapar.Infrastructure.Background;
using Vyapar.Infrastructure.Configuration;

namespace Vyapar.Worker.BackgroundJobs.Scheduling;

/// <summary>
/// Checks every <see cref="ScheduleOptions.CheckIntervalSeconds"/> which scheduled jobs are due and runs them through
/// <see cref="ScheduledJobRunner"/>, whose database claim guarantees one run per period across all worker instances.
/// </summary>
public sealed partial class ScheduledJobService(
    ScheduledJobRunner runner,
    TimeProvider clock,
    IOptions<ScheduleOptions> options,
    ILogger<ScheduledJobService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Enabled)
        {
            Disabled(logger);
            return;
        }

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Max(10, options.Value.CheckIntervalSeconds)));
        do
        {
            try
            {
                await runner.RunDueAsync(clock.GetUtcNow(), stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                SchedulerFailed(logger, ex);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    [LoggerMessage(EventId = 2300, Level = LogLevel.Information, Message = "Scheduled jobs are disabled (Worker:Schedule:Enabled is false)")]
    private static partial void Disabled(ILogger logger);

    [LoggerMessage(EventId = 2301, Level = LogLevel.Error, Message = "The scheduler could not check for due jobs; it tries again on the next tick")]
    private static partial void SchedulerFailed(ILogger logger, Exception exception);
}
