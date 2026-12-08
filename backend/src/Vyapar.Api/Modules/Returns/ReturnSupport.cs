using Vyapar.Api.Modules.Authorization;
using Vyapar.Api.Modules.Billing;
using Vyapar.Api.Modules.Returns.DTOs;
using Vyapar.Application.Billing;
using Vyapar.Application.Common.Exceptions;
using Vyapar.Application.Returns;
using Vyapar.Domain.Entities.Billing;
using Vyapar.Domain.Entities.Returns;

namespace Vyapar.Api.Modules.Returns;

/// <summary>
/// Shared rules for sales returns: loading and locking, the workflow history, return-line amounts derived from the
/// original invoice snapshots, and mapping to responses.
/// </summary>
public sealed class ReturnSupport(
    ISalesReturnRepository returns,
    IBillingRepository billing,
    BillingSupport billingSupport,
    PermissionGuard guard)
{
    public BillingSupport Billing => billingSupport;

    /// <summary>Loads a return after locking its row; the caller holds a transaction.</summary>
    public async Task<SalesReturn> LockAsync(Guid salesReturnId, CancellationToken ct)
    {
        await returns.LockAsync(billingSupport.TenantId, billingSupport.ShopId, salesReturnId, ct);
        return await RequireAsync(salesReturnId, ct);
    }

    public async Task<SalesReturn> RequireAsync(Guid salesReturnId, CancellationToken ct) =>
        await returns.GetAsync(salesReturnId, ct) ?? throw new ResourceNotFoundException("Sales return not found.");

    public async Task<Invoice> RequireInvoiceAsync(Guid invoiceId, CancellationToken ct) =>
        await billing.GetInvoiceAsync(invoiceId, ct) ?? throw new ResourceNotFoundException("Invoice not found.");

    public static void RequireStatus(SalesReturn salesReturn, string action, params string[] statuses)
    {
        if (!statuses.Contains(salesReturn.Status))
            throw new BusinessRuleViolationException(
                $"Return {salesReturn.ReturnNumber} is {Label(salesReturn.Status)} and cannot be {action}.", "invalid_return_status",
                new { salesReturn.Status, allowed = statuses });
    }

    /// <summary>Appends a workflow history row and stamps the return as changed.</summary>
    public void History(SalesReturn salesReturn, string action, string? previousStatus, string? remark)
    {
        returns.Add(new SalesReturnApproval
        {
            TenantId = salesReturn.TenantId,
            ShopId = salesReturn.ShopId,
            SalesReturnId = salesReturn.SalesReturnId,
            Action = action,
            PreviousStatus = previousStatus,
            NewStatus = salesReturn.Status,
            Remark = remark,
            ActedByUserId = billingSupport.UserId,
            ActedAt = billingSupport.Now,
        });
        salesReturn.UpdatedAt = billingSupport.Now;
    }

    /// <summary>
    /// Builds return lines from the invoice. The returnable quantity of a line is what was invoiced minus what other
    /// active returns already hold. Amounts are the invoice line's amounts pro rata to the quantity, per tax component;
    /// a return that takes the last remaining quantity gets the exact remainder so the returns add up to the line.
    /// </summary>
    public async Task<List<SalesReturnItem>> BuildItemsAsync(
        SalesReturn salesReturn, Invoice invoice, IReadOnlyList<SalesReturnItemRequest> requested, CancellationToken ct)
    {
        if (requested.Select(x => x.InvoiceItemId).Distinct().Count() != requested.Count)
            throw new RequestValidationException("items", "List each invoice line once.");
        var returned = (await returns.GetReturnedTotalsAsync(invoice.InvoiceId, salesReturn.SalesReturnId, ct))
            .ToDictionary(x => x.InvoiceItemId);
        var lines = invoice.Items.ToDictionary(x => x.InvoiceItemId);
        var items = new List<SalesReturnItem>();
        foreach (var request in requested)
        {
            if (!lines.TryGetValue(request.InvoiceItemId, out var line))
                throw new RequestValidationException("items", "Each returned item must be a line of the invoice.");
            if (request.Quantity <= 0 || decimal.Round(request.Quantity, 4) != request.Quantity)
                throw new RequestValidationException("items", "Enter a positive quantity with at most 4 decimal places.");
            var already = returned.GetValueOrDefault(line.InvoiceItemId);
            var available = line.Quantity - (already?.Quantity ?? 0);
            if (request.Quantity > available)
                throw new BusinessRuleViolationException(
                    $"Only {available:0.####} of {line.ProductNameSnapshot} ({line.SkuCodeSnapshot}) can still be returned.",
                    "return_quantity_exceeded",
                    new { line.InvoiceItemId, invoiced = line.Quantity, alreadyReturned = already?.Quantity ?? 0, returnable = available });

            decimal taxable, cgst, sgst, igst;
            if (request.Quantity == available)
            {
                taxable = line.TaxableAmount - (already?.TaxableAmount ?? 0);
                cgst = line.CgstAmount - (already?.CgstAmount ?? 0);
                sgst = line.SgstAmount - (already?.SgstAmount ?? 0);
                igst = line.IgstAmount - (already?.IgstAmount ?? 0);
            }
            else
            {
                taxable = Share(line.TaxableAmount, request.Quantity, line.Quantity);
                cgst = Share(line.CgstAmount, request.Quantity, line.Quantity);
                sgst = Share(line.SgstAmount, request.Quantity, line.Quantity);
                igst = Share(line.IgstAmount, request.Quantity, line.Quantity);
            }
            var tax = cgst + sgst + igst;
            items.Add(new SalesReturnItem
            {
                TenantId = salesReturn.TenantId,
                ShopId = salesReturn.ShopId,
                SalesReturnId = salesReturn.SalesReturnId,
                InvoiceId = invoice.InvoiceId,
                InvoiceItemId = line.InvoiceItemId,
                OrderItemId = line.OrderItemId,
                ProductId = line.ProductId,
                ProductSkuId = line.ProductSkuId,
                ProductNameSnapshot = line.ProductNameSnapshot,
                SkuCodeSnapshot = line.SkuCodeSnapshot,
                UnitNameSnapshot = line.UnitNameSnapshot,
                HsnSacCode = line.HsnSacCode,
                Quantity = request.Quantity,
                UnitPrice = line.UnitPrice,
                TaxableAmount = taxable,
                GstRate = line.GstRate,
                IsTaxExempt = line.IsTaxExempt,
                CgstAmount = cgst,
                SgstAmount = sgst,
                IgstAmount = igst,
                TaxAmount = tax,
                TotalAmount = taxable + tax,
                ReportedCondition = request.Condition ?? ReturnStockConditions.Good,
                Remarks = BillingSupport.Clean(request.Remarks),
                TaxSnapshotJson = line.TaxSnapshotJson,
                CreatedAt = billingSupport.Now,
            });
        }
        return items;
    }

    public static void ApplyTotals(SalesReturn salesReturn, IReadOnlyCollection<SalesReturnItem> items)
    {
        salesReturn.TaxableAmount = items.Sum(x => x.TaxableAmount);
        salesReturn.CgstAmount = items.Sum(x => x.CgstAmount);
        salesReturn.SgstAmount = items.Sum(x => x.SgstAmount);
        salesReturn.IgstAmount = items.Sum(x => x.IgstAmount);
        salesReturn.TaxAmount = salesReturn.CgstAmount + salesReturn.SgstAmount + salesReturn.IgstAmount;
        salesReturn.TotalAmount = salesReturn.TaxableAmount + salesReturn.TaxAmount;
    }

    public static decimal Unresolved(SalesReturn salesReturn) => salesReturn.TotalAmount - salesReturn.ResolvedAmount;

    /// <summary>Records a resolution and raises the resolved amount; never above the return total.</summary>
    public void Resolve(SalesReturn salesReturn, string type, decimal amount, string? remarks,
        Guid? refundId = null, Guid? creditId = null, Guid? replacementId = null)
    {
        if (amount > Unresolved(salesReturn))
            throw new BusinessRuleViolationException(
                $"Only {Unresolved(salesReturn):0.00} of return {salesReturn.ReturnNumber} is still to be settled.",
                "resolution_exceeds_return", new { unresolved = Unresolved(salesReturn) });
        returns.Add(new SalesReturnResolution
        {
            TenantId = salesReturn.TenantId,
            ShopId = salesReturn.ShopId,
            SalesReturnId = salesReturn.SalesReturnId,
            ResolutionType = type,
            Amount = amount,
            RefundTransactionId = refundId,
            CustomerCreditTransactionId = creditId,
            ReplacementOrderId = replacementId,
            Remarks = remarks,
            CreatedByUserId = billingSupport.UserId,
            CreatedAt = billingSupport.Now,
        });
        salesReturn.ResolvedAmount += amount;
    }

    public static bool DispositionComplete(SalesReturn salesReturn) =>
        salesReturn.Items.Count > 0 && salesReturn.Items.All(item =>
            salesReturn.Dispositions.Where(d => d.SalesReturnItemId == item.SalesReturnItemId).Sum(d => d.Quantity) == item.Quantity);

    public async Task<SalesReturnResponse> MapAsync(Guid salesReturnId, CancellationToken ct)
    {
        var salesReturn = await RequireAsync(salesReturnId, ct);
        var invoice = await RequireInvoiceAsync(salesReturn.InvoiceId, ct);
        var creditNote = await returns.GetCreditNoteForReturnAsync(salesReturnId, ct);
        var refunds = await returns.GetRefundsAsync(salesReturnId, ct);
        var replacements = await returns.GetReplacementsAsync(salesReturnId, ct);
        var refundedOnInvoice = await returns.GetInvoiceRefundTotalAsync(invoice.InvoiceId, ct);
        var userIds = salesReturn.Approvals.Select(x => x.ActedByUserId)
            .Append(salesReturn.CreatedByUserId)
            .Concat(salesReturn.ApprovedByUserId is Guid approver ? [approver] : [])
            .Distinct().ToList();
        var names = await billing.GetUserNamesAsync(userIds, ct);
        var invoiceLines = invoice.Items.ToDictionary(x => x.InvoiceItemId);
        var refundable = salesReturn.Status == SalesReturnStatuses.Approved
            ? Math.Max(0, Math.Min(Unresolved(salesReturn), invoice.AmountPaid - refundedOnInvoice))
            : 0;

        return new SalesReturnResponse(
            salesReturn.SalesReturnId, salesReturn.ReturnNumber, salesReturn.Status, salesReturn.ReturnDate, salesReturn.ReasonCode,
            salesReturn.Remarks, salesReturn.GstTreatment, salesReturn.CustomerId, salesReturn.CustomerNameSnapshot,
            invoice.InvoiceId, invoice.InvoiceNumber, invoice.InvoiceDate, invoice.Status, invoice.GrandTotal, invoice.AmountPaid,
            salesReturn.OrderId, invoice.OrderNumberSnapshot,
            salesReturn.TaxableAmount, salesReturn.CgstAmount, salesReturn.SgstAmount, salesReturn.IgstAmount, salesReturn.TaxAmount,
            salesReturn.TotalAmount, salesReturn.ResolvedAmount, Unresolved(salesReturn), refundable, salesReturn.InventoryStatus,
            DispositionComplete(salesReturn),
            salesReturn.CreatedByUserId, names.GetValueOrDefault(salesReturn.CreatedByUserId), salesReturn.CreatedAt,
            salesReturn.SubmittedAt, salesReturn.ApprovedByUserId,
            salesReturn.ApprovedByUserId is Guid a ? names.GetValueOrDefault(a) : null, salesReturn.ApprovedAt,
            salesReturn.RejectedByUserId, salesReturn.RejectedAt, salesReturn.RejectionReason,
            salesReturn.CompletedByUserId, salesReturn.CompletedAt, salesReturn.CancelledAt, salesReturn.CancellationReason,
            salesReturn.Items.OrderBy(x => invoiceLines.GetValueOrDefault(x.InvoiceItemId)?.LineNumber ?? 0).Select(x => new SalesReturnItemResponse(
                x.SalesReturnItemId, x.InvoiceItemId, x.OrderItemId, x.ProductId, x.ProductSkuId, x.ProductNameSnapshot,
                x.SkuCodeSnapshot, x.UnitNameSnapshot, x.HsnSacCode, invoiceLines.GetValueOrDefault(x.InvoiceItemId)?.Quantity ?? 0,
                x.Quantity, x.UnitPrice, x.TaxableAmount, x.GstRate, x.IsTaxExempt, x.CgstAmount, x.SgstAmount, x.IgstAmount,
                x.TaxAmount, x.TotalAmount, x.ReportedCondition, x.Remarks,
                salesReturn.Dispositions.Where(d => d.SalesReturnItemId == x.SalesReturnItemId).Sum(d => d.Quantity))).ToList(),
            salesReturn.Approvals.OrderBy(x => x.ActedAt).ThenBy(x => x.SalesReturnApprovalId).Select(x => new SalesReturnHistoryResponse(
                x.SalesReturnApprovalId, x.Action, x.PreviousStatus, x.NewStatus, x.Remark, x.ActedByUserId,
                names.GetValueOrDefault(x.ActedByUserId), x.ActedAt)).ToList(),
            salesReturn.Attachments.OrderBy(x => x.UploadedAt).Select(x => new SalesReturnAttachmentResponse(
                x.SalesReturnAttachmentId, x.FileName, x.ContentType, x.SizeBytes, x.UploadedByUserId, x.UploadedAt)).ToList(),
            salesReturn.Resolutions.OrderBy(x => x.CreatedAt).Select(x => new SalesReturnResolutionResponse(
                x.SalesReturnResolutionId, x.ResolutionType, x.Amount, x.RefundTransactionId, x.CustomerCreditTransactionId,
                x.ReplacementOrderId, x.Remarks, x.CreatedByUserId, x.CreatedAt)).ToList(),
            salesReturn.Dispositions.OrderBy(x => x.RecordedAt).Select(x => new StockDispositionResponse(
                x.SalesReturnStockDispositionId, x.SalesReturnItemId, x.Condition, x.Quantity, x.Restockable, x.StockBucket,
                x.Location, x.Notes, x.RecordedByUserId, x.RecordedAt)).ToList(),
            creditNote is null ? null : new CreditNoteSummaryResponse(
                creditNote.CreditNoteId, creditNote.CreditNoteNumber, creditNote.CreditNoteDate, creditNote.GstTreatment,
                creditNote.TaxableAmount, creditNote.TaxAmount, creditNote.TotalAmount),
            refunds.Select(MapRefund).ToList(),
            replacements.Select(MapReplacement).ToList(),
            await AllowedActionsAsync(salesReturn, creditNote is not null, ct));
    }

    public static RefundResponse MapRefund(RefundTransaction x) => new(
        x.RefundTransactionId, x.RefundNumber, x.SalesReturnId, x.CreditNoteId, x.InvoiceId, x.CustomerId, x.OriginalPaymentId,
        x.PaymentMethodId, x.MethodCodeSnapshot, x.MethodNameSnapshot, x.Amount, x.RefundDate, x.ReferenceNumber, x.Remarks,
        x.CreatedByUserId, x.CreatedAt);

    public static ReplacementResponse MapReplacement(ReplacementOrder x) => new(
        x.ReplacementOrderId, x.SalesReturnId, x.OrderId, x.OrderNumberSnapshot, x.ReplacementValue, x.AppliedReturnAmount,
        x.PriceDifference, x.CustomerCreditTransactionId, x.Remarks, x.CreatedByUserId, x.CreatedAt);

    public static SalesReturnListItemResponse MapListItem(SalesReturn x) => new(
        x.SalesReturnId, x.ReturnNumber, x.Status, x.ReturnDate, x.ReasonCode, x.CustomerId, x.CustomerNameSnapshot, x.InvoiceId,
        x.InvoiceNumberSnapshot, x.OrderId, x.TotalAmount, x.ResolvedAmount, x.CreatedAt);

    /// <summary>What the current user may do next, so screens show only valid actions.</summary>
    private async Task<IReadOnlyList<string>> AllowedActionsAsync(SalesReturn salesReturn, bool hasCreditNote, CancellationToken ct)
    {
        var canCreate = await guard.HasAsync(PermissionCodes.ReturnsCreate, ct);
        var canApprove = await guard.HasAsync(PermissionCodes.ReturnsApprove, ct);
        var canResolve = await guard.HasAsync(PermissionCodes.ReturnsResolve, ct);
        var actions = new List<string>();
        switch (salesReturn.Status)
        {
            case SalesReturnStatuses.Draft:
                if (canCreate) actions.AddRange(["update", "submit", "cancel", "upload_attachment"]);
                break;
            case SalesReturnStatuses.PendingApproval:
                if (canApprove) actions.AddRange(["approve", "reject"]);
                if (canCreate) actions.AddRange(["cancel", "upload_attachment"]);
                break;
            case SalesReturnStatuses.Approved:
                var unresolved = Unresolved(salesReturn) > 0;
                if (canResolve && !hasCreditNote) actions.Add("issue_credit_note");
                if (canResolve && unresolved) actions.AddRange(["refund", "issue_credit", "replace"]);
                if (canCreate && !DispositionComplete(salesReturn)) actions.Add("record_disposition");
                if (canResolve && !unresolved && hasCreditNote && DispositionComplete(salesReturn)) actions.Add("complete");
                if (canCreate && salesReturn.Resolutions.Count == 0 && !hasCreditNote) actions.Add("cancel");
                if (canCreate) actions.Add("upload_attachment");
                break;
        }
        return actions;
    }

    public static string Label(string status) => status.Replace('_', ' ');

    private static decimal Share(decimal amount, decimal quantity, decimal total) =>
        decimal.Round(amount * quantity / total, 2, MidpointRounding.AwayFromZero);
}
