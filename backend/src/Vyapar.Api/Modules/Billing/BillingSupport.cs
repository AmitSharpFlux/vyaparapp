using System.Text.Json;
using Vyapar.Api.Modules.Billing.DTOs;
using Vyapar.Api.Modules.Pricing;
using Vyapar.Application.Billing;
using Vyapar.Application.Common.Exceptions;
using Vyapar.Application.Common.Interfaces;
using Vyapar.Application.Orders;
using Vyapar.Domain.Entities.Billing;
using Vyapar.Domain.Entities.Orders;
using Vyapar.Domain.Entities.Shops;

namespace Vyapar.Api.Modules.Billing;

/// <summary>Shared rules for invoices and payments: shop calendar, payment application, order sync and mapping.</summary>
public sealed class BillingSupport(
    IBillingRepository billing,
    IOrderRepository orders,
    ITenantContext tenant,
    TimeProvider clock)
{
    internal static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly string[] AgeingBuckets = ["current", "1_30", "31_60", "61_90", "over_90"];

    public Guid TenantId => tenant.CurrentTenantId ?? throw new PermissionDeniedException("Select a business before performing this action.");
    public Guid ShopId => tenant.CurrentShopId ?? throw new PermissionDeniedException("Select a shop before performing this action.");
    public Guid UserId => tenant.CurrentUserId ?? throw new PermissionDeniedException("Sign in to perform this action.");
    public DateTimeOffset Now => clock.GetUtcNow();

    public async Task<Shop> ShopAsync(CancellationToken ct) =>
        await billing.GetShopWithSettingsAsync(ShopId, ct) ?? throw new ResourceNotFoundException("Shop not found.");

    /// <summary>Today in the shop's time zone (falls back to UTC), used for invoice, due and payment dates.</summary>
    public DateOnly Today(Shop shop) => PricingContext.Today(shop.Setting?.TimeZone, Now);

    public DateOnly LocalDate(Shop shop, DateTimeOffset instant) => PricingContext.Today(shop.Setting?.TimeZone, instant);

    /// <summary>
    /// Applies a signed paid-amount change to a locked invoice: maintains paid/outstanding totals and status,
    /// invalidates the cached PDF and appends an audit row.
    /// </summary>
    public void ApplyPayment(Invoice invoice, decimal delta, string remark)
    {
        if (invoice.Status != InvoiceStatuses.Issued)
            throw new BusinessRuleViolationException($"Invoice {invoice.InvoiceNumber} is cancelled.", "invoice_cancelled");
        var paid = invoice.AmountPaid + delta;
        if (paid < 0 || paid > invoice.GrandTotal)
            throw new BusinessRuleViolationException(
                $"The payment would exceed the outstanding amount of invoice {invoice.InvoiceNumber}.", "payment_exceeds_outstanding",
                new { invoice.InvoiceId, invoice.InvoiceNumber, invoice.OutstandingAmount });
        var previous = invoice.PaymentStatus;
        invoice.AmountPaid = paid;
        invoice.OutstandingAmount = invoice.GrandTotal - paid;
        invoice.PaymentStatus = InvoiceMath.StoredPaymentStatus(invoice.Status, invoice.GrandTotal, paid);
        Touch(invoice);
        Record(invoice, invoice.Status, previous, remark);
    }

    public void Record(Invoice invoice, string? previousStatus, string? previousPaymentStatus, string remark) =>
        billing.Add(new InvoiceStatusHistory
        {
            TenantId = invoice.TenantId,
            ShopId = invoice.ShopId,
            InvoiceId = invoice.InvoiceId,
            PreviousStatus = previousStatus,
            NewStatus = invoice.Status,
            PreviousPaymentStatus = previousPaymentStatus,
            NewPaymentStatus = invoice.PaymentStatus,
            AmountPaid = invoice.AmountPaid,
            OutstandingAmount = invoice.OutstandingAmount,
            Remark = remark,
            ChangedByUserId = UserId,
            ChangedAt = Now,
        });

    public void Touch(Invoice invoice)
    {
        invoice.DocumentVersion++;
        invoice.UpdatedAt = Now;
    }

    /// <summary>
    /// Keeps <c>orders.payment_status</c> in step with its invoices: <c>paid</c> only when every billable quantity
    /// is invoiced and nothing is outstanding.
    /// </summary>
    public async Task SyncOrderPaymentStatusAsync(IEnumerable<Guid> orderIds, CancellationToken ct)
    {
        foreach (var orderId in orderIds.Distinct())
        {
            var order = await orders.GetAsync(orderId, ct);
            if (order is null) continue;
            if (order.IsBulkOrder) order = await orders.GetBulkOrderAsync(orderId, ct) ?? order;
            var invoices = (await billing.GetOrderInvoicesAsync(orderId, ct))
                .Where(x => x.Status == InvoiceStatuses.Issued).ToList();
            var invoiced = await billing.GetInvoicedQuantitiesAsync(orderId, ct);
            var status = OrderPaymentStatus(order, invoices, invoiced);
            if (order.PaymentStatus == status) continue;
            order.PaymentStatus = status;
            order.UpdatedAt = Now;
        }
    }

    public static string OrderPaymentStatus(Order order, IReadOnlyList<Invoice> activeInvoices, IReadOnlyList<InvoicedQuantity> invoiced)
    {
        var paid = activeInvoices.Sum(x => x.AmountPaid);
        if (paid <= 0) return InvoicePaymentStatuses.Unpaid;
        var outstanding = activeInvoices.Sum(x => x.OutstandingAmount);
        bool fullyInvoiced;
        if (!order.IsBulkOrder)
        {
            fullyInvoiced = activeInvoices.Count > 0;
        }
        else
        {
            var invoicedByItem = invoiced.GroupBy(x => x.OrderItemId).ToDictionary(x => x.Key, x => x.Sum(i => i.Quantity));
            fullyInvoiced = order.Items.All(item =>
            {
                var billable = order.RemainingClosedAt is null
                    ? item.Quantity
                    : order.Fulfillments.Where(f => f.Status != OrderFulfillmentStatuses.Cancelled)
                        .SelectMany(f => f.Items).Where(f => f.OrderItemId == item.OrderItemId).Sum(f => f.FulfilledQuantity);
                return invoicedByItem.GetValueOrDefault(item.OrderItemId) >= billable;
            });
        }
        return outstanding == 0 && fullyInvoiced ? InvoicePaymentStatuses.Paid : InvoicePaymentStatuses.PartiallyPaid;
    }

    public static InvoiceListItemResponse MapListItem(Invoice invoice, DateOnly today)
    {
        var status = InvoiceMath.EffectivePaymentStatus(invoice.PaymentStatus, invoice.DueDate, today);
        return new InvoiceListItemResponse(
            invoice.InvoiceId, invoice.InvoiceNumber, invoice.InvoiceType, invoice.Status, status,
            invoice.InvoiceDate, invoice.DueDate, InvoiceMath.DaysOverdue(status, invoice.DueDate, today),
            invoice.CustomerId, invoice.CustomerNameSnapshot, invoice.OrderId, invoice.OrderNumberSnapshot,
            invoice.CurrencyCode, invoice.GrandTotal, invoice.AmountPaid, invoice.OutstandingAmount);
    }

    public static InvoiceTotalsResponse MapTotals(InvoiceTotals totals) =>
        new(totals.Count, totals.GrandTotal, totals.AmountPaid, totals.OutstandingAmount);

    public static IReadOnlyList<AgeingBucketResponse> Ageing(IEnumerable<(DateOnly DueDate, decimal Outstanding)> open, DateOnly today)
    {
        var buckets = AgeingBuckets.ToDictionary(x => x, _ => (Amount: 0m, Count: 0), StringComparer.Ordinal);
        foreach (var (dueDate, outstanding) in open)
        {
            var bucket = InvoiceMath.AgeingBucket(today.DayNumber - dueDate.DayNumber);
            var current = buckets[bucket];
            buckets[bucket] = (current.Amount + outstanding, current.Count + 1);
        }
        return buckets.Select(x => new AgeingBucketResponse(x.Key, x.Value.Amount, x.Value.Count)).ToList();
    }

    public static IReadOnlyList<GstBreakdownResponse> GstBreakdown(IEnumerable<InvoiceItem> items) =>
        items.GroupBy(x => (x.HsnSacCode, x.GstRate))
            .OrderBy(x => x.Key.GstRate).ThenBy(x => x.Key.HsnSacCode, StringComparer.Ordinal)
            .Select(x => new GstBreakdownResponse(
                x.Key.GstRate, x.Key.HsnSacCode, x.Sum(i => i.TaxableAmount), x.Sum(i => i.CgstAmount),
                x.Sum(i => i.SgstAmount), x.Sum(i => i.IgstAmount), x.Sum(i => i.TaxAmount)))
            .ToList();

    public static IReadOnlyList<InvoicePaymentResponse> MapPayments(
        IReadOnlyList<(PaymentAllocation Allocation, Payment Payment)> allocations)
    {
        var reversed = allocations.Where(x => x.Allocation.ReversesAllocationId is not null)
            .Select(x => x.Allocation.ReversesAllocationId!.Value).ToHashSet();
        return allocations.Select(x => new InvoicePaymentResponse(
            x.Allocation.PaymentAllocationId, x.Payment.PaymentId, x.Payment.PaymentNumber, x.Payment.PaymentDate,
            x.Payment.MethodNameSnapshot, x.Payment.ReferenceNumber, x.Allocation.Amount,
            x.Allocation.ReversesAllocationId is not null, reversed.Contains(x.Allocation.PaymentAllocationId),
            x.Allocation.Reason, x.Payment.Status, x.Allocation.CreatedAt)).ToList();
    }

    public static InvoiceResponse MapDetail(
        Invoice invoice,
        IReadOnlyList<(PaymentAllocation Allocation, Payment Payment)> allocations,
        IReadOnlyDictionary<Guid, string> userNames,
        DateOnly today)
    {
        var status = InvoiceMath.EffectivePaymentStatus(invoice.PaymentStatus, invoice.DueDate, today);
        return new InvoiceResponse(
            invoice.InvoiceId, invoice.InvoiceNumber, invoice.FinancialYear, invoice.InvoiceType, invoice.Status,
            status, status == InvoicePaymentStatuses.Overdue, InvoiceMath.DaysOverdue(status, invoice.DueDate, today),
            invoice.InvoiceDate, invoice.DueDate, invoice.PaymentTermsDays, invoice.PaymentTerms,
            invoice.OrderId, invoice.OrderNumberSnapshot, invoice.CustomerId, invoice.CustomerNameSnapshot,
            invoice.CurrencyCode, invoice.PlaceOfSupplyState,
            ParseJson(invoice.ShopSnapshotJson)!.Value, ParseJson(invoice.CustomerSnapshotJson)!.Value,
            ParseJson(invoice.DeliveryAddressSnapshot),
            invoice.Subtotal, invoice.DiscountAmount, invoice.TaxableAmount, invoice.CgstAmount, invoice.SgstAmount,
            invoice.IgstAmount, invoice.TaxAmount, invoice.AdjustmentAmount, invoice.GrandTotal, invoice.AmountPaid,
            invoice.OutstandingAmount, IndianAmountInWords.Convert(invoice.GrandTotal, invoice.CurrencyCode),
            invoice.Notes, invoice.TermsAndConditions, invoice.FooterText, invoice.PaymentInstructions,
            invoice.CreatedByUserId, invoice.CreatedAt, invoice.CancelledByUserId, invoice.CancelledAt, invoice.CancellationReason,
            invoice.Items.OrderBy(x => x.LineNumber).Select(MapItem).ToList(),
            invoice.Adjustments.OrderBy(x => x.CreatedAt).ThenBy(x => x.AdjustmentType, StringComparer.Ordinal)
                .Select(x => new InvoiceAdjustmentResponse(x.InvoiceAdjustmentId, x.AdjustmentType, x.Description, x.Amount)).ToList(),
            GstBreakdown(invoice.Items),
            MapPayments(allocations),
            invoice.StatusHistory.OrderBy(x => x.ChangedAt).Select(x => new InvoiceStatusHistoryResponse(
                x.InvoiceStatusHistoryId, x.PreviousStatus, x.NewStatus, x.PreviousPaymentStatus, x.NewPaymentStatus,
                x.AmountPaid, x.OutstandingAmount, x.Remark, x.ChangedByUserId,
                userNames.GetValueOrDefault(x.ChangedByUserId), x.ChangedAt)).ToList());
    }

    public static InvoiceItemResponse MapItem(InvoiceItem x) => new(
        x.InvoiceItemId, x.LineNumber, x.OrderItemId, x.OrderFulfillmentId, x.ProductId, x.ProductSkuId,
        x.ProductNameSnapshot, x.SkuCodeSnapshot, x.VariantSnapshot, x.PackagingSnapshot, x.UnitNameSnapshot,
        x.HsnSacCode, x.Quantity, x.BaseUnitPrice, x.UnitPrice, x.DiscountAmount, x.TaxableAmount, x.GstRate,
        x.IsTaxExempt, x.PriceMode, x.CgstAmount, x.SgstAmount, x.IgstAmount, x.TaxAmount, x.FinalLineAmount,
        ParseJson(x.TaxSnapshotJson));

    public static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    public static JsonElement? ParseJson(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        using var document = JsonDocument.Parse(value);
        return document.RootElement.Clone();
    }

    public static T? Deserialize<T>(string? value) =>
        string.IsNullOrWhiteSpace(value) ? default : JsonSerializer.Deserialize<T>(value, JsonOptions);

    public static void RequireMoney(decimal amount, string field)
    {
        if (amount <= 0 || decimal.Round(amount, 2) != amount)
            throw new RequestValidationException(field, "Enter a positive amount with at most 2 decimal places.");
    }
}
