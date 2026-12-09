using System.Text.Json;
using Vyapar.Api.Modules.Authorization;
using Vyapar.Api.Modules.Orders.DTOs;
using Vyapar.Application.Common.Exceptions;
using Vyapar.Application.Common.Interfaces;
using Vyapar.Application.Orders;
using Vyapar.Domain.Entities.Orders;

namespace Vyapar.Api.Modules.Orders;

public sealed class OrderFulfillmentService(
    IOrderRepository orders,
    PermissionGuard guard,
    ITenantContext tenant,
    TimeProvider clock,
    BulkOrderService bulkOrders,
    Inventory.OrderInventoryService stock)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<OrderFulfillmentResponse> ScheduleAsync(
        Guid orderId, ScheduleOrderFulfillmentRequest request, CancellationToken ct)
    {
        await guard.RequireAsync(PermissionCodes.OrdersUpdate, ct);
        ArgumentNullException.ThrowIfNull(request);
        await using var transaction = await orders.BeginTransactionAsync(ct);
        var order = await LockAndGetAsync(orderId, ct);
        EnsureCanFulfill(order);
        if (order.FulfillmentType != request.FulfillmentType)
            throw new RequestValidationException(nameof(request.FulfillmentType), "Fulfillment type must match the confirmed order.");
        ValidateScheduleDate(request.ScheduledDate);
        ValidateUniqueItems(request.Items.Select(x => x.OrderItemId));

        var lines = ResolvePlan(order, request.Items.Select(x => (x.OrderItemId, x.PlannedQuantity)).ToList());
        var now = clock.GetUtcNow();
        var fulfillment = new OrderFulfillment
        {
            TenantId = order.TenantId,
            ShopId = order.ShopId,
            OrderId = order.OrderId,
            FulfillmentNumber = order.Fulfillments.Count == 0 ? 1 : order.Fulfillments.Max(x => x.FulfillmentNumber) + 1,
            ScheduledDate = request.ScheduledDate,
            FulfillmentType = order.FulfillmentType,
            Status = request.ScheduledDate is null ? OrderFulfillmentStatuses.Pending : OrderFulfillmentStatuses.Scheduled,
            CreatedByUserId = tenant.CurrentUserId!.Value,
            Notes = Clean(request.Notes),
            CreatedAt = now,
            UpdatedAt = now,
        };
        foreach (var (item, quantity) in lines)
            fulfillment.Items.Add(CreateFulfillmentItem(order, fulfillment, item, quantity, 0m, now));
        orders.Add(fulfillment);
        await orders.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return Map(fulfillment, order.Items.ToDictionary(x => x.OrderItemId));
    }

    public async Task<OrderFulfillmentResponse> UpdateAsync(
        Guid orderId, Guid fulfillmentId, UpdateOrderFulfillmentRequest request, CancellationToken ct)
    {
        await guard.RequireAsync(PermissionCodes.OrdersUpdate, ct);
        ArgumentNullException.ThrowIfNull(request);
        await using var transaction = await orders.BeginTransactionAsync(ct);
        var order = await LockAndGetAsync(orderId, ct);
        EnsureCanFulfill(order);
        var fulfillment = RequireFulfillment(order, fulfillmentId);
        if (fulfillment.Status is not (OrderFulfillmentStatuses.Pending or OrderFulfillmentStatuses.Scheduled))
            throw new BusinessRuleViolationException("Only a pending or scheduled fulfillment can be edited.", "fulfillment_not_editable");
        ValidateScheduleDate(request.ScheduledDate);
        if (request.Items is not null)
        {
            ValidateUniqueItems(request.Items.Select(x => x.OrderItemId));
            var lines = ResolvePlan(order, request.Items.Select(x => (x.OrderItemId, x.PlannedQuantity)).ToList(), fulfillmentId);
            var existingByItemId = fulfillment.Items.ToDictionary(x => x.OrderItemId);
            var requestedItemIds = lines.Select(x => x.Item.OrderItemId).ToHashSet();
            foreach (var removed in fulfillment.Items.Where(x => !requestedItemIds.Contains(x.OrderItemId)).ToList())
                fulfillment.Items.Remove(removed);
            foreach (var (item, quantity) in lines)
            {
                if (existingByItemId.TryGetValue(item.OrderItemId, out var existingItem))
                {
                    existingItem.PlannedQuantity = quantity;
                    continue;
                }
                fulfillment.Items.Add(CreateFulfillmentItem(order, fulfillment, item, quantity, 0m, clock.GetUtcNow()));
            }
        }
        fulfillment.ScheduledDate = request.ScheduledDate;
        fulfillment.Status = request.ScheduledDate is null ? OrderFulfillmentStatuses.Pending : OrderFulfillmentStatuses.Scheduled;
        fulfillment.Notes = Clean(request.Notes);
        fulfillment.UpdatedAt = clock.GetUtcNow();
        await orders.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return Map(fulfillment, order.Items.ToDictionary(x => x.OrderItemId));
    }

    public async Task<OrderFulfillmentResponse> StartAsync(Guid orderId, Guid fulfillmentId, CancellationToken ct)
    {
        await guard.RequireAsync(PermissionCodes.OrdersUpdate, ct);
        await using var transaction = await orders.BeginTransactionAsync(ct);
        var order = await LockAndGetAsync(orderId, ct);
        EnsureCanFulfill(order);
        var fulfillment = RequireFulfillment(order, fulfillmentId);
        if (fulfillment.Status is not (OrderFulfillmentStatuses.Pending or OrderFulfillmentStatuses.Scheduled))
            throw new BusinessRuleViolationException("Only a pending or scheduled fulfillment can be started.", "invalid_fulfillment_transition");
        if (fulfillment.ScheduledDate is DateOnly date && date > DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime))
            throw new BusinessRuleViolationException("This fulfillment is not scheduled to start yet.", "fulfillment_not_due");
        fulfillment.Status = OrderFulfillmentStatuses.InProgress;
        fulfillment.HandledByUserId = tenant.CurrentUserId!.Value;
        fulfillment.UpdatedAt = clock.GetUtcNow();
        await orders.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return Map(fulfillment, order.Items.ToDictionary(x => x.OrderItemId));
    }

    public async Task<OrderFulfillmentResponse> RecordAsync(
        Guid orderId, Guid fulfillmentId, RecordOrderFulfillmentRequest request, CancellationToken ct)
    {
        await guard.RequireAsync(PermissionCodes.OrdersUpdate, ct);
        ArgumentNullException.ThrowIfNull(request);
        await using var transaction = await orders.BeginTransactionAsync(ct);
        var order = await LockAndGetAsync(orderId, ct);
        EnsureCanFulfill(order);
        var fulfillment = RequireFulfillment(order, fulfillmentId);
        if (fulfillment.Status is not (OrderFulfillmentStatuses.Pending or OrderFulfillmentStatuses.Scheduled or OrderFulfillmentStatuses.InProgress))
            throw new BusinessRuleViolationException("This fulfillment can no longer be recorded.", "fulfillment_not_recordable");
        if (request.FulfilledDate > DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime))
            throw new RequestValidationException(nameof(request.FulfilledDate), "Fulfillment date cannot be in the future.");
        ValidateUniqueItems(request.Items.Select(x => x.OrderItemId));

        var requested = request.Items.ToDictionary(x => x.OrderItemId, x => x.FulfilledQuantity);
        if (!requested.Values.Any(x => x > 0))
            throw new RequestValidationException(nameof(request.Items), "Record a positive fulfilled quantity.");
        var orderItems = order.Items.ToDictionary(x => x.OrderItemId);
        var fulfillmentItems = fulfillment.Items.ToDictionary(x => x.OrderItemId);
        if (requested.Keys.Any(id => !fulfillmentItems.ContainsKey(id)))
            throw new RequestValidationException(nameof(request.Items), "Fulfillment lines must belong to this scheduled fulfillment.");

        foreach (var item in fulfillment.Items)
        {
            var quantity = requested.TryGetValue(item.OrderItemId, out var supplied) ? supplied : 0m;
            if (quantity < 0 || decimal.Round(quantity, 4) != quantity || quantity > item.PlannedQuantity)
                throw new RequestValidationException(nameof(request.Items), "Fulfilled quantity must be non-negative, up to 4 decimal places, and no greater than the planned quantity.");
            var orderItem = orderItems[item.OrderItemId];
            var fulfilledElsewhere = FulfilledQuantity(order, item.OrderItemId);
            var reservedElsewhere = ReservedQuantity(order, item.OrderItemId, fulfillment.OrderFulfillmentId);
            if (fulfilledElsewhere + reservedElsewhere + quantity > orderItem.Quantity)
                throw OverFulfillment(orderItem);
            item.FulfilledQuantity = quantity;
        }

        if (fulfillment.Items.All(x => x.FulfilledQuantity == 0))
            throw new RequestValidationException(nameof(request.Items), "Record at least one positive fulfilled quantity.");
        var allPlanFulfilled = fulfillment.Items.All(x => x.FulfilledQuantity == x.PlannedQuantity);
        var now = clock.GetUtcNow();
        fulfillment.FulfilledDate = request.FulfilledDate;
        fulfillment.HandledByUserId = tenant.CurrentUserId!.Value;
        fulfillment.Notes = Clean(request.Notes) ?? fulfillment.Notes;
        fulfillment.Status = allPlanFulfilled
            ? OrderFulfillmentStatuses.Completed
            : OrderFulfillmentStatuses.PartiallyCompleted;
        fulfillment.UpdatedAt = now;
        ApplyOrderProgress(order, now, tenant.CurrentUserId!.Value);
        await stock.SyncAsync(order, ct);
        await orders.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return Map(fulfillment, orderItems);
    }

    public async Task<OrderFulfillmentResponse> CancelAsync(
        Guid orderId, Guid fulfillmentId, CancelOrderFulfillmentRequest request, CancellationToken ct)
    {
        await guard.RequireAsync(PermissionCodes.OrdersCancel, ct);
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(request.Reason))
            throw new RequestValidationException(nameof(request.Reason), "A cancellation reason is required.");
        await using var transaction = await orders.BeginTransactionAsync(ct);
        var order = await LockAndGetAsync(orderId, ct);
        if (order.RemainingClosedAt is not null)
            throw new BusinessRuleViolationException("Fulfillments cannot be changed after the remaining quantity is closed.", "bulk_order_closed");
        if (order.Status is not (OrderStatusCodes.Confirmed or OrderStatusCodes.Processing
            or OrderStatusCodes.ReadyForCollection or OrderStatusCodes.Completed))
            throw new BusinessRuleViolationException("Fulfillments cannot be cancelled for an inactive order.", "bulk_order_not_fulfillable");
        var fulfillment = RequireFulfillment(order, fulfillmentId);
        if (fulfillment.Status == OrderFulfillmentStatuses.Cancelled)
            throw new BusinessRuleViolationException("This fulfillment is already cancelled.", "fulfillment_already_cancelled");
        if (await orders.FulfillmentHasActiveInvoiceAsync(fulfillment.OrderFulfillmentId, ct))
            throw new BusinessRuleViolationException(
                "Quantities of this fulfillment are invoiced. Cancel the invoice before cancelling the fulfillment.", "fulfillment_invoiced");

        var now = clock.GetUtcNow();
        fulfillment.Status = OrderFulfillmentStatuses.Cancelled;
        fulfillment.CancelledByUserId = tenant.CurrentUserId!.Value;
        fulfillment.CancelledAt = now;
        fulfillment.CancellationReason = request.Reason.Trim();
        fulfillment.UpdatedAt = now;
        ApplyOrderProgress(order, now, tenant.CurrentUserId!.Value);
        await stock.SyncAsync(order, ct);
        await orders.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return Map(fulfillment, order.Items.ToDictionary(x => x.OrderItemId));
    }

    public async Task<IReadOnlyList<OrderFulfillmentResponse>> GetHistoryAsync(Guid orderId, CancellationToken ct)
    {
        await guard.RequireAsync(PermissionCodes.OrdersView, ct);
        var order = await RequireBulkOrderAsync(orderId, ct);
        var items = order.Items.ToDictionary(x => x.OrderItemId);
        return order.Fulfillments.OrderBy(x => x.FulfillmentNumber)
            .Select(x => Map(x, items)).ToList();
    }

    public async Task<IReadOnlyList<BulkOrderLineProgressResponse>> GetRemainingAsync(Guid orderId, CancellationToken ct)
    {
        await guard.RequireAsync(PermissionCodes.OrdersView, ct);
        var order = await RequireBulkOrderAsync(orderId, ct);
        return order.Items.Select(item =>
        {
            var fulfilled = FulfilledQuantity(order, item.OrderItemId);
            return new BulkOrderLineProgressResponse(
                item.OrderItemId, item.ProductSkuId, item.ProductNameSnapshot, item.SkuCodeSnapshot,
                item.UnitNameSnapshot, item.Quantity, fulfilled, Math.Max(0, item.Quantity - fulfilled),
                ReservedQuantity(order, item.OrderItemId, null));
        }).ToList();
    }

    public async Task<BulkOrderResponse> CloseRemainingAsync(
        Guid orderId, CloseBulkOrderRemainderRequest request, CancellationToken ct)
    {
        await guard.RequireAsync(PermissionCodes.OrdersConfirm, ct);
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(request.Reason))
            throw new RequestValidationException(nameof(request.Reason), "A reason is required to close remaining quantities.");
        await using var transaction = await orders.BeginTransactionAsync(ct);
        var order = await LockAndGetAsync(orderId, ct);
        EnsureCanFulfill(order);
        if (order.Status is not (OrderStatusCodes.Confirmed or OrderStatusCodes.Processing or OrderStatusCodes.ReadyForCollection))
            throw new BusinessRuleViolationException("Only a confirmed bulk order can have its remainder closed.", "bulk_order_not_closable");
        if (order.Fulfillments.Any(x => x.Status is OrderFulfillmentStatuses.Pending
                or OrderFulfillmentStatuses.Scheduled or OrderFulfillmentStatuses.InProgress))
            throw new BusinessRuleViolationException("Cancel or finish scheduled fulfillments before closing the remaining quantity.", "active_fulfillment_exists");
        var now = clock.GetUtcNow();
        order.RemainingClosedByUserId = tenant.CurrentUserId!.Value;
        order.RemainingClosedAt = now;
        order.RemainingCloseReason = request.Reason.Trim();
        TransitionOrder(order, OrderStatusCodes.Completed, request.Reason.Trim(), tenant.CurrentUserId!.Value, now);
        order.CompletedAt = now;
        await stock.SyncAsync(order, ct);
        await orders.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return await bulkOrders.GetAsync(orderId, ct);
    }

    public static OrderFulfillmentResponse Map(
        OrderFulfillment fulfillment, IReadOnlyDictionary<Guid, OrderItem> orderItems) =>
        new(
            fulfillment.OrderFulfillmentId, fulfillment.OrderId, fulfillment.FulfillmentNumber,
            fulfillment.ScheduledDate, fulfillment.FulfilledDate, fulfillment.FulfillmentType,
            fulfillment.Status, fulfillment.CreatedByUserId, fulfillment.HandledByUserId,
            fulfillment.CancelledByUserId, fulfillment.Notes, fulfillment.CancellationReason,
            fulfillment.CreatedAt, fulfillment.UpdatedAt, fulfillment.CancelledAt,
            fulfillment.Items.OrderBy(x => orderItems[x.OrderItemId].ProductNameSnapshot)
                .Select(x =>
                {
                    var item = orderItems[x.OrderItemId];
                    return new OrderFulfillmentItemResponse(
                        x.OrderFulfillmentItemId, x.OrderItemId, item.ProductSkuId,
                        item.ProductNameSnapshot, item.SkuCodeSnapshot, item.UnitNameSnapshot,
                        x.PlannedQuantity, x.FulfilledQuantity, x.UnitPrice,
                        ParseJson(x.PriceSnapshotJson), ParseJson(x.TaxSnapshotJson));
                }).ToList());

    private async Task<Order> LockAndGetAsync(Guid orderId, CancellationToken ct)
    {
        await orders.LockOrderForUpdateAsync(
            tenant.CurrentTenantId!.Value, tenant.CurrentShopId!.Value, orderId, ct);
        return await RequireBulkOrderAsync(orderId, ct);
    }

    private async Task<Order> RequireBulkOrderAsync(Guid orderId, CancellationToken ct) =>
        await orders.GetBulkOrderAsync(orderId, ct)
        ?? throw new ResourceNotFoundException("Bulk order not found.");

    private static void EnsureCanFulfill(Order order)
    {
        if (order.RemainingClosedAt is not null)
            throw new BusinessRuleViolationException("The remaining order quantity has been closed.", "bulk_order_closed");
        if (order.Status is not (OrderStatusCodes.Confirmed or OrderStatusCodes.Processing or OrderStatusCodes.ReadyForCollection))
            throw new BusinessRuleViolationException("Fulfillments require a confirmed bulk order.", "bulk_order_not_confirmed");
    }

    private static OrderFulfillment RequireFulfillment(Order order, Guid fulfillmentId) =>
        order.Fulfillments.FirstOrDefault(x => x.OrderFulfillmentId == fulfillmentId)
        ?? throw new ResourceNotFoundException("Fulfillment not found.");

    private static List<(OrderItem Item, decimal Quantity)> ResolvePlan(
        Order order, List<(Guid OrderItemId, decimal PlannedQuantity)> plan, Guid? excludingFulfillmentId = null)
    {
        if (plan.Count == 0 || plan.Count > 100)
            throw new RequestValidationException(nameof(plan), "Include between 1 and 100 order lines.");
        var items = order.Items.ToDictionary(x => x.OrderItemId);
        var result = new List<(OrderItem Item, decimal Quantity)>();
        foreach (var (itemId, quantity) in plan)
        {
            if (!items.TryGetValue(itemId, out var item))
                throw new RequestValidationException(nameof(plan), "Every fulfillment line must belong to this order.");
            if (quantity <= 0 || decimal.Round(quantity, 4) != quantity)
                throw new RequestValidationException(nameof(plan), "Planned quantities must be positive with at most 4 decimals.");
            var reserved = ReservedQuantity(order, itemId, excludingFulfillmentId);
            var fulfilled = FulfilledQuantity(order, itemId);
            if (quantity + reserved + fulfilled > item.Quantity)
                throw OverFulfillment(item);
            result.Add((item, quantity));
        }
        return result;
    }

    private static OrderFulfillmentItem CreateFulfillmentItem(
        Order order, OrderFulfillment fulfillment, OrderItem item,
        decimal planned, decimal fulfilled, DateTimeOffset now) =>
        new()
        {
            TenantId = order.TenantId,
            ShopId = order.ShopId,
            OrderId = order.OrderId,
            OrderFulfillmentId = fulfillment.OrderFulfillmentId,
            OrderItemId = item.OrderItemId,
            PlannedQuantity = planned,
            FulfilledQuantity = fulfilled,
            UnitPrice = item.UnitPrice,
            PriceSnapshotJson = item.PriceSnapshotJson,
            TaxSnapshotJson = item.TaxSnapshotJson,
            CreatedAt = now,
        };

    private static decimal FulfilledQuantity(Order order, Guid orderItemId) =>
        order.Fulfillments
            .Where(x => x.Status != OrderFulfillmentStatuses.Cancelled)
            .SelectMany(x => x.Items)
            .Where(x => x.OrderItemId == orderItemId)
            .Sum(x => x.FulfilledQuantity);

    private static decimal ReservedQuantity(Order order, Guid orderItemId, Guid? excludingFulfillmentId) =>
        order.Fulfillments
            .Where(x => x.OrderFulfillmentId != excludingFulfillmentId
                && (x.Status is OrderFulfillmentStatuses.Pending
                    or OrderFulfillmentStatuses.Scheduled
                    or OrderFulfillmentStatuses.InProgress))
            .SelectMany(x => x.Items)
            .Where(x => x.OrderItemId == orderItemId)
            .Sum(x => Math.Max(0, x.PlannedQuantity - x.FulfilledQuantity));

    private static void ValidateUniqueItems(IEnumerable<Guid> itemIds)
    {
        var items = itemIds.ToList();
        if (items.Count == 0 || items.Count > 100 || items.Distinct().Count() != items.Count)
            throw new RequestValidationException(nameof(itemIds), "Include unique order item IDs for between 1 and 100 lines.");
    }

    private void ValidateScheduleDate(DateOnly? scheduledDate)
    {
        if (scheduledDate is DateOnly date && date < DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime))
            throw new RequestValidationException(nameof(scheduledDate), "Schedule a fulfillment for today or a future date.");
    }

    private static BusinessRuleViolationException OverFulfillment(OrderItem item) =>
        new($"Fulfillment quantity exceeds the remaining quantity for SKU {item.SkuCodeSnapshot}.", "fulfillment_quantity_exceeded");

    private static void ApplyOrderProgress(Order order, DateTimeOffset now, Guid userId)
    {
        if (order.Items.All(item => FulfilledQuantity(order, item.OrderItemId) >= item.Quantity))
        {
            if (order.Status != OrderStatusCodes.Completed)
                TransitionOrder(order, OrderStatusCodes.Completed, "All order quantities fulfilled.", userId, now);
            order.CompletedAt = now;
            return;
        }

        if (order.Status == OrderStatusCodes.Completed)
        {
            TransitionOrder(order, OrderStatusCodes.Processing, "A fulfillment was cancelled; remaining quantities reopened.", userId, now);
            order.CompletedAt = null;
        }
        else if (order.Status is OrderStatusCodes.Confirmed or OrderStatusCodes.ReadyForCollection)
        {
            TransitionOrder(order, OrderStatusCodes.Processing, "Bulk fulfillment started.", userId, now);
        }
    }

    private static void TransitionOrder(Order order, string nextStatus, string remark, Guid userId, DateTimeOffset now)
    {
        order.StatusHistory.Add(new OrderStatusHistory
        {
            TenantId = order.TenantId,
            ShopId = order.ShopId,
            OrderId = order.OrderId,
            PreviousStatus = order.Status,
            NewStatus = nextStatus,
            ChangedByUserId = userId,
            Remark = remark,
            ChangedAt = now,
        });
        order.Status = nextStatus;
        order.UpdatedAt = now;
    }

    private static JsonElement? ParseJson(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        using var document = JsonDocument.Parse(value);
        return document.RootElement.Clone();
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
