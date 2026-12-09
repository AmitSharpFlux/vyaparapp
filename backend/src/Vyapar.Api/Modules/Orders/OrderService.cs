using System.Text.Json;
using Vyapar.Api.Modules.Authorization;
using Vyapar.Api.Modules.Customers;
using Vyapar.Api.Modules.Customers.DTOs;
using Vyapar.Api.Modules.Gst;
using Vyapar.Api.Modules.Gst.DTOs;
using Vyapar.Api.Modules.Orders.DTOs;
using Vyapar.Api.Modules.Pricing;
using Vyapar.Api.Modules.Products;
using Vyapar.Application.Common.Exceptions;
using Vyapar.Application.Common.Models;
using Vyapar.Application.Common.Interfaces;
using Vyapar.Application.Orders;
using Vyapar.Domain.Entities.Gst;
using Vyapar.Domain.Entities.Orders;

namespace Vyapar.Api.Modules.Orders;

public sealed class OrderService(
    IOrderRepository orders,
    PricingEngineService pricing,
    GstCalculationService gst,
    CustomerService customers,
    PermissionGuard guard,
    ITenantContext tenant,
    TimeProvider clock,
    Inventory.OrderInventoryService stock)
{
    private const int MaxLines = 100;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public Task<OrderResponse> CreateDraftAsync(CreateOrderRequest request, CancellationToken ct) =>
        CreateDraftCoreAsync(request, false, ct);

    public Task<OrderResponse> CreateBulkDraftAsync(CreateOrderRequest request, CancellationToken ct) =>
        CreateDraftCoreAsync(request, true, ct);

    private async Task<OrderResponse> CreateDraftCoreAsync(CreateOrderRequest request, bool isBulkOrder, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.OrdersCreate, ct);
        await guard.RequireAsync(PermissionCodes.PricingView, ct);
        var shop = await RequireShopAsync(ct);
        if (isBulkOrder && !shop.AllowPartialFulfillment)
            throw new BusinessRuleViolationException("Enable partial fulfillment in shop settings before creating bulk orders.", "partial_fulfillment_disabled");
        ValidateOrderInputs(request.FulfillmentType, request.PlaceOfSupplyState, request.DeliveryAddress, request.Items);

        // An offline draft being synced again (e.g. the response was lost): return the order already created.
        if (request.ClientDraftId is Guid clientDraftId && await orders.FindByClientDraftIdAsync(clientDraftId, ct) is { } existing)
        {
            if (existing.ShopId != shop.ShopId || existing.CreatedByUserId != tenant.CurrentUserId)
                throw new BusinessRuleViolationException("This draft id is already used by another order.", "client_draft_conflict");
            return Map(existing, await CustomerNameAsync(existing.CustomerId, ct));
        }

        await using var transaction = await orders.BeginTransactionAsync(ct);
        var customerId = request.CustomerId;
        if (request.NewCustomer is not null)
        {
            if (customerId is not null)
                throw new RequestValidationException(nameof(request.CustomerId), "Select an existing customer or provide a new customer, not both.");
            var created = await customers.CreateAsync(request.NewCustomer, ct);
            customerId = created.CustomerId;
        }

        var resolvedCustomer = await RequireCustomerAsync(customerId, shop.ShopId, ct);
        var placeOfSupply = Clean(request.PlaceOfSupplyState) ?? resolvedCustomer.State ?? shop.ShopState;
        if (string.IsNullOrWhiteSpace(placeOfSupply))
            throw new RequestValidationException(nameof(request.PlaceOfSupplyState), "Place of supply is required.");

        var now = clock.GetUtcNow();
        var order = new Order
        {
            TenantId = shop.TenantId,
            ShopId = shop.ShopId,
            CustomerId = resolvedCustomer.CustomerId,
            OrderNumber = await orders.NextOrderNumberAsync(shop.TenantId, shop.ShopId, shop.OrderNumberPrefix, ct),
            Status = OrderStatusCodes.Draft,
            IsBulkOrder = isBulkOrder,
            FulfillmentType = request.FulfillmentType,
            ExpectedFulfillmentDate = request.ExpectedFulfillmentDate,
            PlaceOfSupplyState = placeOfSupply.Trim(),
            DeliveryAddressSnapshot = SerializeAddress(request.DeliveryAddress),
            CreatedByUserId = tenant.CurrentUserId!.Value,
            CreatedAt = now,
            UpdatedAt = now,
            ClientDraftId = request.ClientDraftId,
        };
        var inputs = request.Items.Select(line => new LineInput(line, false)).ToList();
        await RebuildItemsAsync(order, inputs, shop, ct);
        AddNote(order, request.Note, now);
        RecordStatus(order, null, OrderStatusCodes.Draft, null, now);
        orders.Add(order);
        await orders.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return Map(order, resolvedCustomer.CustomerName);
    }

    public async Task<OrderResponse> UpdateDraftAsync(Guid orderId, UpdateDraftOrderRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.OrdersUpdate, ct);
        await guard.RequireAsync(PermissionCodes.PricingView, ct);
        var shop = await RequireShopAsync(ct);
        ValidateOrderInputs(request.FulfillmentType, request.PlaceOfSupplyState, request.DeliveryAddress, request.Items);
        await using var transaction = await orders.BeginTransactionAsync(ct);
        var order = await RequireOrderAsync(orderId, ct);
        // Never let an older (e.g. offline) copy overwrite a newer server version. Compared at millisecond precision,
        // as clients round-trip the timestamp through JSON.
        if (request.ExpectedUpdatedAt is DateTimeOffset expected && order.UpdatedAt.ToUnixTimeMilliseconds() != expected.ToUnixTimeMilliseconds())
            throw new BusinessRuleViolationException("The order was changed by someone else. Reload it before saving.", "order_changed",
                new { order.UpdatedAt, order.Status });
        RequireDraft(order);
        if (order.IsBulkOrder && !shop.AllowPartialFulfillment)
            throw new BusinessRuleViolationException("Enable partial fulfillment in shop settings before editing bulk orders.", "partial_fulfillment_disabled");
        var customerId = request.CustomerId ?? order.CustomerId;
        var customer = await RequireCustomerAsync(customerId, shop.ShopId, ct);
        order.CustomerId = customer.CustomerId;
        order.FulfillmentType = request.FulfillmentType;
        order.ExpectedFulfillmentDate = request.ExpectedFulfillmentDate;
        order.PlaceOfSupplyState = Clean(request.PlaceOfSupplyState) ?? customer.State ?? shop.ShopState;
        if (string.IsNullOrWhiteSpace(order.PlaceOfSupplyState))
            throw new RequestValidationException(nameof(request.PlaceOfSupplyState), "Place of supply is required.");
        order.DeliveryAddressSnapshot = SerializeAddress(request.DeliveryAddress);
        order.UpdatedAt = clock.GetUtcNow();
        var oldItems = order.Items.ToDictionary(x => x.ProductSkuId);
        var inputs = request.Items.Select(line =>
        {
            var wasAuthorized = oldItems.TryGetValue(line.ProductSkuId, out var previous)
                && previous.OverrideUnitPrice == line.OverrideUnitPrice
                && previous.ManualDiscountPercent == (line.DiscountPercent ?? 0)
                && previous.AdjustmentReason == Clean(line.AdjustmentReason);
            return new LineInput(line, wasAuthorized);
        }).ToList();
        await RebuildItemsAsync(order, inputs, shop, ct);
        AddNote(order, request.Note, order.UpdatedAt);
        await orders.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return Map(order, customer.CustomerName);
    }

    public async Task<OrderResponse> AddItemAsync(Guid orderId, OrderItemRequest request, CancellationToken ct)
    {
        await guard.RequireAsync(PermissionCodes.OrdersUpdate, ct);
        await guard.RequireAsync(PermissionCodes.PricingView, ct);
        await using var transaction = await orders.BeginTransactionAsync(ct);
        var order = await RequireOrderAsync(orderId, ct);
        RequireDraft(order);
        var shop = await RequireShopAsync(ct);
        var inputs = ExistingLines(order).Append(new LineInput(request, false)).ToList();
        EnsureNoDuplicateSkus(inputs);
        await RebuildItemsAsync(order, inputs, shop, ct);
        order.UpdatedAt = clock.GetUtcNow();
        await orders.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return Map(order, await CustomerNameAsync(order.CustomerId, ct));
    }

    public async Task<OrderResponse> UpdateItemAsync(Guid orderId, Guid itemId, OrderItemRequest request, CancellationToken ct)
    {
        await guard.RequireAsync(PermissionCodes.OrdersUpdate, ct);
        await guard.RequireAsync(PermissionCodes.PricingView, ct);
        await using var transaction = await orders.BeginTransactionAsync(ct);
        var order = await RequireOrderAsync(orderId, ct);
        RequireDraft(order);
        if (!order.Items.Any(x => x.OrderItemId == itemId))
            throw new ResourceNotFoundException("Order item not found.");
        var shop = await RequireShopAsync(ct);
        var inputs = order.Items.Select(item => item.OrderItemId == itemId
            ? new LineInput(request, false)
            : ToInput(item)).ToList();
        EnsureNoDuplicateSkus(inputs);
        await RebuildItemsAsync(order, inputs, shop, ct);
        order.UpdatedAt = clock.GetUtcNow();
        await orders.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return Map(order, await CustomerNameAsync(order.CustomerId, ct));
    }

    public async Task<OrderResponse> RemoveItemAsync(Guid orderId, Guid itemId, CancellationToken ct)
    {
        await guard.RequireAsync(PermissionCodes.OrdersUpdate, ct);
        await guard.RequireAsync(PermissionCodes.PricingView, ct);
        await using var transaction = await orders.BeginTransactionAsync(ct);
        var order = await RequireOrderAsync(orderId, ct);
        RequireDraft(order);
        if (!order.Items.Any(x => x.OrderItemId == itemId))
            throw new ResourceNotFoundException("Order item not found.");
        if (order.Items.Count <= 1)
            throw new RequestValidationException(nameof(itemId), "An order must contain at least one item.");
        var shop = await RequireShopAsync(ct);
        var inputs = order.Items.Where(item => item.OrderItemId != itemId).Select(ToInput).ToList();
        await RebuildItemsAsync(order, inputs, shop, ct);
        order.UpdatedAt = clock.GetUtcNow();
        await orders.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return Map(order, await CustomerNameAsync(order.CustomerId, ct));
    }

    public async Task<OrderResponse> SubmitAsync(Guid orderId, OrderStatusRequest request, CancellationToken ct)
    {
        await guard.RequireAsync(PermissionCodes.OrdersUpdate, ct);
        await guard.RequireAsync(PermissionCodes.PricingView, ct);
        await using var transaction = await orders.BeginTransactionAsync(ct);
        var order = await RequireOrderAsync(orderId, ct);
        RequireDraft(order);
        var shop = await RequireShopAsync(ct);
        var now = clock.GetUtcNow();
        if (shop.RequireConfirmation)
        {
            Transition(order, OrderStatusCodes.PendingConfirmation, request.Remark, now);
        }
        else
        {
            await ConfirmCoreAsync(order, shop, tenant.CurrentUserId!.Value, request.Remark, now, ct);
        }
        await stock.SyncAsync(order, ct);
        await orders.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return Map(order, await CustomerNameAsync(order.CustomerId, ct));
    }

    public async Task<OrderResponse> ConfirmAsync(Guid orderId, OrderStatusRequest request, CancellationToken ct)
    {
        await guard.RequireAsync(PermissionCodes.OrdersConfirm, ct);
        await guard.RequireAsync(PermissionCodes.PricingView, ct);
        await using var transaction = await orders.BeginTransactionAsync(ct);
        var order = await RequireOrderAsync(orderId, ct);
        if (order.Status != OrderStatusCodes.PendingConfirmation)
            throw InvalidTransition(order.Status, OrderStatusCodes.Confirmed);
        var shop = await RequireShopAsync(ct);
        await ConfirmCoreAsync(order, shop, tenant.CurrentUserId!.Value, request.Remark, clock.GetUtcNow(), ct);
        await stock.SyncAsync(order, ct);
        await orders.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return Map(order, await CustomerNameAsync(order.CustomerId, ct));
    }

    public async Task<OrderResponse> RejectAsync(Guid orderId, OrderStatusRequest request, CancellationToken ct)
    {
        await guard.RequireAsync(PermissionCodes.OrdersConfirm, ct);
        if (string.IsNullOrWhiteSpace(request.Remark))
            throw new RequestValidationException(nameof(request.Remark), "A rejection reason is required.");
        return await CancelCoreAsync(orderId, request.Remark, ct);
    }

    public async Task<OrderResponse> ChangeStatusAsync(Guid orderId, string nextStatus, OrderStatusRequest request, CancellationToken ct)
    {
        await guard.RequireAsync(PermissionCodes.OrdersUpdate, ct);
        await guard.RequireAsync(PermissionCodes.PricingView, ct);
        if (!OrderStatusCodes.IsKnown(nextStatus) || nextStatus is OrderStatusCodes.Draft or OrderStatusCodes.PendingConfirmation or OrderStatusCodes.Confirmed or OrderStatusCodes.Cancelled)
            throw new RequestValidationException(nameof(nextStatus), "Use the submit, confirmation or cancellation operation for that status.");
        await using var transaction = await orders.BeginTransactionAsync(ct);
        var order = await RequireOrderAsync(orderId, ct);
        var shop = await RequireShopAsync(ct);
        if (order.IsBulkOrder && nextStatus == OrderStatusCodes.Completed)
            throw new BusinessRuleViolationException("Bulk orders complete only when fully fulfilled or when the remainder is explicitly closed.", "bulk_order_completion_requires_fulfillment");
        ValidateTransition(order, nextStatus);
        var now = clock.GetUtcNow();
        if (shop.PriceLockMode == "at_fulfillment" && order.PricesLockedAt is null
            && IsFulfillmentLockPoint(order, nextStatus))
        {
            await RebuildItemsAsync(order, ExistingLines(order).ToList(), shop, ct);
            LockPrices(order, now);
        }
        Transition(order, nextStatus, request.Remark, now);
        if (nextStatus == OrderStatusCodes.Completed) order.CompletedAt = now;
        order.UpdatedAt = now;
        await stock.SyncAsync(order, ct);
        await orders.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return Map(order, await CustomerNameAsync(order.CustomerId, ct));
    }

    public async Task<OrderResponse> CancelAsync(Guid orderId, CancelOrderRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.OrdersCancel, ct);
        if (string.IsNullOrWhiteSpace(request.Reason))
            throw new RequestValidationException(nameof(request.Reason), "A cancellation reason is required.");
        return await CancelCoreAsync(orderId, request.Reason.Trim(), ct);
    }

    public async Task<OrderResponse> GetAsync(Guid orderId, CancellationToken ct)
    {
        await guard.RequireAsync(PermissionCodes.OrdersView, ct);
        var order = await RequireOrderAsync(orderId, ct);
        return Map(order, await CustomerNameAsync(order.CustomerId, ct));
    }

    public async Task<PagedResult<OrderListItemResponse>> SearchAsync(OrderListRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.OrdersView, ct);
        if (request.FromDate is DateOnly from && request.ToDate is DateOnly to && from > to)
            throw new RequestValidationException(nameof(request.FromDate), "Start date must not be after end date.");
        var (items, total) = await orders.SearchAsync(new OrderSearchCriteria(
            request.OrderNumber, request.Customer, request.Status, request.PaymentStatus,
            request.FromDate, request.ToDate, request.Page, request.PageSize, request.IsBulkOrder), ct);
        return new PagedResult<OrderListItemResponse>(
            items.Select(x => new OrderListItemResponse(
                x.Order.OrderId, x.Order.OrderNumber, x.Order.CustomerId, x.CustomerName,
                x.Order.Status, x.Order.IsBulkOrder, x.Order.FulfillmentType, x.Order.ExpectedFulfillmentDate,
                x.Order.GrandTotal, x.Order.PaymentStatus, x.Order.CreatedAt)).ToList(),
            request.Page, request.PageSize, total);
    }

    public async Task<IReadOnlyList<OrderStatusHistoryResponse>> GetStatusHistoryAsync(Guid orderId, CancellationToken ct)
    {
        await guard.RequireAsync(PermissionCodes.OrdersView, ct);
        _ = await RequireOrderAsync(orderId, ct);
        return (await orders.GetStatusHistoryAsync(orderId, ct)).Select(x => new OrderStatusHistoryResponse(
            x.OrderStatusHistoryId, x.PreviousStatus, x.NewStatus, x.ChangedByUserId, x.Remark, x.ChangedAt)).ToList();
    }

    public async Task<OrderStatusTransitionResponse> GetTransitionsAsync(Guid orderId, CancellationToken ct)
    {
        await guard.RequireAsync(PermissionCodes.OrdersView, ct);
        var order = await RequireOrderAsync(orderId, ct);
        return new OrderStatusTransitionResponse(order.Status, AllowedTransitions(order));
    }

    private async Task<OrderResponse> CancelCoreAsync(Guid orderId, string? reason, CancellationToken ct)
    {
        await using var transaction = await orders.BeginTransactionAsync(ct);
        var order = await RequireOrderAsync(orderId, ct);
        if (order.Status is OrderStatusCodes.Completed or OrderStatusCodes.Cancelled)
            throw InvalidTransition(order.Status, OrderStatusCodes.Cancelled);
        if (await orders.HasActiveInvoiceAsync(order.OrderId, ct))
            throw new BusinessRuleViolationException(
                "This order has an issued invoice. Cancel the invoice before cancelling the order.", "order_has_invoice");
        if (string.IsNullOrWhiteSpace(reason))
            throw new RequestValidationException(nameof(reason), "A cancellation reason is required.");
        var now = clock.GetUtcNow();
        order.CancellationReason = reason.Trim();
        order.CancelledAt = now;
        order.UpdatedAt = now;
        Transition(order, OrderStatusCodes.Cancelled, reason.Trim(), now);
        await stock.SyncAsync(order, ct);
        await orders.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return Map(order, await CustomerNameAsync(order.CustomerId, ct));
    }

    private async Task ConfirmCoreAsync(
        Order order, OrderShopSettings shop, Guid userId, string? remark, DateTimeOffset now, CancellationToken ct)
    {
        await RebuildItemsAsync(order, ExistingLines(order).ToList(), shop, ct);
        order.ConfirmedByUserId = userId;
        order.ConfirmedAt = now;
        if (shop.PriceLockMode == "at_confirmation" || order.IsBulkOrder) LockPrices(order, now);
        Transition(order, OrderStatusCodes.Confirmed, remark, now);
        order.UpdatedAt = now;
    }

    private async Task RebuildItemsAsync(
        Order order, IReadOnlyList<LineInput> inputs, OrderShopSettings shop, CancellationToken ct)
    {
        if (inputs.Count is 0 or > MaxLines)
            throw new RequestValidationException(nameof(inputs), $"An order must contain between 1 and {MaxLines} lines.");
        EnsureNoDuplicateSkus(inputs);
        var skuIds = inputs.Select(x => x.Request.ProductSkuId).Distinct().ToList();
        var skuData = (await orders.GetSkusAsync(skuIds, ct)).ToDictionary(x => x.Sku.ProductSkuId);
        if (skuData.Count != skuIds.Count)
            throw new ResourceNotFoundException("One or more product SKUs were not found.");
        var existingItemsBySku = order.Items.ToDictionary(x => x.ProductSkuId);

        var now = clock.GetUtcNow();
        var resolved = new List<(LineInput Input, OrderSkuData Sku, decimal BasePrice, decimal UnitPrice, string? PricingSource, string? PriceJson)>();
        foreach (var input in inputs)
        {
            var line = input.Request;
            if (!skuData.TryGetValue(line.ProductSkuId, out var item))
                throw new ResourceNotFoundException("Product SKU not found.");
            if (!item.Sku.IsActive || !item.Sku.Product.IsActive
                || item.Sku.Variant is { IsActive: false } || !item.Sku.PackagingOption.IsActive)
                throw new RequestValidationException(nameof(line.ProductSkuId), $"SKU {item.Sku.SkuCode} is inactive.");
            var quantityErrors = ProductPackagingService.QuantityErrors(item.Sku, line.Quantity);
            if (quantityErrors.Count > 0)
                throw new RequestValidationException(nameof(line.Quantity), string.Join(" ", quantityErrors));
            if (line.OverrideUnitPrice is not null && line.DiscountPercent is > 0)
                throw new RequestValidationException(nameof(line), "Use either a price override or a manual discount, not both.");
            if (line.OverrideUnitPrice is decimal overridePrice
                && (overridePrice < 0 || decimal.Round(overridePrice, 2) != overridePrice))
                throw new RequestValidationException(nameof(line.OverrideUnitPrice), "Override price must be non-negative with at most 2 decimal places.");
            if (line.DiscountPercent is decimal discount && (discount is < 0 or > 100 || decimal.Round(discount, 2) != discount))
                throw new RequestValidationException(nameof(line.DiscountPercent), "Discount must be between 0 and 100 with at most 2 decimal places.");
            var hasAdjustment = line.OverrideUnitPrice is not null || line.DiscountPercent is > 0;
            var reason = Clean(line.AdjustmentReason);
            if (hasAdjustment && reason is null)
                throw new RequestValidationException(nameof(line.AdjustmentReason), "A reason is required for a one-time adjustment.");
            if (hasAdjustment && !input.PreviouslyAuthorized)
                await guard.RequireAsync(PermissionCodes.PricingOverride, ct);

            var overrideInput = line.OverrideUnitPrice is decimal unitOverride
                ? new PricingOverrideInput(unitOverride, reason!, tenant.CurrentUserId, now)
                : null;
            var price = (await pricing.ResolveAsync(new PricingQuery(
                order.CustomerId, [(line.ProductSkuId, (decimal?)line.Quantity)], null, null, overrideInput), ct))[0];
            if (price.Status != "priced" || price.SellingPrice is not decimal sellingPrice)
                throw new BusinessRuleViolationException(price.Message, "price_not_available", price);
            var basePrice = overrideInput is null ? sellingPrice : price.BasePrice ?? sellingPrice;
            var unitPrice = overrideInput is not null
                ? overrideInput.Price
                : line.DiscountPercent is decimal percent
                    ? Round(basePrice * (100m - percent) / 100m)
                    : basePrice;
            resolved.Add((input, item, basePrice, unitPrice, price.PricingSource, JsonSerializer.Serialize(price, JsonOptions)));
        }

        foreach (var adjustment in order.PriceAdjustments.ToList()) orders.Remove(adjustment);
        order.PriceAdjustments.Clear();
        var resolvedSkuIds = resolved.Select(x => x.Sku.Sku.ProductSkuId).ToHashSet();
        foreach (var item in order.Items.Where(x => !resolvedSkuIds.Contains(x.ProductSkuId)).ToList())
        {
            orders.Remove(item);
            order.Items.Remove(item);
        }

        var tax = await gst.CalculateAsync(order.ShopId, new GstCalculationRequest
        {
            PlaceOfSupplyState = order.PlaceOfSupplyState ?? shop.ShopState ?? string.Empty,
            Lines = resolved.Select(x => new GstCalculationLineRequest
            {
                ProductSkuId = x.Sku.Sku.ProductSkuId,
                Quantity = x.Input.Request.Quantity,
                UnitPrice = x.UnitPrice,
            }).ToList(),
        }, ct);
        var taxBySku = tax.Lines.ToDictionary(x => x.ProductSkuId);
        foreach (var item in resolved)
        {
            var line = item.Input.Request;
            var taxLine = taxBySku[item.Sku.Sku.ProductSkuId];
            var orderItem = existingItemsBySku.TryGetValue(item.Sku.Sku.ProductSkuId, out var existing)
                ? existing
                : new OrderItem
                {
                    ProductNameSnapshot = item.Sku.ProductName,
                    SkuCodeSnapshot = item.Sku.Sku.SkuCode,
                    UnitNameSnapshot = item.Sku.UnitName,
                };
            orderItem.TenantId = order.TenantId;
            orderItem.ShopId = order.ShopId;
            orderItem.OrderId = order.OrderId;
            orderItem.ProductId = item.Sku.Sku.ProductId;
            orderItem.ProductSkuId = item.Sku.Sku.ProductSkuId;
            orderItem.ProductNameSnapshot = item.Sku.ProductName;
            orderItem.SkuCodeSnapshot = item.Sku.Sku.SkuCode;
            orderItem.VariantSnapshot = item.Sku.VariantName;
            orderItem.PackagingSnapshot = item.Sku.PackagingName;
            orderItem.UnitNameSnapshot = item.Sku.UnitName;
            orderItem.Quantity = line.Quantity;
            orderItem.BaseUnitPrice = item.BasePrice;
            orderItem.UnitPrice = item.UnitPrice;
            orderItem.OverrideUnitPrice = line.OverrideUnitPrice;
            orderItem.ManualDiscountPercent = line.DiscountPercent ?? 0;
            orderItem.AdjustmentReason = Clean(line.AdjustmentReason);
            orderItem.DiscountAmount = Math.Max(0, Round((item.BasePrice - item.UnitPrice) * line.Quantity));
            orderItem.TaxableAmount = taxLine.TaxableAmount;
            orderItem.CgstAmount = taxLine.CgstAmount;
            orderItem.SgstAmount = taxLine.SgstAmount;
            orderItem.IgstAmount = taxLine.IgstAmount;
            orderItem.TaxAmount = taxLine.TotalTaxAmount;
            orderItem.FinalLineAmount = taxLine.FinalLineAmount;
            orderItem.PricingSource = item.PricingSource;
            orderItem.PriceSnapshotJson = item.PriceJson;
            orderItem.TaxSnapshotJson = JsonSerializer.Serialize(taxLine.TaxSnapshot, JsonOptions);
            if (!order.Items.Contains(orderItem))
            {
                order.Items.Add(orderItem);
            }
            if (line.OverrideUnitPrice is not null || line.DiscountPercent is > 0)
            {
                var type = line.OverrideUnitPrice is not null ? "price_override" : "manual_discount";
                var adjustmentAmount = line.OverrideUnitPrice is not null
                    ? Round(Math.Abs(item.BasePrice - item.UnitPrice) * line.Quantity)
                    : orderItem.DiscountAmount;
                order.PriceAdjustments.Add(new OrderPriceAdjustment
                {
                    TenantId = order.TenantId,
                    ShopId = order.ShopId,
                    OrderId = order.OrderId,
                    OrderItemId = orderItem.OrderItemId,
                    AdjustmentType = type,
                    Amount = adjustmentAmount,
                    Reason = Clean(line.AdjustmentReason)!,
                    CreatedByUserId = tenant.CurrentUserId!.Value,
                    CreatedAt = now,
                });
            }
        }

        order.Subtotal = Round(order.Items.Sum(x => x.BaseUnitPrice * x.Quantity));
        order.DiscountAmount = Round(order.Items.Sum(x => x.DiscountAmount));
        order.TaxableAmount = tax.Summary.TotalTaxableAmount;
        order.TaxAmount = tax.Summary.TotalTax;
        order.GrandTotal = tax.Summary.GrandTotal;
    }

    private static IReadOnlyList<string> AllowedTransitions(Order order) => order.Status switch
    {
        OrderStatusCodes.Draft => [OrderStatusCodes.PendingConfirmation, OrderStatusCodes.Confirmed, OrderStatusCodes.Cancelled],
        OrderStatusCodes.PendingConfirmation => [OrderStatusCodes.Confirmed, OrderStatusCodes.Cancelled],
        OrderStatusCodes.Confirmed => [OrderStatusCodes.Processing, OrderStatusCodes.Cancelled],
        OrderStatusCodes.Processing => order.FulfillmentType == "collection"
            ? [OrderStatusCodes.ReadyForCollection, OrderStatusCodes.Cancelled]
            : [OrderStatusCodes.Completed, OrderStatusCodes.Cancelled],
        OrderStatusCodes.ReadyForCollection => [OrderStatusCodes.Completed, OrderStatusCodes.Cancelled],
        _ => [],
    };

    private static void ValidateTransition(Order order, string nextStatus)
    {
        if (!AllowedTransitions(order).Contains(nextStatus, StringComparer.Ordinal))
            throw InvalidTransition(order.Status, nextStatus);
        if (order.FulfillmentType == "collection" && nextStatus == OrderStatusCodes.Completed
            && order.Status != OrderStatusCodes.ReadyForCollection)
            throw InvalidTransition(order.Status, nextStatus);
    }

    private static bool IsFulfillmentLockPoint(Order order, string nextStatus) =>
        order.FulfillmentType == "collection"
            ? nextStatus == OrderStatusCodes.ReadyForCollection
            : nextStatus == OrderStatusCodes.Processing;

    private static void LockPrices(Order order, DateTimeOffset now)
    {
        order.PricesLockedAt = now;
        foreach (var item in order.Items) item.PriceLockedAt = now;
    }

    private void Transition(Order order, string nextStatus, string? remark, DateTimeOffset now)
    {
        order.StatusHistory.Add(new OrderStatusHistory
        {
            TenantId = order.TenantId,
            ShopId = order.ShopId,
            OrderId = order.OrderId,
            PreviousStatus = order.Status == nextStatus ? null : order.Status,
            NewStatus = nextStatus,
            ChangedByUserId = tenant.CurrentUserId!.Value,
            Remark = Clean(remark),
            ChangedAt = now,
        });
        order.Status = nextStatus;
        order.UpdatedAt = now;
    }

    private void RecordStatus(Order order, string? previous, string status, string? remark, DateTimeOffset now) =>
        order.StatusHistory.Add(new OrderStatusHistory
        {
            TenantId = order.TenantId,
            ShopId = order.ShopId,
            OrderId = order.OrderId,
            PreviousStatus = previous,
            NewStatus = status,
            ChangedByUserId = tenant.CurrentUserId!.Value,
            Remark = Clean(remark),
            ChangedAt = now,
        });

    private static void AddNote(Order order, string? note, DateTimeOffset now)
    {
        var text = Clean(note);
        if (text is null) return;
        order.Notes.Add(new OrderNote
        {
            TenantId = order.TenantId,
            ShopId = order.ShopId,
            OrderId = order.OrderId,
            Note = text,
            CreatedByUserId = order.CreatedByUserId,
            CreatedAt = now,
        });
    }

    private static List<LineInput> ExistingLines(Order order) => order.Items.Select(ToInput).ToList();

    private static LineInput ToInput(OrderItem item) => new(new OrderItemRequest
    {
        ProductSkuId = item.ProductSkuId,
        Quantity = item.Quantity,
        DiscountPercent = item.ManualDiscountPercent,
        OverrideUnitPrice = item.OverrideUnitPrice,
        AdjustmentReason = item.AdjustmentReason,
    }, true);

    private static void EnsureNoDuplicateSkus(IReadOnlyCollection<LineInput> inputs)
    {
        if (inputs.Select(x => x.Request.ProductSkuId).Distinct().Count() != inputs.Count)
            throw new RequestValidationException(nameof(inputs), "Add each SKU once per order; combine its quantity on that line.");
    }

    private static OrderResponse Map(Order order, string customerName)
    {
        var responseItems = order.Items.Select(item =>
        {
            var tax = Deserialize<GstTaxSnapshot>(item.TaxSnapshotJson);
            return new OrderItemResponse(
                item.OrderItemId, item.ProductId, item.ProductSkuId, item.ProductNameSnapshot, item.SkuCodeSnapshot,
                item.VariantSnapshot, item.PackagingSnapshot, item.UnitNameSnapshot, item.Quantity,
                item.BaseUnitPrice, item.UnitPrice, item.OverrideUnitPrice, item.ManualDiscountPercent,
                item.AdjustmentReason, item.DiscountAmount,
                item.TaxableAmount, tax?.GstRate ?? 0, item.CgstAmount, item.SgstAmount, item.IgstAmount,
                item.TaxAmount, item.FinalLineAmount, item.PricingSource,
                ParseJson(item.PriceSnapshotJson), ParseJson(item.TaxSnapshotJson), item.PriceLockedAt);
        }).ToList();
        return new OrderResponse(
            order.OrderId, order.OrderNumber, order.CustomerId, customerName, order.Status,
            order.IsBulkOrder, order.FulfillmentType, order.ExpectedFulfillmentDate,
            order.PlaceOfSupplyState, ParseJson(order.DeliveryAddressSnapshot),
            order.Subtotal, order.DiscountAmount, order.TaxableAmount,
            order.Items.Sum(x => x.CgstAmount), order.Items.Sum(x => x.SgstAmount), order.Items.Sum(x => x.IgstAmount),
            order.TaxAmount, order.GrandTotal, order.PaymentStatus, order.CreatedByUserId, order.ConfirmedByUserId,
            order.CreatedAt, order.UpdatedAt, order.ConfirmedAt, order.PricesLockedAt, order.CompletedAt,
            order.CancelledAt, order.CancellationReason, order.RemainingClosedByUserId, order.RemainingClosedAt,
            order.RemainingCloseReason, responseItems,
            order.Notes.OrderBy(x => x.CreatedAt).Select(x => new OrderNoteResponse(x.OrderNoteId, x.Note, x.CreatedByUserId, x.CreatedAt)).ToList(),
            order.PriceAdjustments.Select(x => new OrderPriceAdjustmentResponse(
                x.OrderPriceAdjustmentId, x.OrderItemId, x.AdjustmentType, x.Amount, x.Reason, x.CreatedByUserId, x.CreatedAt)).ToList(),
            order.StatusHistory.OrderBy(x => x.ChangedAt).Select(x => new OrderStatusHistoryResponse(
                x.OrderStatusHistoryId, x.PreviousStatus, x.NewStatus, x.ChangedByUserId, x.Remark, x.ChangedAt)).ToList());
    }

    private async Task<OrderShopSettings> RequireShopAsync(CancellationToken ct)
    {
        var shopId = tenant.CurrentShopId ?? throw new PermissionDeniedException("Select a shop before managing orders.");
        return await orders.GetShopSettingsAsync(shopId, ct) ?? throw new ResourceNotFoundException("Shop not found.");
    }

    private async Task<Order> RequireOrderAsync(Guid id, CancellationToken ct) =>
        await orders.GetAsync(id, ct) ?? throw new ResourceNotFoundException("Order not found.");

    private async Task<CustomerResponse> RequireCustomerAsync(Guid? customerId, Guid shopId, CancellationToken ct)
    {
        if (customerId is not Guid id)
            throw new RequestValidationException(nameof(customerId), "Select an existing customer or create a new one.");
        if (!await orders.CustomerBelongsToShopAsync(id, shopId, ct))
            throw new ResourceNotFoundException("Customer not found in this shop.");
        if (!await orders.CustomerIsActiveAsync(id, ct))
            throw new RequestValidationException(nameof(customerId), "An inactive customer cannot be used for a new order.");
        return await customers.GetAsync(id, ct);
    }

    private async Task<string> CustomerNameAsync(Guid customerId, CancellationToken ct) =>
        await orders.GetCustomerNameAsync(customerId, ct) ?? throw new ResourceNotFoundException("Customer not found.");

    private static void RequireDraft(Order order)
    {
        if (order.Status != OrderStatusCodes.Draft || order.PricesLockedAt is not null)
            throw new BusinessRuleViolationException("Only an unlocked draft order can be edited.", "order_not_editable");
    }

    private static void ValidateOrderInputs(
        string fulfillmentType, string? placeOfSupply, OrderDeliveryAddressRequest? address, IReadOnlyList<OrderItemRequest> items)
    {
        if (fulfillmentType is not ("delivery" or "collection"))
            throw new RequestValidationException(nameof(fulfillmentType), "Choose delivery or collection.");
        if (fulfillmentType == "delivery" && address is null)
            throw new RequestValidationException(nameof(address), "A delivery address is required for delivery orders.");
        if (items.Count is 0 or > MaxLines)
            throw new RequestValidationException(nameof(items), $"Add between 1 and {MaxLines} order items.");
        if (items.Any(x => x.ProductSkuId == Guid.Empty || x.Quantity <= 0))
            throw new RequestValidationException(nameof(items), "Every line needs an exact SKU and a positive quantity.");
        if (placeOfSupply?.Length > 100)
            throw new RequestValidationException(nameof(placeOfSupply), "Place of supply must be at most 100 characters.");
    }

    private static string? SerializeAddress(OrderDeliveryAddressRequest? address) =>
        address is null ? null : JsonSerializer.Serialize(new
        {
            address.AddressLine1,
            address.AddressLine2,
            address.City,
            address.State,
            address.PinCode,
            address.ContactName,
            address.ContactPhone,
        }, JsonOptions);

    private static JsonElement? ParseJson(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        using var document = JsonDocument.Parse(value);
        return document.RootElement.Clone();
    }

    private static T? Deserialize<T>(string? value) =>
        string.IsNullOrWhiteSpace(value) ? default : JsonSerializer.Deserialize<T>(value, JsonOptions);

    private static BusinessRuleViolationException InvalidTransition(string current, string next) =>
        new($"Cannot transition an order from '{current}' to '{next}'.", "invalid_order_transition");

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private static decimal Round(decimal amount) => decimal.Round(amount, 2, MidpointRounding.AwayFromZero);

    private sealed record LineInput(OrderItemRequest Request, bool PreviouslyAuthorized);
}
