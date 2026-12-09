using System.Data.Common;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StackExchange.Redis;
using Vyapar.Application.Inventory;
using Vyapar.Domain.Entities.Inventory;
using Vyapar.Domain.Entities.Orders;
using Vyapar.Domain.Entities.Returns;
using Vyapar.Infrastructure.Caching;
using Vyapar.Infrastructure.Configuration;

namespace Vyapar.Infrastructure.Outbox;

/// <summary>Payloads of the business events written to the outbox. Small: handlers read current details themselves.</summary>
public static class OutboxPayloads
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public sealed record OrderStatusChanged(Guid OrderId, Guid OrderStatusHistoryId, string? PreviousStatus, string NewStatus, Guid ChangedByUserId, string? Remark);

    public sealed record FulfillmentUpdated(Guid OrderId, Guid OrderFulfillmentId, int FulfillmentNumber, string Status, Guid? ActedByUserId);

    public sealed record ReturnDecided(Guid SalesReturnId, Guid SalesReturnApprovalId, string Action, string? PreviousStatus, string NewStatus, Guid ActedByUserId, string? Remark);

    public sealed record LowStock(Guid InventoryStockId, Guid ProductSkuId, Guid WarehouseId, decimal AvailableQuantity, decimal MinimumQuantity);

    public sealed record PaymentRecorded(Guid PaymentId, Guid CustomerId, decimal Amount, string CurrencyCode, Guid RecordedByUserId);

    /// <summary>A shop announcement: the text is the event (nothing to read back), sent to everyone who can see the shop.</summary>
    public sealed record Announcement(Guid AnnouncementId, string Title, string Message, string? Link, Guid SentByUserId);
}

/// <summary>
/// Writes business events to the outbox in the same SaveChanges, and therefore the same database transaction, as the
/// change that caused them: an order status history row, a fulfillment created or changing status, a return approval
/// step, a payment recorded. If the transaction rolls back the event is gone with it; if it commits the event is durable in PostgreSQL even
/// when Redis or the worker is down. Each event has an idempotency key, unique per tenant, so it is never enqueued twice.
/// After commit the worker is woken through Redis (best effort).
/// </summary>
public sealed class OutboxEventInterceptor(IOutboxSignal signal) : SaveChangesInterceptor, IDbTransactionInterceptor
{
    private bool pendingSignal;

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        if (eventData.Context is DbContext context) Capture(context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        if (eventData.Context is DbContext context) Capture(context);
        return ValueTask.FromResult(result);
    }

    public override async ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        if (eventData.Context?.Database.CurrentTransaction is null) await SignalAsync(cancellationToken);
        return result;
    }

    public async Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default) =>
        await SignalAsync(cancellationToken);

    public void TransactionRolledBack(DbTransaction transaction, TransactionEndEventData eventData) => pendingSignal = false;

    public Task TransactionRolledBackAsync(DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        pendingSignal = false;
        return Task.CompletedTask;
    }

    private void Capture(DbContext context)
    {
        var events = new List<OutboxMessage>();
        foreach (var entry in context.ChangeTracker.Entries())
        {
            switch (entry.Entity)
            {
                case OrderStatusHistory history when entry.State == EntityState.Added:
                    events.Add(Event(history.TenantId, history.ShopId, OutboxEventTypes.OrderStatusChanged, $"order-status:{history.OrderStatusHistoryId:N}",
                        new OutboxPayloads.OrderStatusChanged(history.OrderId, history.OrderStatusHistoryId, history.PreviousStatus, history.NewStatus, history.ChangedByUserId, history.Remark)));
                    break;
                case OrderFulfillment fulfillment when entry.State == EntityState.Added || StatusChanged(entry):
                    events.Add(Event(fulfillment.TenantId, fulfillment.ShopId, OutboxEventTypes.FulfillmentUpdated, $"fulfillment:{fulfillment.OrderFulfillmentId:N}:{fulfillment.Status}",
                        new OutboxPayloads.FulfillmentUpdated(fulfillment.OrderId, fulfillment.OrderFulfillmentId, fulfillment.FulfillmentNumber, fulfillment.Status,
                            fulfillment.HandledByUserId ?? fulfillment.CancelledByUserId ?? fulfillment.CreatedByUserId)));
                    break;
                case SalesReturnApproval approval when entry.State == EntityState.Added:
                    events.Add(Event(approval.TenantId, approval.ShopId, OutboxEventTypes.ReturnDecided, $"return-approval:{approval.SalesReturnApprovalId:N}",
                        new OutboxPayloads.ReturnDecided(approval.SalesReturnId, approval.SalesReturnApprovalId, approval.Action, approval.PreviousStatus, approval.NewStatus, approval.ActedByUserId, approval.Remark)));
                    break;
                case Vyapar.Domain.Entities.Billing.Payment payment when entry.State == EntityState.Added:
                    events.Add(Event(payment.TenantId, payment.ShopId, OutboxEventTypes.PaymentRecorded, $"payment:{payment.PaymentId:N}",
                        new OutboxPayloads.PaymentRecorded(payment.PaymentId, payment.CustomerId, payment.Amount, payment.CurrencyCode, payment.RecordedByUserId)));
                    break;
                case OutboxMessage when entry.State == EntityState.Added:
                    pendingSignal = true;
                    break;
            }
        }

        if (events.Count == 0) return;
        context.AddRange(events);
        pendingSignal = true;
    }

    private static bool StatusChanged(EntityEntry entry) =>
        entry.State == EntityState.Modified && entry.Property(nameof(OrderFulfillment.Status)).IsModified
        && !Equals(entry.Property(nameof(OrderFulfillment.Status)).OriginalValue, entry.Property(nameof(OrderFulfillment.Status)).CurrentValue);

    private static OutboxMessage Event<T>(Guid tenantId, Guid shopId, string type, string key, T payload) => new()
    {
        TenantId = tenantId,
        ShopId = shopId,
        EventType = type,
        IdempotencyKey = key,
        Payload = JsonSerializer.Serialize(payload, OutboxPayloads.Json),
    };

    private async Task SignalAsync(CancellationToken cancellationToken)
    {
        if (!pendingSignal) return;
        pendingSignal = false;
        await signal.NotifyAsync(cancellationToken);
    }
}

/// <summary>One lazily created Redis connection for publish/subscribe (the cache uses its own). Never blocks start-up.</summary>
public sealed class RedisConnectionProvider(IOptions<RedisOptions> options) : IAsyncDisposable
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private ConnectionMultiplexer? connection;

    public string Channel(string name) => $"{options.Value.ChannelPrefix}{name}";

    public async Task<ConnectionMultiplexer> GetAsync()
    {
        if (connection is not null) return connection;
        await gate.WaitAsync();
        try
        {
            if (connection is not null) return connection;
            var configuration = ConfigurationOptions.Parse(options.Value.Configuration);
            configuration.AbortOnConnectFail = false;
            configuration.ConnectTimeout = 1500;
            configuration.SyncTimeout = 1500;
            connection = await ConnectionMultiplexer.ConnectAsync(configuration);
            return connection;
        }
        finally
        {
            gate.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (connection is not null) await connection.DisposeAsync();
        gate.Dispose();
    }
}

/// <summary>
/// Publishes a wake-up on Redis after outbox messages commit. Redis only speeds delivery up: the messages themselves
/// live in PostgreSQL, and the worker polls as well, so a lost signal or a Redis outage only adds the poll delay.
/// </summary>
public sealed partial class RedisOutboxSignal(RedisConnectionProvider redis, IOptions<CachingOptions> options, TimeProvider clock, ILogger<RedisOutboxSignal> logger) : IOutboxSignal
{
    public const string ChannelName = "outbox:signal";

    // Its own breaker: the signal uses a separate connection, so its failures must not switch the cache off (or back).
    private readonly CacheAvailability availability = new(options, clock);

    public async Task NotifyAsync(CancellationToken cancellationToken)
    {
        if (!availability.IsAvailable) return;
        try
        {
            var connection = await redis.GetAsync();
            if (!connection.IsConnected) return;
            await connection.GetSubscriber().PublishAsync(RedisChannel.Literal(redis.Channel(ChannelName)), "1", CommandFlags.FireAndForget);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            if (availability.ReportFailure()) SignalFailed(logger, ex);
        }
    }

    [LoggerMessage(EventId = 3010, Level = LogLevel.Warning, Message = "Could not publish the outbox wake-up signal; the worker will pick the messages up on its next poll")]
    private static partial void SignalFailed(ILogger logger, Exception exception);
}
