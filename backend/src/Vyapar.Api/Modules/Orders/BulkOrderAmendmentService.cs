using System.Text.Json;
using Vyapar.Api.Modules.Authorization;
using Vyapar.Api.Modules.Orders.DTOs;
using Vyapar.Application.Common.Exceptions;
using Vyapar.Application.Common.Interfaces;
using Vyapar.Application.Orders;
using Vyapar.Domain.Entities.Gst;
using Vyapar.Domain.Entities.Orders;
using Vyapar.Application.Gst;

namespace Vyapar.Api.Modules.Orders;

public sealed class BulkOrderAmendmentService(
    IOrderRepository orders,
    PermissionGuard guard,
    ITenantContext tenant,
    TimeProvider clock,
    Inventory.OrderInventoryService stock)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<BulkOrderAmendmentResponse> RequestAsync(
        Guid orderId, RequestBulkOrderAmendmentRequest request, CancellationToken ct)
    {
        await guard.RequireAsync(PermissionCodes.OrdersUpdate, ct);
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(request.Reason))
            throw new RequestValidationException(nameof(request.Reason), "A reason is required for an amendment.");
        await using var transaction = await orders.BeginTransactionAsync(ct);
        var order = await LockAndGetAsync(orderId, ct);
        EnsureAmendable(order);
        if (order.BulkAmendments.Any(x => x.Status == BulkOrderAmendmentStatuses.Requested))
            throw new BusinessRuleViolationException("Resolve the pending amendment before requesting another.", "bulk_amendment_pending");
        if (order.Fulfillments.Any(x => x.Status is OrderFulfillmentStatuses.Pending
                or OrderFulfillmentStatuses.Scheduled or OrderFulfillmentStatuses.InProgress))
            throw new BusinessRuleViolationException("Cancel or finish scheduled fulfillments before requesting an amendment.", "active_fulfillment_exists");
        ValidateUniqueItems(request.Items.Select(x => x.OrderItemId));

        var itemsById = order.Items.ToDictionary(x => x.OrderItemId);
        var amendment = new BulkOrderAmendment
        {
            TenantId = order.TenantId,
            ShopId = order.ShopId,
            OrderId = order.OrderId,
            Reason = request.Reason.Trim(),
            RequestedByUserId = tenant.CurrentUserId!.Value,
            RequestedAt = clock.GetUtcNow(),
        };
        foreach (var proposed in request.Items)
        {
            if (!itemsById.TryGetValue(proposed.OrderItemId, out var item))
                throw new RequestValidationException(nameof(request.Items), "Amendment items must belong to this order.");
            if (proposed.RequestedQuantity is null && proposed.RequestedUnitPrice is null)
                throw new RequestValidationException(nameof(request.Items), "Each amendment line must change quantity or unit price.");
            if (proposed.RequestedQuantity is decimal quantity
                && (quantity <= 0 || decimal.Round(quantity, 4) != quantity))
                throw new RequestValidationException(nameof(proposed.RequestedQuantity), "Quantity must be positive with at most 4 decimals.");
            if (proposed.RequestedUnitPrice is decimal price
                && (price < 0 || decimal.Round(price, 2) != price))
                throw new RequestValidationException(nameof(proposed.RequestedUnitPrice), "Unit price must be non-negative with at most 2 decimals.");
            if (proposed.RequestedQuantity == item.Quantity && proposed.RequestedUnitPrice is null
                || proposed.RequestedUnitPrice == item.UnitPrice && proposed.RequestedQuantity is null
                || proposed.RequestedQuantity == item.Quantity && proposed.RequestedUnitPrice == item.UnitPrice)
                throw new RequestValidationException(nameof(request.Items), "Amendment values must change the current quantity or unit price.");
            if (proposed.RequestedQuantity is decimal proposedQuantity
                && proposedQuantity < FulfilledQuantity(order, item.OrderItemId))
                throw new BusinessRuleViolationException("An amended quantity cannot be lower than the quantity already fulfilled.", "amendment_below_fulfilled_quantity");

            amendment.Items.Add(new BulkOrderAmendmentItem
            {
                TenantId = order.TenantId,
                ShopId = order.ShopId,
                OrderId = order.OrderId,
                OrderItemId = item.OrderItemId,
                PreviousQuantity = item.Quantity,
                RequestedQuantity = proposed.RequestedQuantity,
                PreviousUnitPrice = item.UnitPrice,
                RequestedUnitPrice = proposed.RequestedUnitPrice,
                PreviousSnapshotJson = SerializeLineSnapshot(item),
                CreatedAt = clock.GetUtcNow(),
            });
        }

        orders.Add(amendment);
        await orders.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return Map(amendment);
    }

    public async Task<BulkOrderAmendmentResponse> ApproveAsync(
        Guid orderId, Guid amendmentId, ReviewBulkOrderAmendmentRequest request, CancellationToken ct)
    {
        await guard.RequireAsync(PermissionCodes.OrdersConfirm, ct);
        ArgumentNullException.ThrowIfNull(request);
        await using var transaction = await orders.BeginTransactionAsync(ct);
        var order = await LockAndGetAsync(orderId, ct);
        EnsureAmendable(order);
        var amendment = RequireAmendment(order, amendmentId);
        if (amendment.Status != BulkOrderAmendmentStatuses.Requested)
            throw new BusinessRuleViolationException("Only a requested amendment can be approved.", "amendment_not_pending");
        if (amendment.Items.Any(x => x.RequestedUnitPrice is not null))
            await guard.RequireAsync(PermissionCodes.PricingOverride, ct);
        if (order.Fulfillments.Any(x => x.Status is OrderFulfillmentStatuses.Pending
                or OrderFulfillmentStatuses.Scheduled or OrderFulfillmentStatuses.InProgress))
            throw new BusinessRuleViolationException("Cancel or finish scheduled fulfillments before approving an amendment.", "active_fulfillment_exists");

        var now = clock.GetUtcNow();
        var itemsById = order.Items.ToDictionary(x => x.OrderItemId);
        foreach (var change in amendment.Items)
        {
            var item = itemsById[change.OrderItemId];
            var quantity = change.RequestedQuantity ?? item.Quantity;
            if (quantity < FulfilledQuantity(order, item.OrderItemId))
                throw new BusinessRuleViolationException("An amended quantity cannot be lower than the quantity already fulfilled.", "amendment_below_fulfilled_quantity");
            ApplyApprovedValues(item, quantity, change.RequestedUnitPrice, amendment, now);
            change.ApprovedSnapshotJson = SerializeLineSnapshot(item);
        }
        RecalculateOrderTotals(order);
        amendment.Status = BulkOrderAmendmentStatuses.Approved;
        amendment.ReviewedByUserId = tenant.CurrentUserId!.Value;
        amendment.ReviewedAt = now;
        amendment.ReviewRemark = Clean(request.Remark);
        order.UpdatedAt = now;
        await stock.SyncAsync(order, ct);
        await orders.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return Map(amendment);
    }

    public async Task<BulkOrderAmendmentResponse> RejectAsync(
        Guid orderId, Guid amendmentId, RejectBulkOrderAmendmentRequest request, CancellationToken ct)
    {
        await guard.RequireAsync(PermissionCodes.OrdersConfirm, ct);
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(request.Reason))
            throw new RequestValidationException(nameof(request.Reason), "A rejection reason is required.");
        await using var transaction = await orders.BeginTransactionAsync(ct);
        var order = await LockAndGetAsync(orderId, ct);
        var amendment = RequireAmendment(order, amendmentId);
        if (amendment.Status != BulkOrderAmendmentStatuses.Requested)
            throw new BusinessRuleViolationException("Only a requested amendment can be rejected.", "amendment_not_pending");
        amendment.Status = BulkOrderAmendmentStatuses.Rejected;
        amendment.ReviewedByUserId = tenant.CurrentUserId!.Value;
        amendment.ReviewedAt = clock.GetUtcNow();
        amendment.ReviewRemark = request.Reason.Trim();
        await orders.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return Map(amendment);
    }

    public async Task<IReadOnlyList<BulkOrderAmendmentResponse>> GetHistoryAsync(Guid orderId, CancellationToken ct)
    {
        await guard.RequireAsync(PermissionCodes.OrdersView, ct);
        var order = await orders.GetBulkOrderAsync(orderId, ct)
            ?? throw new ResourceNotFoundException("Bulk order not found.");
        return order.BulkAmendments.OrderByDescending(x => x.RequestedAt).Select(Map).ToList();
    }

    public static BulkOrderAmendmentResponse Map(BulkOrderAmendment amendment) =>
        new(
            amendment.BulkOrderAmendmentId, amendment.OrderId, amendment.Status, amendment.Reason,
            amendment.RequestedByUserId, amendment.RequestedAt, amendment.ReviewedByUserId,
            amendment.ReviewedAt, amendment.ReviewRemark,
            amendment.Items.Select(x => new BulkOrderAmendmentItemResponse(
                x.BulkOrderAmendmentItemId, x.OrderItemId, x.PreviousQuantity, x.RequestedQuantity,
                x.PreviousUnitPrice, x.RequestedUnitPrice,
                ParseJson(x.PreviousSnapshotJson)!.Value, ParseJson(x.ApprovedSnapshotJson))).ToList());

    private async Task<Order> LockAndGetAsync(Guid orderId, CancellationToken ct)
    {
        await orders.LockOrderForUpdateAsync(
            tenant.CurrentTenantId!.Value, tenant.CurrentShopId!.Value, orderId, ct);
        return await orders.GetBulkOrderAsync(orderId, ct)
            ?? throw new ResourceNotFoundException("Bulk order not found.");
    }

    private static void EnsureAmendable(Order order)
    {
        if (order.Status is not (OrderStatusCodes.Confirmed or OrderStatusCodes.Processing or OrderStatusCodes.ReadyForCollection)
            || order.RemainingClosedAt is not null)
            throw new BusinessRuleViolationException("Only an open, confirmed bulk order can be amended.", "bulk_order_not_amendable");
    }

    private static BulkOrderAmendment RequireAmendment(Order order, Guid amendmentId) =>
        order.BulkAmendments.FirstOrDefault(x => x.BulkOrderAmendmentId == amendmentId)
        ?? throw new ResourceNotFoundException("Bulk order amendment not found.");

    private static decimal FulfilledQuantity(Order order, Guid orderItemId) =>
        order.Fulfillments
            .Where(x => x.Status != OrderFulfillmentStatuses.Cancelled)
            .SelectMany(x => x.Items)
            .Where(x => x.OrderItemId == orderItemId)
            .Sum(x => x.FulfilledQuantity);

    private static void ApplyApprovedValues(
        OrderItem item, decimal quantity, decimal? requestedUnitPrice,
        BulkOrderAmendment amendment, DateTimeOffset now)
    {
        var oldTax = string.IsNullOrWhiteSpace(item.TaxSnapshotJson)
            ? null
            : JsonSerializer.Deserialize<GstTaxSnapshot>(item.TaxSnapshotJson, JsonOptions);
        if (oldTax is null)
            throw new BusinessRuleViolationException("The order item is missing its GST snapshot and cannot be amended safely.", "tax_snapshot_missing");

        var unitPrice = requestedUnitPrice ?? item.UnitPrice;
        var previousPriceSnapshot = ParseJson(item.PriceSnapshotJson);
        item.Quantity = quantity;
        if (requestedUnitPrice is not null)
        {
            item.BaseUnitPrice = unitPrice;
            item.UnitPrice = unitPrice;
            item.OverrideUnitPrice = unitPrice;
            item.ManualDiscountPercent = 0;
            item.AdjustmentReason = $"Approved bulk amendment {amendment.BulkOrderAmendmentId:D}";
            item.DiscountAmount = 0;
        }
        else
        {
            item.DiscountAmount = Round(Math.Max(0, (item.BaseUnitPrice - item.UnitPrice) * quantity));
        }
        var calculation = GstCalculator.Calculate(
            item.ProductSkuId,
            quantity,
            unitPrice,
            oldTax.GstRate,
            oldTax.PriceMode,
            item.CgstAmount != 0 || item.SgstAmount != 0,
            oldTax.IsTaxExempt,
            oldTax.HsnSacCode,
            oldTax.PlaceOfSupply,
            oldTax.GstTaxRateId,
            oldTax.RateCode);
        item.TaxableAmount = calculation.TaxableAmount;
        item.CgstAmount = calculation.CgstAmount;
        item.SgstAmount = calculation.SgstAmount;
        item.IgstAmount = calculation.IgstAmount;
        item.TaxAmount = calculation.TotalTaxAmount;
        item.FinalLineAmount = calculation.FinalLineAmount;
        item.TaxSnapshotJson = JsonSerializer.Serialize(calculation.Snapshot, JsonOptions);
        if (requestedUnitPrice is not null)
            item.PriceSnapshotJson = JsonSerializer.Serialize(new
            {
                source = "approved_bulk_amendment",
                amendment.BulkOrderAmendmentId,
                previousPriceSnapshot,
                previousUnitPrice = amendment.Items.Single(x => x.OrderItemId == item.OrderItemId).PreviousUnitPrice,
                unitPrice,
                approvedAt = now,
            }, JsonOptions);
        item.PriceLockedAt = now;
    }

    private static void RecalculateOrderTotals(Order order)
    {
        order.Subtotal = Round(order.Items.Sum(x => x.BaseUnitPrice * x.Quantity));
        order.DiscountAmount = Round(order.Items.Sum(x => x.DiscountAmount));
        order.TaxableAmount = Round(order.Items.Sum(x => x.TaxableAmount));
        order.TaxAmount = Round(order.Items.Sum(x => x.TaxAmount));
        order.GrandTotal = Round(order.Items.Sum(x => x.FinalLineAmount));
    }

    private static void ValidateUniqueItems(IEnumerable<Guid> itemIds)
    {
        var ids = itemIds.ToList();
        if (ids.Count == 0 || ids.Count > 100 || ids.Distinct().Count() != ids.Count)
            throw new RequestValidationException(nameof(itemIds), "Include unique order item IDs for between 1 and 100 lines.");
    }

    private static decimal Round(decimal amount) => decimal.Round(amount, 2, MidpointRounding.AwayFromZero);
    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string SerializeLineSnapshot(OrderItem item) => JsonSerializer.Serialize(new
    {
        item.Quantity,
        item.BaseUnitPrice,
        item.UnitPrice,
        item.OverrideUnitPrice,
        item.ManualDiscountPercent,
        item.DiscountAmount,
        item.TaxableAmount,
        item.CgstAmount,
        item.SgstAmount,
        item.IgstAmount,
        item.TaxAmount,
        item.FinalLineAmount,
        priceSnapshot = ParseJson(item.PriceSnapshotJson),
        taxSnapshot = ParseJson(item.TaxSnapshotJson),
    }, JsonOptions);

    private static JsonElement? ParseJson(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        using var document = JsonDocument.Parse(value);
        return document.RootElement.Clone();
    }
}
