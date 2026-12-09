using Vyapar.Api.Modules.Authorization;
using Vyapar.Api.Modules.Billing;
using Vyapar.Api.Modules.Orders;
using Vyapar.Api.Modules.Orders.DTOs;
using Vyapar.Api.Modules.Returns.DTOs;
using Vyapar.Application.Billing;
using Vyapar.Application.Common.Exceptions;
using Vyapar.Application.Returns;
using Vyapar.Domain.Entities.Returns;

namespace Vyapar.Api.Modules.Returns;

/// <summary>
/// Settles approved returns: customer credit, replacements, stock disposition and completion (refunds are in
/// <see cref="RefundService"/>). A return may be settled by any mix of methods up to its total, and is completed only
/// when fully settled, its credit note is issued and every returned unit has a recorded disposition.
/// </summary>
public sealed class SalesReturnResolutionService(
    ISalesReturnRepository returns,
    IBillingRepository billing,
    ReturnSupport support,
    CreditNoteService creditNotes,
    CustomerCreditLedger ledger,
    OrderService orders,
    IReturnInventoryGateway inventory,
    PermissionGuard guard)
{
    private BillingSupport Context => support.Billing;

    /// <summary>Settles part or all of the return as credit the customer can use on future invoices.</summary>
    public async Task<SalesReturnResponse> IssueCreditAsync(Guid salesReturnId, ReturnCustomerCreditRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.ReturnsResolve, ct);
        BillingSupport.RequireMoney(request.Amount, nameof(request.Amount));
        await using var transaction = await billing.BeginTransactionAsync(ct);
        var salesReturn = await support.LockAsync(salesReturnId, ct);
        ReturnSupport.RequireStatus(salesReturn, "credited", SalesReturnStatuses.Approved);
        var note = await creditNotes.EnsureAsync(salesReturn, ct);
        var remarks = BillingSupport.Clean(request.Remarks);
        var entry = await ledger.AppendAsync(salesReturn.CustomerId, CustomerCreditTransactionTypes.Issued, request.Amount,
            new CustomerCreditLedger.CreditLinks(salesReturn.SalesReturnId, note.CreditNoteId, salesReturn.InvoiceId),
            remarks ?? $"Return {salesReturn.ReturnNumber} (credit note {note.CreditNoteNumber})", ct);
        support.Resolve(salesReturn, ReturnResolutionTypes.CustomerCredit, request.Amount, remarks, creditId: entry.CustomerCreditTransactionId);
        support.History(salesReturn, "credited", salesReturn.Status, $"Customer credit of {request.Amount:0.00} issued");
        await returns.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return await support.MapAsync(salesReturnId, ct);
    }

    /// <summary>
    /// Creates a replacement order (a normal draft order, priced and taxed by the order workflow). The unsettled return
    /// value, up to the order total, is issued as customer credit linked to the replacement, to be applied to the
    /// replacement invoice; the price difference is what the customer still pays. A cheaper replacement leaves the
    /// rest of the return open for a refund or credit.
    /// </summary>
    public async Task<SalesReturnResponse> CreateReplacementAsync(Guid salesReturnId, CreateReplacementRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.ReturnsResolve, ct);
        if (request.Items.Select(x => x.ProductSkuId).Distinct().Count() != request.Items.Count)
            throw new RequestValidationException(nameof(request.Items), "List each SKU once.");
        await using var transaction = await billing.BeginTransactionAsync(ct);
        var salesReturn = await support.LockAsync(salesReturnId, ct);
        ReturnSupport.RequireStatus(salesReturn, "replaced", SalesReturnStatuses.Approved);
        var unresolved = ReturnSupport.Unresolved(salesReturn);
        if (unresolved <= 0)
            throw new BusinessRuleViolationException("This return is already fully settled.", "return_fully_resolved");
        var invoice = await support.RequireInvoiceAsync(salesReturn.InvoiceId, ct);
        var note = await creditNotes.EnsureAsync(salesReturn, ct);
        await returns.SaveChangesAsync(ct);

        var remarks = BillingSupport.Clean(request.Remarks);
        var order = await orders.CreateDraftAsync(new CreateOrderRequest
        {
            CustomerId = salesReturn.CustomerId,
            FulfillmentType = request.FulfillmentType,
            ExpectedFulfillmentDate = request.ExpectedFulfillmentDate,
            PlaceOfSupplyState = invoice.PlaceOfSupplyState,
            Items = request.Items.Select(x => new OrderItemRequest { ProductSkuId = x.ProductSkuId, Quantity = x.Quantity }).ToList(),
            Note = $"Replacement for return {salesReturn.ReturnNumber} (invoice {invoice.InvoiceNumber})" + (remarks is null ? string.Empty : ": " + remarks),
        }, ct);

        var applied = Math.Min(unresolved, order.GrandTotal);
        var replacement = new ReplacementOrder
        {
            TenantId = salesReturn.TenantId,
            ShopId = salesReturn.ShopId,
            SalesReturnId = salesReturn.SalesReturnId,
            OrderId = order.OrderId,
            OrderNumberSnapshot = order.OrderNumber,
            ReplacementValue = order.GrandTotal,
            AppliedReturnAmount = applied,
            PriceDifference = order.GrandTotal - applied,
            Remarks = remarks,
            CreatedByUserId = Context.UserId,
            CreatedAt = Context.Now,
        };
        if (applied > 0)
        {
            var entry = await ledger.AppendAsync(salesReturn.CustomerId, CustomerCreditTransactionTypes.Issued, applied,
                new CustomerCreditLedger.CreditLinks(salesReturn.SalesReturnId, note.CreditNoteId, salesReturn.InvoiceId,
                    ReplacementOrderId: replacement.ReplacementOrderId),
                $"Return {salesReturn.ReturnNumber}: for replacement order {order.OrderNumber}", ct);
            replacement.CustomerCreditTransactionId = entry.CustomerCreditTransactionId;
            returns.Add(replacement);
            support.Resolve(salesReturn, ReturnResolutionTypes.Replacement, applied, remarks, replacementId: replacement.ReplacementOrderId);
        }
        else
        {
            returns.Add(replacement);
        }
        support.History(salesReturn, "replaced", salesReturn.Status,
            $"Replacement order {order.OrderNumber} worth {order.GrandTotal:0.00}; {applied:0.00} from the return, difference {replacement.PriceDifference:0.00}");
        await returns.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return await support.MapAsync(salesReturnId, ct);
    }

    /// <summary>
    /// Records what happened to returned goods after inspection. Good stock is resellable; damaged, defective and
    /// supplier-return stock is kept in separate buckets. Entries are append-only and cannot exceed the returned quantity.
    /// </summary>
    public async Task<SalesReturnResponse> RecordDispositionAsync(Guid salesReturnId, RecordStockDispositionRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAnyAsync(ct, PermissionCodes.ReturnsCreate, PermissionCodes.ReturnsResolve);
        await using var transaction = await billing.BeginTransactionAsync(ct);
        var salesReturn = await support.LockAsync(salesReturnId, ct);
        ReturnSupport.RequireStatus(salesReturn, "inspected", SalesReturnStatuses.Approved);
        var items = salesReturn.Items.ToDictionary(x => x.SalesReturnItemId);
        foreach (var group in request.Items.GroupBy(x => x.SalesReturnItemId))
        {
            if (!items.TryGetValue(group.Key, out var item))
                throw new RequestValidationException(nameof(request.Items), "Each entry must be a line of this return.");
            var recorded = salesReturn.Dispositions.Where(x => x.SalesReturnItemId == item.SalesReturnItemId).Sum(x => x.Quantity);
            var adding = group.Sum(x => x.Quantity);
            if (group.Any(x => x.Quantity <= 0 || decimal.Round(x.Quantity, 4) != x.Quantity))
                throw new RequestValidationException(nameof(request.Items), "Enter positive quantities with at most 4 decimal places.");
            if (recorded + adding > item.Quantity)
                throw new BusinessRuleViolationException(
                    $"Only {item.Quantity - recorded:0.####} of {item.ProductNameSnapshot} is still to be inspected.", "disposition_exceeds_return",
                    new { item.SalesReturnItemId, returned = item.Quantity, recorded });
        }
        foreach (var entry in request.Items)
        {
            if (!ReturnStockConditions.All.Contains(entry.Condition))
                throw new RequestValidationException(nameof(request.Items), "Unknown stock condition.");
            returns.Add(new SalesReturnStockDisposition
            {
                TenantId = salesReturn.TenantId,
                ShopId = salesReturn.ShopId,
                SalesReturnId = salesReturn.SalesReturnId,
                SalesReturnItemId = entry.SalesReturnItemId,
                Condition = entry.Condition,
                Quantity = entry.Quantity,
                Restockable = entry.Condition == ReturnStockConditions.Good,
                StockBucket = entry.Condition == ReturnStockConditions.Good ? "sellable" : entry.Condition,
                Location = BillingSupport.Clean(entry.Location),
                Notes = BillingSupport.Clean(entry.Notes),
                RecordedByUserId = Context.UserId,
                RecordedAt = Context.Now,
            });
        }
        support.History(salesReturn, "stock_disposed", salesReturn.Status,
            string.Join(", ", request.Items.GroupBy(x => x.Condition).Select(g => $"{g.Sum(x => x.Quantity):0.####} {ReturnSupport.Label(g.Key)}")));
        await returns.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return await support.MapAsync(salesReturnId, ct);
    }

    /// <summary>
    /// Completes a fully settled return. Stock is applied through the inventory gateway: with inventory disabled
    /// nothing is tracked; with it enabled the recorded dispositions are posted to stock in the default warehouse.
    /// </summary>
    public async Task<SalesReturnResponse> CompleteAsync(Guid salesReturnId, SalesReturnRemarkRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.ReturnsResolve, ct);
        await using var transaction = await billing.BeginTransactionAsync(ct);
        var salesReturn = await support.LockAsync(salesReturnId, ct);
        ReturnSupport.RequireStatus(salesReturn, "completed", SalesReturnStatuses.Approved);
        if (await returns.GetCreditNoteForReturnAsync(salesReturnId, ct) is null)
            throw new BusinessRuleViolationException("Issue the credit note before completing the return.", "credit_note_required");
        if (ReturnSupport.Unresolved(salesReturn) != 0)
            throw new BusinessRuleViolationException(
                $"{ReturnSupport.Unresolved(salesReturn):0.00} of the return is not yet refunded, credited or replaced.", "return_not_resolved",
                new { unresolved = ReturnSupport.Unresolved(salesReturn) });
        if (!ReturnSupport.DispositionComplete(salesReturn))
            throw new BusinessRuleViolationException("Record the condition of every returned unit before completing.", "disposition_incomplete");
        var shop = await Context.ShopAsync(ct);
        var previous = salesReturn.Status;
        salesReturn.InventoryStatus = await inventory.ApplyAsync(salesReturn, shop.Setting?.InventoryEnabled ?? false, ct);
        salesReturn.Status = SalesReturnStatuses.Completed;
        salesReturn.CompletedAt = Context.Now;
        salesReturn.CompletedByUserId = Context.UserId;
        support.History(salesReturn, "completed", previous, BillingSupport.Clean(request.Remark));
        await returns.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return await support.MapAsync(salesReturnId, ct);
    }
}
