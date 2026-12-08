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
/// Approval of submitted returns by users holding <c>returns.approve</c>. Approval fixes the GST treatment of the
/// credit note; rejection needs a reason. Every decision is kept in the return's history with user and time.
/// </summary>
public sealed class SalesReturnApprovalService(
    ISalesReturnRepository returns,
    IBillingRepository billing,
    ReturnSupport support,
    PermissionGuard guard)
{
    private BillingSupport Context => support.Billing;

    public async Task<SalesReturnResponse> ApproveAsync(Guid salesReturnId, ApproveSalesReturnRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.ReturnsApprove, ct);
        var treatment = request.GstTreatment ?? ReturnGstTreatments.ReverseGst;
        if (treatment is not (ReturnGstTreatments.ReverseGst or ReturnGstTreatments.ValueOnly))
            throw new RequestValidationException(nameof(request.GstTreatment), "Unknown GST treatment.");
        await using var transaction = await billing.BeginTransactionAsync(ct);
        var salesReturn = await support.LockAsync(salesReturnId, ct);
        ReturnSupport.RequireStatus(salesReturn, "approved", SalesReturnStatuses.PendingApproval);
        var invoice = await support.RequireInvoiceAsync(salesReturn.InvoiceId, ct);
        if (invoice.Status != InvoiceStatuses.Issued)
            throw new BusinessRuleViolationException($"Invoice {invoice.InvoiceNumber} is cancelled.", "invoice_cancelled");
        var previous = salesReturn.Status;
        salesReturn.Status = SalesReturnStatuses.Approved;
        salesReturn.GstTreatment = treatment;
        salesReturn.ApprovedAt = Context.Now;
        salesReturn.ApprovedByUserId = Context.UserId;
        var remark = BillingSupport.Clean(request.Remark);
        support.History(salesReturn, "approved", previous,
            treatment == ReturnGstTreatments.ValueOnly ? Join(remark, "GST treatment: value only") : remark);
        await returns.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return await support.MapAsync(salesReturnId, ct);
    }

    public async Task<SalesReturnResponse> RejectAsync(Guid salesReturnId, SalesReturnReasonRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.ReturnsApprove, ct);
        var reason = BillingSupport.Clean(request.Reason)
            ?? throw new RequestValidationException(nameof(request.Reason), "A rejection reason is required.");
        await using var transaction = await billing.BeginTransactionAsync(ct);
        var salesReturn = await support.LockAsync(salesReturnId, ct);
        ReturnSupport.RequireStatus(salesReturn, "rejected", SalesReturnStatuses.PendingApproval);
        var previous = salesReturn.Status;
        salesReturn.Status = SalesReturnStatuses.Rejected;
        salesReturn.RejectedAt = Context.Now;
        salesReturn.RejectedByUserId = Context.UserId;
        salesReturn.RejectionReason = reason;
        support.History(salesReturn, "rejected", previous, reason);
        await returns.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return await support.MapAsync(salesReturnId, ct);
    }

    private static string Join(string? first, string second) => first is null ? second : first + " · " + second;
}
