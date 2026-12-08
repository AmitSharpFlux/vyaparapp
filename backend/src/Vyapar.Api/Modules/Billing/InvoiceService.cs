using System.Text.Json;
using Vyapar.Api.Modules.Authorization;
using Vyapar.Api.Modules.Billing.DTOs;
using Vyapar.Application.Billing;
using Vyapar.Application.Common.Exceptions;
using Vyapar.Application.Gst;
using Vyapar.Application.Orders;
using Vyapar.Domain.Entities.Billing;
using Vyapar.Domain.Entities.Gst;
using Vyapar.Domain.Entities.Orders;
using Vyapar.Domain.Entities.Shops;

namespace Vyapar.Api.Modules.Billing;

/// <summary>
/// Issues invoices from confirmed orders. Prices and GST are copied from the stored order or fulfillment
/// snapshots; nothing is re-priced and the order itself is never changed except for its payment status.
/// </summary>
public sealed class InvoiceService(
    IBillingRepository billing,
    IOrderRepository orders,
    BillingSupport support,
    InvoiceNumberingService numbering,
    PermissionGuard guard,
    Vyapar.Application.Returns.ISalesReturnRepository returns)
{
    private static readonly string[] InvoiceableOrderStatuses =
        [OrderStatusCodes.Confirmed, OrderStatusCodes.Processing, OrderStatusCodes.ReadyForCollection, OrderStatusCodes.Completed];

    private static readonly string[] BillableFulfillmentStatuses =
        [OrderFulfillmentStatuses.Completed, OrderFulfillmentStatuses.PartiallyCompleted];

    public Task<InvoiceResponse> GenerateForOrderAsync(Guid orderId, GenerateInvoiceRequest request, CancellationToken ct) =>
        GenerateAsync(orderId, request, bulk: false, fulfillmentIds: null, ct);

    public Task<InvoiceResponse> GenerateForFulfillmentsAsync(Guid orderId, GenerateFulfillmentInvoiceRequest request, CancellationToken ct) =>
        GenerateAsync(orderId, request, bulk: true, request?.FulfillmentIds, ct);

    /// <summary>What would be billed now, without issuing anything. Explains why invoicing is blocked, if it is.</summary>
    public async Task<InvoiceableOrderResponse> GetInvoiceableAsync(Guid orderId, CancellationToken ct)
    {
        await guard.RequireAnyAsync(ct, PermissionCodes.InvoicesView, PermissionCodes.InvoicesCreate);
        var order = await LoadOrderAsync(orderId, ct);
        var shop = await support.ShopAsync(ct);
        var customer = await billing.GetCustomerAsync(order.CustomerId, ct);
        var invoices = await billing.GetOrderInvoicesAsync(orderId, ct);
        var today = support.Today(shop);
        var invoiceSummaries = invoices.Select(x => BillingSupport.MapListItem(x, today)).ToList();
        var invoicedQuantities = await billing.GetInvoicedQuantitiesAsync(orderId, ct);
        List<InvoiceItem> lines = [];
        string? blocked = null;
        string? blockedCode = null;
        try
        {
            EnsureInvoiceable(order);
            lines = BuildLines(order, invoicedQuantities, null, shop);
        }
        catch (BusinessRuleViolationException ex)
        {
            blocked = ex.Message;
            blockedCode = ex.Code;
        }

        var fulfillments = order.Fulfillments.ToDictionary(x => x.OrderFulfillmentId);
        var orderItems = order.Items.ToDictionary(x => x.OrderItemId);
        return new InvoiceableOrderResponse(
            order.OrderId, order.OrderNumber, order.IsBulkOrder, order.Status, order.CustomerId,
            customer?.CustomerName ?? string.Empty, blocked is null, blocked, blockedCode,
            await DefaultTermsDaysAsync(order.CustomerId, shop, ct), shop.Setting?.InvoiceTermsText,
            lines.Select(x =>
            {
                var fulfillment = x.OrderFulfillmentId is Guid id ? fulfillments[id] : null;
                return new InvoiceableLineResponse(
                    x.OrderItemId, x.OrderFulfillmentId, fulfillment?.FulfillmentNumber, fulfillment?.FulfilledDate,
                    x.ProductSkuId, x.ProductNameSnapshot, x.SkuCodeSnapshot, x.UnitNameSnapshot,
                    orderItems[x.OrderItemId].Quantity,
                    invoicedQuantities.Where(q => q.OrderItemId == x.OrderItemId).Sum(q => q.Quantity),
                    x.Quantity, x.UnitPrice, x.DiscountAmount, x.TaxableAmount, x.GstRate, x.TaxAmount, x.FinalLineAmount);
            }).ToList(),
            lines.Sum(x => x.TaxableAmount), lines.Sum(x => x.TaxAmount), lines.Sum(x => x.FinalLineAmount),
            invoiceSummaries);
    }

    public async Task<InvoiceResponse> GetAsync(Guid invoiceId, CancellationToken ct)
    {
        await guard.RequireAsync(PermissionCodes.InvoicesView, ct);
        var invoice = await RequireInvoiceAsync(invoiceId, ct);
        return await DetailAsync(invoice, ct);
    }

    public async Task<IReadOnlyList<InvoiceListItemResponse>> GetOrderInvoicesAsync(Guid orderId, CancellationToken ct)
    {
        await guard.RequireAsync(PermissionCodes.InvoicesView, ct);
        _ = await orders.GetAsync(orderId, ct) ?? throw new ResourceNotFoundException("Order not found.");
        var today = support.Today(await support.ShopAsync(ct));
        return (await billing.GetOrderInvoicesAsync(orderId, ct)).Select(x => BillingSupport.MapListItem(x, today)).ToList();
    }

    public async Task<InvoicePageResponse> SearchAsync(InvoiceListRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.InvoicesView, ct);
        if (request.FromDate > request.ToDate)
            throw new RequestValidationException(nameof(request.FromDate), "Start date must not be after end date.");
        if (request.DueFrom > request.DueTo)
            throw new RequestValidationException(nameof(request.DueFrom), "Due-from date must not be after due-to date.");
        var today = support.Today(await support.ShopAsync(ct));
        var (items, totals) = await billing.SearchInvoicesAsync(new InvoiceSearchCriteria(
            request.InvoiceNumber, request.Customer, request.CustomerId, request.OrderId, request.FromDate, request.ToDate,
            request.DueFrom, request.DueTo, request.PaymentStatus, false, today, request.Page, request.PageSize), ct);
        return new InvoicePageResponse(
            items.Select(x => BillingSupport.MapListItem(x, today)).ToList(), request.Page, request.PageSize,
            totals.Count, (int)Math.Ceiling(totals.Count / (double)request.PageSize), BillingSupport.MapTotals(totals));
    }

    public async Task<InvoiceResponse> CancelAsync(Guid invoiceId, CancelInvoiceRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.InvoicesCancel, ct);
        var reason = BillingSupport.Clean(request.Reason)
            ?? throw new RequestValidationException(nameof(request.Reason), "A cancellation reason is required.");
        await using var transaction = await billing.BeginTransactionAsync(ct);
        await billing.LockInvoicesAsync(support.TenantId, support.ShopId, [invoiceId], ct);
        var invoice = await RequireInvoiceAsync(invoiceId, ct);
        if (invoice.Status == InvoiceStatuses.Cancelled)
            throw new BusinessRuleViolationException("This invoice is already cancelled.", "invoice_already_cancelled");
        if (invoice.AmountPaid != 0)
            throw new BusinessRuleViolationException(
                "Payments are allocated to this invoice. Reverse or unallocate them before cancelling.", "invoice_has_payments",
                new { invoice.AmountPaid });
        // Goods returned against an invoice are settled by a credit note; the invoice itself must stay as issued.
        if (await returns.InvoiceHasActiveReturnsAsync(invoiceId, ct))
            throw new BusinessRuleViolationException(
                "This invoice has sales returns. Cancel or reject them before cancelling the invoice.", "invoice_has_returns");

        var previousStatus = invoice.Status;
        var previousPaymentStatus = invoice.PaymentStatus;
        invoice.Status = InvoiceStatuses.Cancelled;
        invoice.PaymentStatus = InvoicePaymentStatuses.Cancelled;
        invoice.OutstandingAmount = 0;
        invoice.CancelledAt = support.Now;
        invoice.CancelledByUserId = support.UserId;
        invoice.CancellationReason = reason;
        support.Touch(invoice);
        support.Record(invoice, previousStatus, previousPaymentStatus, "Cancelled: " + reason);
        await billing.SaveChangesAsync(ct);
        await support.SyncOrderPaymentStatusAsync([invoice.OrderId], ct);
        await billing.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return await DetailAsync(await RequireInvoiceAsync(invoiceId, ct), ct);
    }

    internal async Task<InvoiceResponse> DetailAsync(Invoice invoice, CancellationToken ct)
    {
        var allocations = await billing.GetInvoiceAllocationsAsync(invoice.InvoiceId, ct);
        var names = await billing.GetUserNamesAsync(invoice.StatusHistory.Select(x => x.ChangedByUserId).Distinct().ToList(), ct);
        var today = support.Today(await support.ShopAsync(ct));
        return BillingSupport.MapDetail(invoice, allocations, names, today);
    }

    private async Task<InvoiceResponse> GenerateAsync(
        Guid orderId, GenerateInvoiceRequest request, bool bulk, IReadOnlyList<Guid>? fulfillmentIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.InvoicesCreate, ct);
        if (request.Adjustments.Any(x => x.AdjustmentType == InvoiceAdjustmentTypes.Discount))
            await guard.RequireAsync(PermissionCodes.PricingOverride, ct);
        ValidateAdjustments(request.Adjustments);

        await using var transaction = await billing.BeginTransactionAsync(ct);
        // The order row lock serialises every invoice for this order, so the same quantity cannot be billed twice
        // by concurrent requests; a database trigger re-checks the quantities as a second line of defence.
        await orders.LockOrderForUpdateAsync(support.TenantId, support.ShopId, orderId, ct);
        var order = await LoadOrderAsync(orderId, ct);
        if (order.IsBulkOrder != bulk)
            throw new BusinessRuleViolationException(
                bulk ? "This is a normal order. Generate a full-order invoice instead." : "Bulk orders are invoiced from their recorded fulfillments.",
                bulk ? "not_a_bulk_order" : "bulk_order_requires_fulfillment_invoice");
        EnsureInvoiceable(order);
        var shop = await support.ShopAsync(ct);
        var lines = BuildLines(order, await billing.GetInvoicedQuantitiesAsync(orderId, ct), fulfillmentIds, shop);

        var today = support.Today(shop);
        var invoiceDate = request.InvoiceDate ?? today;
        if (invoiceDate > today)
            throw new RequestValidationException(nameof(request.InvoiceDate), "The invoice date cannot be in the future.");
        if (invoiceDate < support.LocalDate(shop, order.CreatedAt))
            throw new RequestValidationException(nameof(request.InvoiceDate), "The invoice date cannot be before the order date.");
        var termsDays = request.PaymentTermsDays ?? await DefaultTermsDaysAsync(order.CustomerId, shop, ct);
        var customer = await billing.GetCustomerAsync(order.CustomerId, ct)
            ?? throw new ResourceNotFoundException("Customer not found.");

        var number = await numbering.NextAsync(shop, invoiceDate, ct);
        var invoice = new Invoice
        {
            TenantId = order.TenantId,
            ShopId = order.ShopId,
            CustomerId = order.CustomerId,
            OrderId = order.OrderId,
            InvoiceNumber = number.InvoiceNumber,
            SequenceKey = number.PeriodKey,
            SequenceNumber = number.SequenceNumber,
            FinancialYear = number.FinancialYear,
            InvoiceType = bulk ? InvoiceTypes.Fulfillment : InvoiceTypes.FullOrder,
            InvoiceDate = invoiceDate,
            DueDate = invoiceDate.AddDays(termsDays),
            PaymentTermsDays = termsDays,
            PaymentTerms = BillingSupport.Clean(request.PaymentTerms) ?? (termsDays == 0 ? "Due on receipt" : $"Net {termsDays} days"),
            CurrencyCode = (shop.Setting?.CurrencyCode ?? "INR").Trim().ToUpperInvariant(),
            PlaceOfSupplyState = order.PlaceOfSupplyState ?? shop.State,
            OrderNumberSnapshot = order.OrderNumber,
            CustomerNameSnapshot = customer.CustomerName,
            ShopSnapshotJson = JsonSerializer.Serialize(new
            {
                name = shop.Setting?.DisplayName ?? shop.ShopName,
                legalName = shop.LegalBusinessName,
                address = shop.Address,
                city = shop.City,
                state = shop.State,
                pincode = shop.Pincode,
                country = shop.Country,
                gstin = shop.GstNumber,
                pan = shop.PanNumber,
                phone = shop.PhoneNumber,
                email = shop.Email,
                logoStorageKey = shop.LogoStorageKey,
            }, BillingSupport.JsonOptions),
            CustomerSnapshotJson = JsonSerializer.Serialize(new
            {
                customerCode = customer.CustomerCode,
                name = customer.CustomerName,
                companyName = customer.CompanyName,
                gstin = customer.Gstin,
                pan = customer.PanNumber,
                mobile = customer.MobileNumber,
                email = customer.Email,
                addressLine1 = customer.BillingAddressLine1,
                addressLine2 = customer.BillingAddressLine2,
                city = customer.City,
                state = customer.State,
                country = customer.Country,
                pinCode = customer.PinCode,
            }, BillingSupport.JsonOptions),
            DeliveryAddressSnapshot = order.DeliveryAddressSnapshot,
            Notes = BillingSupport.Clean(request.Notes),
            TermsAndConditions = BillingSupport.Clean(request.TermsAndConditions) ?? shop.Setting?.InvoiceTermsText,
            FooterText = shop.Setting?.InvoiceFooterText,
            PaymentInstructions = shop.Setting?.InvoicePaymentInstructions,
            ShowLogo = shop.Setting?.ShowLogoOnInvoice ?? true,
            CreatedByUserId = support.UserId,
            CreatedAt = support.Now,
            UpdatedAt = support.Now,
        };

        var lineNumber = 0;
        foreach (var line in lines)
        {
            line.TenantId = invoice.TenantId;
            line.ShopId = invoice.ShopId;
            line.InvoiceId = invoice.InvoiceId;
            line.LineNumber = ++lineNumber;
            line.CreatedAt = support.Now;
            invoice.Items.Add(line);
        }

        invoice.Subtotal = InvoiceMath.Round(lines.Sum(x => x.BaseUnitPrice * x.Quantity));
        invoice.DiscountAmount = lines.Sum(x => x.DiscountAmount);
        invoice.TaxableAmount = lines.Sum(x => x.TaxableAmount);
        invoice.CgstAmount = lines.Sum(x => x.CgstAmount);
        invoice.SgstAmount = lines.Sum(x => x.SgstAmount);
        invoice.IgstAmount = lines.Sum(x => x.IgstAmount);
        invoice.TaxAmount = lines.Sum(x => x.TaxAmount);
        var linesTotal = lines.Sum(x => x.FinalLineAmount);

        foreach (var adjustment in request.Adjustments)
            AddAdjustment(invoice, adjustment.AdjustmentType, adjustment.Description.Trim(),
                adjustment.AdjustmentType == InvoiceAdjustmentTypes.Discount ? -adjustment.Amount : adjustment.Amount);
        var beforeRoundOff = linesTotal + invoice.Adjustments.Sum(x => x.Amount);
        if (request.RoundOff && InvoiceMath.RoundOffToRupee(beforeRoundOff) is var roundOff and not 0)
            AddAdjustment(invoice, InvoiceAdjustmentTypes.RoundOff, "Round off", roundOff);
        invoice.AdjustmentAmount = invoice.Adjustments.Sum(x => x.Amount);
        invoice.GrandTotal = linesTotal + invoice.AdjustmentAmount;
        if (invoice.GrandTotal < 0)
            throw new RequestValidationException(nameof(request.Adjustments), "Discounts cannot exceed the invoice total.");
        invoice.AmountPaid = 0;
        invoice.OutstandingAmount = invoice.GrandTotal;
        invoice.PaymentStatus = InvoiceMath.StoredPaymentStatus(invoice.Status, invoice.GrandTotal, 0);

        billing.Add(invoice);
        support.Record(invoice, null, null, bulk
            ? $"Issued for fulfilled quantities of bulk order {order.OrderNumber}."
            : $"Issued for order {order.OrderNumber}.");
        await billing.SaveChangesAsync(ct);
        await support.SyncOrderPaymentStatusAsync([order.OrderId], ct);
        await billing.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return await DetailAsync(await RequireInvoiceAsync(invoice.InvoiceId, ct), ct);
    }

    private void AddAdjustment(Invoice invoice, string type, string description, decimal amount) =>
        invoice.Adjustments.Add(new InvoiceAdjustment
        {
            TenantId = invoice.TenantId,
            ShopId = invoice.ShopId,
            InvoiceId = invoice.InvoiceId,
            AdjustmentType = type,
            Description = description,
            Amount = amount,
            CreatedByUserId = support.UserId,
            CreatedAt = support.Now,
        });

    private static void ValidateAdjustments(IReadOnlyList<InvoiceAdjustmentRequest> adjustments)
    {
        if (adjustments.Count > 10)
            throw new RequestValidationException(nameof(adjustments), "Add at most 10 adjustments.");
        foreach (var adjustment in adjustments)
        {
            if (adjustment.AdjustmentType is not (InvoiceAdjustmentTypes.Discount or InvoiceAdjustmentTypes.Charge))
                throw new RequestValidationException(nameof(adjustment.AdjustmentType), "Adjustments are discounts or charges.");
            if (string.IsNullOrWhiteSpace(adjustment.Description))
                throw new RequestValidationException(nameof(adjustment.Description), "Describe each adjustment.");
            BillingSupport.RequireMoney(adjustment.Amount, nameof(adjustment.Amount));
        }
    }

    private async Task<int> DefaultTermsDaysAsync(Guid customerId, Shop shop, CancellationToken ct)
    {
        var credit = await billing.GetCustomerCreditAsync(customerId, ct);
        var days = credit is { CreditAllowed: true } ? credit.PaymentDueDays : shop.Setting?.DefaultPaymentTermsDays ?? 0;
        return Math.Clamp(days, 0, 365);
    }

    private async Task<Order> LoadOrderAsync(Guid orderId, CancellationToken ct)
    {
        var order = await orders.GetAsync(orderId, ct) ?? throw new ResourceNotFoundException("Order not found.");
        return order.IsBulkOrder ? await orders.GetBulkOrderAsync(orderId, ct) ?? order : order;
    }

    private async Task<Invoice> RequireInvoiceAsync(Guid invoiceId, CancellationToken ct) =>
        await billing.GetInvoiceAsync(invoiceId, ct) ?? throw new ResourceNotFoundException("Invoice not found.");

    private static void EnsureInvoiceable(Order order)
    {
        if (!InvoiceableOrderStatuses.Contains(order.Status, StringComparer.Ordinal))
            throw new BusinessRuleViolationException(
                order.Status == OrderStatusCodes.Cancelled
                    ? "A cancelled order cannot be invoiced."
                    : "Only confirmed orders can be invoiced.",
                "order_not_invoiceable");
        if (order.PricesLockedAt is null)
            throw new BusinessRuleViolationException(
                "Order prices are not locked yet (the shop locks prices at fulfillment). Move the order to its fulfillment step first.",
                "order_prices_not_locked");
    }

    /// <summary>Builds unsaved invoice lines for everything still billable on the order.</summary>
    private static List<InvoiceItem> BuildLines(
        Order order, List<InvoicedQuantity> invoiced, IReadOnlyList<Guid>? fulfillmentIds, Shop shop)
    {
        if (!order.IsBulkOrder)
        {
            if (invoiced.Count > 0)
                throw new BusinessRuleViolationException("This order already has an issued invoice.", "order_already_invoiced");
            return order.Items.OrderBy(x => x.CreatedAt).ThenBy(x => x.ProductNameSnapshot, StringComparer.Ordinal)
                .Select(FromOrderItem).ToList();
        }

        var billable = order.Fulfillments
            .Where(x => BillableFulfillmentStatuses.Contains(x.Status, StringComparer.Ordinal))
            .ToDictionary(x => x.OrderFulfillmentId);
        if (fulfillmentIds is { Count: > 0 })
        {
            if (fulfillmentIds.Distinct().Count() != fulfillmentIds.Count)
                throw new RequestValidationException(nameof(fulfillmentIds), "List each fulfillment once.");
            foreach (var id in fulfillmentIds)
            {
                if (order.Fulfillments.All(x => x.OrderFulfillmentId != id))
                    throw new ResourceNotFoundException("Fulfillment not found on this order.");
                if (!billable.ContainsKey(id))
                    throw new BusinessRuleViolationException("Only recorded (completed or partially completed) fulfillments can be invoiced.", "fulfillment_not_recorded");
            }
        }

        var selected = fulfillmentIds is { Count: > 0 } ? fulfillmentIds.Select(x => billable[x]) : billable.Values;
        var invoicedByFulfillmentItem = invoiced.Where(x => x.OrderFulfillmentItemId is not null)
            .ToDictionary(x => x.OrderFulfillmentItemId!.Value, x => x.Quantity);
        var orderItems = order.Items.ToDictionary(x => x.OrderItemId);
        var lines = new List<InvoiceItem>();
        foreach (var fulfillment in selected.OrderBy(x => x.FulfillmentNumber))
        {
            foreach (var item in fulfillment.Items.OrderBy(x => orderItems[x.OrderItemId].ProductNameSnapshot, StringComparer.Ordinal))
            {
                var remaining = item.FulfilledQuantity - invoicedByFulfillmentItem.GetValueOrDefault(item.OrderFulfillmentItemId);
                if (remaining <= 0) continue;
                lines.Add(FromFulfillmentItem(orderItems[item.OrderItemId], fulfillment, item, remaining, shop));
            }
        }

        if (lines.Count == 0)
            throw new BusinessRuleViolationException(
                "There are no fulfilled quantities left to invoice. Record a fulfillment first.", "nothing_to_invoice");
        return lines;
    }

    /// <summary>A normal-order line is copied exactly: the confirmed order amounts are the invoice amounts.</summary>
    private static InvoiceItem FromOrderItem(OrderItem item)
    {
        var tax = BillingSupport.Deserialize<GstTaxSnapshot>(item.TaxSnapshotJson);
        return new InvoiceItem
        {
            OrderId = item.OrderId,
            OrderItemId = item.OrderItemId,
            ProductId = item.ProductId,
            ProductSkuId = item.ProductSkuId,
            ProductNameSnapshot = item.ProductNameSnapshot,
            SkuCodeSnapshot = item.SkuCodeSnapshot,
            VariantSnapshot = item.VariantSnapshot,
            PackagingSnapshot = item.PackagingSnapshot,
            UnitNameSnapshot = item.UnitNameSnapshot,
            HsnSacCode = tax?.HsnSacCode,
            Quantity = item.Quantity,
            BaseUnitPrice = item.BaseUnitPrice,
            UnitPrice = item.UnitPrice,
            DiscountAmount = item.DiscountAmount,
            TaxableAmount = item.TaxableAmount,
            GstRate = tax?.GstRate ?? 0,
            IsTaxExempt = tax?.IsTaxExempt ?? false,
            PriceMode = tax?.PriceMode ?? ShopReferenceData.TaxModeExclusive,
            CgstAmount = item.CgstAmount,
            SgstAmount = item.SgstAmount,
            IgstAmount = item.IgstAmount,
            TaxAmount = item.TaxAmount,
            FinalLineAmount = item.FinalLineAmount,
            PriceSnapshotJson = item.PriceSnapshotJson,
            TaxSnapshotJson = item.TaxSnapshotJson,
        };
    }

    /// <summary>
    /// A fulfillment line bills part of an order line. The unit price, GST rate, price mode and place of supply
    /// come from the fulfillment's stored snapshot; the shared GST calculator only scales them to the quantity.
    /// </summary>
    private static InvoiceItem FromFulfillmentItem(
        OrderItem orderItem, OrderFulfillment fulfillment, OrderFulfillmentItem item, decimal quantity, Shop shop)
    {
        var snapshot = BillingSupport.Deserialize<GstTaxSnapshot>(item.TaxSnapshotJson)
            ?? BillingSupport.Deserialize<GstTaxSnapshot>(orderItem.TaxSnapshotJson);
        var rate = snapshot?.GstRate ?? 0;
        var mode = snapshot?.PriceMode ?? ShopReferenceData.TaxModeExclusive;
        var intraState = snapshot switch
        {
            null => true,
            { IgstAmount: > 0 } => false,
            { CgstAmount: > 0 } => true,
            _ => string.Equals(shop.State?.Trim(), snapshot.PlaceOfSupply.Trim(), StringComparison.OrdinalIgnoreCase),
        };
        var calculation = GstCalculator.Calculate(
            orderItem.ProductSkuId, quantity, item.UnitPrice, rate, mode, intraState,
            snapshot?.IsTaxExempt ?? false, snapshot?.HsnSacCode, snapshot?.PlaceOfSupply ?? string.Empty,
            snapshot?.GstTaxRateId, snapshot?.RateCode);
        // Manual discounts keep their per-unit amount; an amended price (different from the order line) has none.
        var discountPerUnit = orderItem.UnitPrice == item.UnitPrice ? Math.Max(0, orderItem.BaseUnitPrice - orderItem.UnitPrice) : 0;
        return new InvoiceItem
        {
            OrderId = orderItem.OrderId,
            OrderItemId = orderItem.OrderItemId,
            OrderFulfillmentId = fulfillment.OrderFulfillmentId,
            OrderFulfillmentItemId = item.OrderFulfillmentItemId,
            ProductId = orderItem.ProductId,
            ProductSkuId = orderItem.ProductSkuId,
            ProductNameSnapshot = orderItem.ProductNameSnapshot,
            SkuCodeSnapshot = orderItem.SkuCodeSnapshot,
            VariantSnapshot = orderItem.VariantSnapshot,
            PackagingSnapshot = orderItem.PackagingSnapshot,
            UnitNameSnapshot = orderItem.UnitNameSnapshot,
            HsnSacCode = snapshot?.HsnSacCode,
            Quantity = quantity,
            BaseUnitPrice = item.UnitPrice + discountPerUnit,
            UnitPrice = item.UnitPrice,
            DiscountAmount = InvoiceMath.Round(discountPerUnit * quantity),
            TaxableAmount = calculation.TaxableAmount,
            GstRate = rate,
            IsTaxExempt = snapshot?.IsTaxExempt ?? false,
            PriceMode = mode,
            CgstAmount = calculation.CgstAmount,
            SgstAmount = calculation.SgstAmount,
            IgstAmount = calculation.IgstAmount,
            TaxAmount = calculation.TotalTaxAmount,
            FinalLineAmount = calculation.FinalLineAmount,
            PriceSnapshotJson = item.PriceSnapshotJson,
            TaxSnapshotJson = JsonSerializer.Serialize(calculation.Snapshot, BillingSupport.JsonOptions),
        };
    }
}
