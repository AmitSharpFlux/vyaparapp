using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Vyapar.Worker.BackgroundJobs.SystemHealth;

public sealed partial class WorkerHealthMonitorService(
    HealthCheckService healthCheckService,
    ILogger<WorkerHealthMonitorService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        WorkerStarted(logger);

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
        await CheckDependenciesAsync(stoppingToken);

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            await CheckDependenciesAsync(stoppingToken);
        }
    }

    public override Task StopAsync(CancellationToken cancellationToken)
    {
        WorkerStopping(logger);
        return base.StopAsync(cancellationToken);
    }

    private async Task CheckDependenciesAsync(CancellationToken cancellationToken)
    {
        var report = await healthCheckService.CheckHealthAsync(cancellationToken);

        foreach (var dependency in report.Entries)
        {
            if (dependency.Value.Status == HealthStatus.Unhealthy)
            {
                DependencyUnhealthy(logger, dependency.Key, dependency.Value.Description);
            }
            else
            {
                DependencyAvailable(logger, dependency.Key, dependency.Value.Status, dependency.Value.Description);
            }
        }
    }

    [LoggerMessage(EventId = 2000, Level = LogLevel.Information, Message = "Vyapar background worker started")]
    private static partial void WorkerStarted(ILogger logger);

    [LoggerMessage(EventId = 2001, Level = LogLevel.Information, Message = "Vyapar background worker is stopping gracefully")]
    private static partial void WorkerStopping(ILogger logger);

    [LoggerMessage(EventId = 2002, Level = LogLevel.Information, Message = "Dependency {DependencyName} is {DependencyStatus}: {Description}")]
    private static partial void DependencyAvailable(
        ILogger logger,
        string dependencyName,
        HealthStatus dependencyStatus,
        string? description);

    [LoggerMessage(EventId = 2003, Level = LogLevel.Error, Message = "Dependency {DependencyName} is unhealthy: {Description}")]
    private static partial void DependencyUnhealthy(ILogger logger, string dependencyName, string? description);
}
