using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Vyapar.Application.Inventory;
using Vyapar.Domain.Entities.Inventory;
using Vyapar.Infrastructure.Configuration;

namespace Vyapar.Infrastructure.Outbox;

/// <summary>
/// Delivers claimed outbox messages to their handlers. A message is marked processed only after its handler
/// succeeds; a failure is recorded and retried with exponential back-off, and after the attempt limit the message is
/// dead-lettered (kept, with its last error, for inspection and manual retry). Delivery is at-least-once, so handlers
/// must be idempotent. Messages without a handler are completed so they do not block the queue.
/// </summary>
public sealed partial class OutboxDispatcher(
    IOutboxStore store,
    IEnumerable<IOutboxMessageHandler> handlers,
    IOptions<OutboxOptions> options,
    WorkerIdentity identity,
    ILogger<OutboxDispatcher> logger)
{
    private readonly Dictionary<string, IOutboxMessageHandler> byType = handlers.ToDictionary(x => x.EventType, StringComparer.Ordinal);

    /// <summary>Processes one batch; returns how many messages were claimed.</summary>
    public async Task<int> DispatchAsync(int batchSize, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var policy = new OutboxRetryPolicy(Math.Max(1, settings.MaxAttempts), Math.Max(1, settings.RetryBaseDelaySeconds), Math.Max(1, settings.RetryMaxDelaySeconds));
        var messages = await store.ClaimAsync(batchSize, identity.WorkerId, TimeSpan.FromSeconds(Math.Max(10, settings.LeaseSeconds)), policy.MaxAttempts, cancellationToken);
        foreach (var message in messages)
        {
            var timer = Stopwatch.StartNew();
            try
            {
                if (byType.TryGetValue(message.EventType, out var handler))
                    await handler.HandleAsync(message, cancellationToken);
                else
                    NoHandler(logger, message.EventType, message.OutboxMessageId);
                var durationMs = (int)Math.Min(int.MaxValue, timer.ElapsedMilliseconds);
                if (await store.MarkProcessedAsync(message.OutboxMessageId, identity.WorkerId, durationMs, CancellationToken.None))
                    Processed(logger, message.EventType, message.OutboxMessageId, message.TenantId, message.Attempts, durationMs);
                else
                    LeaseLost(logger, message.EventType, message.OutboxMessageId);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                var status = await store.MarkFailedAsync(message.OutboxMessageId, identity.WorkerId, $"{ex.GetType().Name}: {ex.Message}", policy, CancellationToken.None);
                if (status == OutboxMessageStatuses.DeadLetter)
                    DeadLettered(logger, ex, message.EventType, message.OutboxMessageId, message.TenantId, message.Attempts);
                else
                    HandlerFailed(logger, ex, message.EventType, message.OutboxMessageId, message.TenantId, message.Attempts, policy.MaxAttempts);
            }
        }

        return messages.Count;
    }

    [LoggerMessage(EventId = 3000, Level = LogLevel.Warning, Message = "No outbox handler for {EventType}; message {OutboxMessageId} completed")]
    private static partial void NoHandler(ILogger logger, string eventType, Guid outboxMessageId);

    [LoggerMessage(EventId = 3001, Level = LogLevel.Warning, Message = "Outbox handler for {EventType} failed on message {OutboxMessageId} (tenant {TenantId}, attempt {Attempt} of {MaxAttempts}); it will be retried")]
    private static partial void HandlerFailed(ILogger logger, Exception exception, string eventType, Guid outboxMessageId, Guid tenantId, int attempt, int maxAttempts);

    [LoggerMessage(EventId = 3002, Level = LogLevel.Error, Message = "Outbox message {OutboxMessageId} ({EventType}, tenant {TenantId}) failed {Attempt} times and was moved to the dead-letter state")]
    private static partial void DeadLettered(ILogger logger, Exception exception, string eventType, Guid outboxMessageId, Guid tenantId, int attempt);

    [LoggerMessage(EventId = 3003, Level = LogLevel.Information, Message = "Outbox message {OutboxMessageId} ({EventType}, tenant {TenantId}) processed on attempt {Attempt} in {DurationMs} ms")]
    private static partial void Processed(ILogger logger, string eventType, Guid outboxMessageId, Guid tenantId, int attempt, int durationMs);

    [LoggerMessage(EventId = 3004, Level = LogLevel.Warning, Message = "Outbox message {OutboxMessageId} ({EventType}) finished after its lease ran out; another worker owns it now")]
    private static partial void LeaseLost(ILogger logger, string eventType, Guid outboxMessageId);
}
