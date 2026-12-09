using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Vyapar.Application.Common.Interfaces;
using Vyapar.Application.Inventory;
using Vyapar.Application.Notifications;
using Vyapar.Domain.Entities.Inventory;
using Vyapar.Domain.Entities.Notifications;
using Vyapar.Domain.Entities.Orders;
using Vyapar.Domain.Entities.Returns;
using Vyapar.Infrastructure.Outbox;
using Vyapar.Infrastructure.Persistence;

namespace Vyapar.Infrastructure.Notifications;

/// <summary>
/// Runs background work for one tenant and shop: a fresh DI scope bound to that tenant (so EF filters and
/// row-level security apply exactly as in the API), one transaction for the work, and, after it commits, delivery of
/// the e-mails it queued. Background work acts as the system user (<see cref="SystemUserId"/>).
/// </summary>
public sealed class TenantWorkRunner(IServiceScopeFactory scopes)
{
    public static readonly Guid SystemUserId = Guid.Empty;

    public async Task<T> RunAsync<T>(Guid tenantId, Guid shopId, Func<IServiceProvider, CancellationToken, Task<T>> work, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(work);
        await using var scope = scopes.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantContextInitializer>().Initialize(tenantId, SystemUserId, shopId);
        var db = scope.ServiceProvider.GetRequiredService<VyaparDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var result = await work(scope.ServiceProvider, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return result;
    }

    /// <summary>Builds and publishes notifications in one transaction, then sends their e-mails.</summary>
    public async Task<NotificationPublishResult> PublishAsync(
        Guid tenantId, Guid shopId,
        Func<VyaparDbContext, CancellationToken, Task<IReadOnlyList<NotificationRequest>>> build,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(build);
        var sources = new List<string>();
        var total = await RunAsync(tenantId, shopId, async (services, ct) =>
        {
            var publisher = services.GetRequiredService<INotificationService>();
            int inApp = 0, emails = 0;
            foreach (var request in await build(services.GetRequiredService<VyaparDbContext>(), ct))
            {
                var result = await publisher.PublishAsync(request, ct);
                (inApp, emails) = (inApp + result.InApp, emails + result.Emails);
                sources.Add(request.SourceKey);
            }

            return new NotificationPublishResult(inApp, emails);
        }, cancellationToken);

        if (sources.Count > 0) await DeliverAsync(tenantId, shopId, sources, cancellationToken);
        return total;
    }

    /// <summary>
    /// After commit: pushes the new notifications of the given sources to the recipients' browsers and sends their
    /// queued e-mails (all pending ones when null). Both are attempted even if one fails; a failure is rethrown so the
    /// event is retried, and neither channel ever sends the same message twice.
    /// </summary>
    public async Task DeliverAsync(Guid tenantId, Guid shopId, IReadOnlyCollection<string>? sources, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantContextInitializer>().Initialize(tenantId, SystemUserId, shopId);
        Exception? pushFailure = null;
        try
        {
            await scope.ServiceProvider.GetRequiredService<IPushDeliveryService>().SendPendingAsync(sources, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            pushFailure = ex;
        }

        await scope.ServiceProvider.GetRequiredService<IEmailDeliveryService>().SendPendingAsync(sources, cancellationToken);
        if (pushFailure is not null) throw new InvalidOperationException("Push delivery failed; it will be retried.", pushFailure);
    }
}

internal static class NotificationText
{
    public static string Label(string code) =>
        string.IsNullOrEmpty(code) ? code : char.ToUpper(code[0], CultureInfo.InvariantCulture) + code[1..].Replace('_', ' ');

    public static T Payload<T>(OutboxMessage message) =>
        JsonSerializer.Deserialize<T>(message.Payload, OutboxPayloads.Json) ?? throw new InvalidOperationException($"Empty {message.EventType} payload.");

    public static Guid Shop(OutboxMessage message) => message.ShopId ?? throw new InvalidOperationException($"{message.EventType} needs a shop.");

    private static readonly CultureInfo India = CultureInfo.GetCultureInfo("en-IN");

    public static string Money(decimal amount) => "₹" + amount.ToString("N2", India);

    public static string Quantity(decimal value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    public static NotificationTemplate Template(string key, params (string Name, string? Value)[] args) =>
        new(key, args.Where(a => a.Value is not null).ToDictionary(a => a.Name, a => a.Value!, StringComparer.Ordinal));
}

/// <summary>Order status updates: the order's creator hears about every change; confirmers hear about orders waiting for them.</summary>
public sealed class OrderStatusNotificationHandler(TenantWorkRunner runner) : IOutboxMessageHandler
{
    public string EventType => OutboxEventTypes.OrderStatusChanged;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var change = NotificationText.Payload<OutboxPayloads.OrderStatusChanged>(message);
        if (change.NewStatus == OrderStatusCodes.Draft) return;
        await runner.PublishAsync(message.TenantId, NotificationText.Shop(message), async (db, ct) =>
        {
            var order = await db.Orders.Where(o => o.OrderId == change.OrderId)
                .Select(o => new { o.OrderNumber, o.IsBulkOrder, o.CreatedByUserId, Customer = db.Customers.Where(c => c.CustomerId == o.CustomerId).Select(c => c.CustomerName).FirstOrDefault() })
                .FirstOrDefaultAsync(ct);
            if (order is null) return [];
            var waiting = change.NewStatus == OrderStatusCodes.PendingConfirmation;
            return
            [
                new NotificationRequest(
                    NotificationText.Shop(message),
                    NotificationCategories.OrderStatus,
                    waiting ? $"{order.OrderNumber} needs confirmation" : $"{order.OrderNumber} is {NotificationText.Label(change.NewStatus).ToLowerInvariant()}",
                    $"{(order.IsBulkOrder ? "Bulk order" : "Order")} {order.OrderNumber} for {order.Customer} moved from {NotificationText.Label(change.PreviousStatus ?? "new")} to {NotificationText.Label(change.NewStatus)}."
                        + (string.IsNullOrWhiteSpace(change.Remark) ? string.Empty : $" Remark: {change.Remark}"),
                    order.IsBulkOrder ? $"/orders/bulk/{change.OrderId}" : $"/orders/{change.OrderId}",
                    $"order-status:{change.OrderStatusHistoryId:N}",
                    waiting ? ["orders.confirm"] : [],
                    [order.CreatedByUserId],
                    change.ChangedByUserId,
                    Template: NotificationText.Template(waiting ? NotificationTemplateKeys.OrderWaiting : NotificationTemplateKeys.OrderStatus,
                        ("order", order.OrderNumber), ("customer", order.Customer), ("from", "@" + (change.PreviousStatus ?? "new")), ("to", "@" + change.NewStatus),
                        ("remark", string.IsNullOrWhiteSpace(change.Remark) ? null : change.Remark))),
            ];
        }, cancellationToken);
    }
}

/// <summary>Bulk fulfillment updates for the people who manage bulk orders and the order's creator.</summary>
public sealed class FulfillmentNotificationHandler(TenantWorkRunner runner) : IOutboxMessageHandler
{
    public string EventType => OutboxEventTypes.FulfillmentUpdated;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var change = NotificationText.Payload<OutboxPayloads.FulfillmentUpdated>(message);
        await runner.PublishAsync(message.TenantId, NotificationText.Shop(message), async (db, ct) =>
        {
            var order = await db.Orders.Where(o => o.OrderId == change.OrderId && o.IsBulkOrder)
                .Select(o => new { o.OrderNumber, o.CreatedByUserId, Customer = db.Customers.Where(c => c.CustomerId == o.CustomerId).Select(c => c.CustomerName).FirstOrDefault() })
                .FirstOrDefaultAsync(ct);
            if (order is null) return [];
            return
            [
                new NotificationRequest(
                    NotificationText.Shop(message),
                    NotificationCategories.BulkFulfillment,
                    $"{order.OrderNumber} fulfillment #{change.FulfillmentNumber}: {NotificationText.Label(change.Status).ToLowerInvariant()}",
                    $"Fulfillment #{change.FulfillmentNumber} of bulk order {order.OrderNumber} for {order.Customer} is now {NotificationText.Label(change.Status)}.",
                    $"/orders/bulk/{change.OrderId}",
                    $"fulfillment:{change.OrderFulfillmentId:N}:{change.Status}",
                    ["bulk_orders.manage"],
                    [order.CreatedByUserId],
                    change.ActedByUserId,
                    Template: NotificationText.Template(NotificationTemplateKeys.Fulfillment,
                        ("order", order.OrderNumber), ("customer", order.Customer), ("number", change.FulfillmentNumber.ToString(CultureInfo.InvariantCulture)), ("status", "@" + change.Status))),
            ];
        }, cancellationToken);
    }
}

/// <summary>Return approvals: approvers hear about returns waiting for them; the person who raised a return hears the decision.</summary>
public sealed class ReturnDecisionNotificationHandler(TenantWorkRunner runner) : IOutboxMessageHandler
{
    public string EventType => OutboxEventTypes.ReturnDecided;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var change = NotificationText.Payload<OutboxPayloads.ReturnDecided>(message);
        if (change.NewStatus == SalesReturnStatuses.Draft) return;
        await runner.PublishAsync(message.TenantId, NotificationText.Shop(message), async (db, ct) =>
        {
            var salesReturn = await db.SalesReturns.Where(r => r.SalesReturnId == change.SalesReturnId)
                .Select(r => new { r.ReturnNumber, r.CustomerNameSnapshot, r.CreatedByUserId, r.TotalAmount })
                .FirstOrDefaultAsync(ct);
            if (salesReturn is null) return [];
            var waiting = change.NewStatus == SalesReturnStatuses.PendingApproval;
            return
            [
                new NotificationRequest(
                    NotificationText.Shop(message),
                    NotificationCategories.ReturnDecision,
                    waiting ? $"Return {salesReturn.ReturnNumber} needs approval" : $"Return {salesReturn.ReturnNumber} {NotificationText.Label(change.NewStatus).ToLowerInvariant()}",
                    $"Return {salesReturn.ReturnNumber} from {salesReturn.CustomerNameSnapshot} (₹{salesReturn.TotalAmount.ToString("N2", CultureInfo.GetCultureInfo("en-IN"))}) is now {NotificationText.Label(change.NewStatus)}."
                        + (string.IsNullOrWhiteSpace(change.Remark) ? string.Empty : $" Remark: {change.Remark}"),
                    $"/returns/{change.SalesReturnId}",
                    $"return-approval:{change.SalesReturnApprovalId:N}",
                    waiting ? ["returns.approve"] : [],
                    waiting ? null : [salesReturn.CreatedByUserId],
                    change.ActedByUserId,
                    Template: NotificationText.Template(waiting ? NotificationTemplateKeys.ReturnWaiting : NotificationTemplateKeys.ReturnDecided,
                        ("number", salesReturn.ReturnNumber), ("customer", salesReturn.CustomerNameSnapshot), ("amount", NotificationText.Money(salesReturn.TotalAmount)),
                        ("status", "@" + change.NewStatus), ("remark", string.IsNullOrWhiteSpace(change.Remark) ? null : change.Remark))),
            ];
        }, cancellationToken);
    }
}

/// <summary>Low-stock alerts for the people who manage stock, one per crossing of the minimum.</summary>
public sealed class LowStockOutboxHandler(TenantWorkRunner runner) : IOutboxMessageHandler
{
    public string EventType => OutboxEventTypes.LowStock;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var alert = NotificationText.Payload<OutboxPayloads.LowStock>(message);
        await runner.PublishAsync(message.TenantId, NotificationText.Shop(message), async (db, ct) =>
        {
            var sku = await db.ProductSkus.Where(s => s.ProductSkuId == alert.ProductSkuId)
                .Select(s => new { s.SkuCode, s.Product.ProductName }).FirstOrDefaultAsync(ct);
            var warehouse = await db.Warehouses.Where(w => w.WarehouseId == alert.WarehouseId).Select(w => w.WarehouseName).FirstOrDefaultAsync(ct);
            if (sku is null) return [];
            return
            [
                new NotificationRequest(
                    NotificationText.Shop(message),
                    NotificationCategories.LowStock,
                    $"Low stock: {sku.SkuCode}",
                    $"{sku.ProductName} ({sku.SkuCode}) at {warehouse} is down to {alert.AvailableQuantity:0.###}, at or below the minimum of {alert.MinimumQuantity:0.###}.",
                    "/inventory/low-stock",
                    $"low-stock:{message.OutboxMessageId:N}",
                    ["inventory.manage"],
                    Template: NotificationText.Template(NotificationTemplateKeys.LowStock,
                        ("sku", sku.SkuCode), ("product", sku.ProductName), ("warehouse", warehouse),
                        ("available", NotificationText.Quantity(alert.AvailableQuantity)), ("minimum", NotificationText.Quantity(alert.MinimumQuantity)))),
            ];
        }, cancellationToken);
    }
}

/// <summary>Payments received: the people who can see payments hear about each one, except whoever recorded it.</summary>
public sealed class PaymentReceivedNotificationHandler(TenantWorkRunner runner) : IOutboxMessageHandler
{
    public string EventType => OutboxEventTypes.PaymentRecorded;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var payment = NotificationText.Payload<OutboxPayloads.PaymentRecorded>(message);
        await runner.PublishAsync(message.TenantId, NotificationText.Shop(message), async (db, ct) =>
        {
            var detail = await db.Payments.Where(p => p.PaymentId == payment.PaymentId)
                .Select(p => new { p.PaymentNumber, p.MethodNameSnapshot, p.Status, Customer = db.Customers.Where(c => c.CustomerId == p.CustomerId).Select(c => c.CustomerName).FirstOrDefault() })
                .FirstOrDefaultAsync(ct);
            if (detail is null) return [];
            var amount = NotificationText.Money(payment.Amount);
            return
            [
                new NotificationRequest(
                    NotificationText.Shop(message),
                    NotificationCategories.PaymentReceived,
                    $"Payment {detail.PaymentNumber} received",
                    $"{amount} received from {detail.Customer} by {detail.MethodNameSnapshot}.",
                    $"/payments/{payment.PaymentId}",
                    $"payment:{payment.PaymentId:N}",
                    ["payments.view"],
                    ExcludeUserId: payment.RecordedByUserId,
                    Template: NotificationText.Template(NotificationTemplateKeys.PaymentReceived,
                        ("number", detail.PaymentNumber), ("customer", detail.Customer), ("amount", amount), ("method", detail.MethodNameSnapshot))),
            ];
        }, cancellationToken);
    }
}

/// <summary>Shop announcements: written by a manager, shown to everyone who can see the shop (the sender included).</summary>
public sealed class AnnouncementNotificationHandler(TenantWorkRunner runner) : IOutboxMessageHandler
{
    public string EventType => OutboxEventTypes.Announcement;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var announcement = NotificationText.Payload<OutboxPayloads.Announcement>(message);
        await runner.PublishAsync(message.TenantId, NotificationText.Shop(message), (_, _) => Task.FromResult<IReadOnlyList<NotificationRequest>>(
        [
            new NotificationRequest(
                NotificationText.Shop(message),
                NotificationCategories.Announcement,
                announcement.Title,
                announcement.Message,
                announcement.Link,
                $"announcement:{announcement.AnnouncementId:N}",
                ["shops.view"],
                [announcement.SentByUserId]),
        ]), cancellationToken);
    }
}
