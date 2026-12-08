using System.Globalization;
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
/// Pays money back for an approved return (cash, UPI, bank transfer or any shop method). A refund is limited to the
/// part of the return not yet settled and to what the customer actually paid on the invoice, net of earlier refunds.
/// The credit note is issued first (automatically if needed); the invoice and its payments are not changed.
/// </summary>
public sealed class RefundService(
    ISalesReturnRepository returns,
    IBillingRepository billing,
    ReturnSupport support,
    CreditNoteService creditNotes,
    PermissionGuard guard)
{
    private const string RefundNumberPrefix = "RFD-";

    private BillingSupport Context => support.Billing;

    public async Task<SalesReturnResponse> RefundAsync(Guid salesReturnId, ReturnRefundRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.ReturnsResolve, ct);
        BillingSupport.RequireMoney(request.Amount, nameof(request.Amount));
        var reference = BillingSupport.Clean(request.ReferenceNumber);
        var shop = await Context.ShopAsync(ct);
        var today = Context.Today(shop);

        await using var transaction = await billing.BeginTransactionAsync(ct);
        var salesReturn = await support.LockAsync(salesReturnId, ct);
        ReturnSupport.RequireStatus(salesReturn, "refunded", SalesReturnStatuses.Approved);
        // Locking the invoice serialises refunds across all returns of the invoice.
        await billing.LockInvoicesAsync(Context.TenantId, Context.ShopId, [salesReturn.InvoiceId], ct);
        var invoice = await support.RequireInvoiceAsync(salesReturn.InvoiceId, ct);
        var refundDate = SalesReturnService.ValidateDate(request.RefundDate, invoice, today, nameof(request.RefundDate));

        await billing.EnsureDefaultPaymentMethodsAsync(Context.TenantId, Context.ShopId, ct);
        var method = await billing.GetPaymentMethodAsync(request.PaymentMethodId, ct)
            ?? throw new ResourceNotFoundException("Payment method not found.");
        if (method.MethodCode == PaymentMethodCodes.CustomerCredit)
            throw new BusinessRuleViolationException("Use 'issue customer credit' to settle a return as credit.", "payment_method_reserved");
        if (!method.IsActive)
            throw new BusinessRuleViolationException($"The payment method {method.MethodName} is inactive.", "payment_method_inactive");
        if (method.RequiresReference && reference is null)
            throw new RequestValidationException(nameof(request.ReferenceNumber), $"A reference number is required for {method.MethodName} refunds.");

        var refundable = invoice.AmountPaid - await returns.GetInvoiceRefundTotalAsync(invoice.InvoiceId, ct);
        if (request.Amount > refundable)
            throw new BusinessRuleViolationException(
                $"Only {Math.Max(0, refundable):0.00} was paid on invoice {invoice.InvoiceNumber} and not yet refunded. Issue customer credit for the rest.",
                "refund_exceeds_paid", new { refundable = Math.Max(0, refundable), invoice.AmountPaid });
        if (request.OriginalPaymentId is Guid paymentId)
        {
            var paidOnInvoice = (await billing.GetInvoiceAllocationsAsync(invoice.InvoiceId, ct)).Any(x => x.Payment.PaymentId == paymentId);
            if (!paidOnInvoice)
                throw new RequestValidationException(nameof(request.OriginalPaymentId), "The original payment must be a payment on this invoice.");
        }

        var note = await creditNotes.EnsureAsync(salesReturn, ct);
        var sequence = await billing.NextSequenceValueAsync(Context.TenantId, Context.ShopId, DocumentSequenceTypes.Refund, "all", 1, ct);
        var refund = new RefundTransaction
        {
            TenantId = Context.TenantId,
            ShopId = Context.ShopId,
            RefundNumber = RefundNumberPrefix + sequence.ToString("D6", CultureInfo.InvariantCulture),
            SalesReturnId = salesReturn.SalesReturnId,
            CreditNoteId = note.CreditNoteId,
            InvoiceId = invoice.InvoiceId,
            CustomerId = invoice.CustomerId,
            OriginalPaymentId = request.OriginalPaymentId,
            PaymentMethodId = method.PaymentMethodId,
            MethodCodeSnapshot = method.MethodCode,
            MethodNameSnapshot = method.MethodName,
            Amount = request.Amount,
            RefundDate = refundDate,
            ReferenceNumber = reference,
            Remarks = BillingSupport.Clean(request.Remarks),
            CreatedByUserId = Context.UserId,
            CreatedAt = Context.Now,
        };
        returns.Add(refund);
        support.Resolve(salesReturn, ReturnResolutionTypes.Refund, request.Amount, refund.Remarks, refundId: refund.RefundTransactionId);
        support.History(salesReturn, "refunded", salesReturn.Status,
            $"Refund {refund.RefundNumber} of {request.Amount:0.00} by {method.MethodName}" + (reference is null ? string.Empty : $" ({reference})"));
        await returns.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return await support.MapAsync(salesReturnId, ct);
    }
}
