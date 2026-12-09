using Microsoft.Extensions.Options;
using StackExchange.Redis;
using Vyapar.Infrastructure.Configuration;
using Vyapar.Infrastructure.Outbox;

namespace Vyapar.Worker.BackgroundJobs.Outbox;

/// <summary>
/// Drives the transactional outbox. <see cref="OutboxOptions.Concurrency"/> loops each claim a batch (claims use
/// SKIP LOCKED, so loops and worker instances never share a message), drain while batches come back full, and then
/// wait for the next poll or for a Redis wake-up published when the API commits new messages. Redis is optional:
/// if it is down the loops simply poll, and the subscription is re-established when it returns.
/// </summary>
public sealed partial class OutboxDispatcherService(
    IServiceScopeFactory scopes,
    RedisConnectionProvider redis,
    IOptions<OutboxOptions> options,
    ILogger<OutboxDispatcherService> logger) : BackgroundService
{
    private readonly SemaphoreSlim wake = new(0, int.MaxValue);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        var loops = Enumerable.Range(0, Math.Max(1, settings.Concurrency)).Select(_ => LoopAsync(settings, stoppingToken)).ToList();
        loops.Add(SubscribeAsync(stoppingToken));
        await Task.WhenAll(loops);
    }

    private async Task LoopAsync(OutboxOptions settings, CancellationToken stoppingToken)
    {
        var batchSize = Math.Max(1, settings.BatchSize);
        var poll = TimeSpan.FromSeconds(Math.Max(1, settings.PollIntervalSeconds));
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                int claimed;
                do
                {
                    await using var scope = scopes.CreateAsyncScope();
                    claimed = await scope.ServiceProvider.GetRequiredService<OutboxDispatcher>().DispatchAsync(batchSize, stoppingToken);
                }
                while (claimed == batchSize && !stoppingToken.IsCancellationRequested);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // PostgreSQL unavailable or similar: nothing is lost (messages stay pending); try again after the poll delay.
                DispatchFailed(logger, ex);
            }

            try
            {
                await wake.WaitAsync(poll, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private async Task SubscribeAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var connection = await redis.GetAsync();
                await connection.GetSubscriber().SubscribeAsync(RedisChannel.Literal(redis.Channel(RedisOutboxSignal.ChannelName)), (_, _) =>
                {
                    if (wake.CurrentCount < 16) wake.Release();
                });
                Subscribed(logger);
                // The multiplexer re-subscribes by itself after reconnects; just stay alive until shutdown.
                await Task.Delay(Timeout.Infinite, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex) when (ex is RedisException or TimeoutException or InvalidOperationException)
            {
                SubscribeFailed(logger, ex);
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }
    }

    public override void Dispose()
    {
        wake.Dispose();
        base.Dispose();
    }

    [LoggerMessage(EventId = 2100, Level = LogLevel.Error, Message = "Outbox dispatch failed; retrying after the poll interval")]
    private static partial void DispatchFailed(ILogger logger, Exception exception);

    [LoggerMessage(EventId = 2101, Level = LogLevel.Information, Message = "Subscribed to outbox wake-up signals on Redis")]
    private static partial void Subscribed(ILogger logger);

    [LoggerMessage(EventId = 2102, Level = LogLevel.Warning, Message = "Could not subscribe to outbox wake-up signals; polling only, retrying in 30 seconds")]
    private static partial void SubscribeFailed(ILogger logger, Exception exception);
}
