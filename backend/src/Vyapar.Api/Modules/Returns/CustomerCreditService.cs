using Vyapar.Api.Modules.Authorization;
using Vyapar.Api.Modules.Billing;
using Vyapar.Api.Modules.Returns.DTOs;
using Vyapar.Application.Billing;
using Vyapar.Application.Common.Exceptions;
using Vyapar.Application.Returns;
using Vyapar.Domain.Entities.Returns;

namespace Vyapar.Api.Modules.Returns;

/// <summary>
/// Customer credit from returns: an append-only ledger per customer and shop with a running balance. Credit is used
/// against later invoices by recording a payment with the reserved <c>customer_credit</c> method, so invoices,
/// receivables and order payment status keep using the normal payment rules. Reversing that payment restores the credit.
/// </summary>
public sealed class CustomerCreditService(
    ISalesReturnRepository returns,
    IBillingRepository billing,
    BillingSupport support,
    CustomerCreditLedger ledger,
    PaymentService payments,
    PermissionGuard guard)
{
    public async Task<CustomerCreditResponse> GetAsync(Guid customerId, CustomerCreditHistoryRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.CustomerCreditView, ct);
        var customer = await RequireCustomerAsync(customerId, ct);
        var (entries, total) = await returns.GetCreditHistoryAsync(customerId, request.Page, request.PageSize, ct);
        var balance = await ledger.BalanceAsync(customerId, ct);
        var (all, _) = await returns.GetCreditHistoryAsync(customerId, 1, int.MaxValue, ct);
        var names = await billing.GetUserNamesAsync(entries.Select(x => x.CreatedByUserId).Distinct().ToList(), ct);
        return new CustomerCreditResponse(
            customerId, customer, balance,
            all.Where(x => x.Amount > 0).Sum(x => x.Amount),
            -all.Where(x => x.Amount < 0).Sum(x => x.Amount),
            entries.Select(x => new CustomerCreditEntryResponse(
                x.CustomerCreditTransactionId, x.EntryNumber, x.TransactionType, x.Amount, x.BalanceAfter, x.SalesReturnId,
                x.CreditNoteId, x.InvoiceId, x.PaymentId, x.ReplacementOrderId, x.Remarks, x.CreatedByUserId,
                names.GetValueOrDefault(x.CreatedByUserId), x.CreatedAt)).ToList(),
            request.Page, request.PageSize, total, (int)Math.Ceiling(total / (double)request.PageSize));
    }

    /// <summary>Uses part of the customer's credit balance to pay one of their open invoices.</summary>
    public async Task<ApplyCustomerCreditResponse> ApplyAsync(Guid customerId, ApplyCustomerCreditRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.CustomerCreditApply, ct);
        BillingSupport.RequireMoney(request.Amount, nameof(request.Amount));
        _ = await RequireCustomerAsync(customerId, ct);

        await using var transaction = await billing.BeginTransactionAsync(ct);
        // Ledger first, then the invoice: every credit writer takes the locks in this order.
        await returns.LockCustomerCreditAsync(support.TenantId, support.ShopId, customerId, ct);
        await billing.LockInvoicesAsync(support.TenantId, support.ShopId, [request.InvoiceId], ct);
        var invoice = (await billing.GetInvoicesAsync([request.InvoiceId], ct)).SingleOrDefault()
            ?? throw new ResourceNotFoundException("Invoice not found.");
        if (invoice.CustomerId != customerId)
            throw new BusinessRuleViolationException($"Invoice {invoice.InvoiceNumber} belongs to a different customer.", "invoice_customer_mismatch");
        var remarks = BillingSupport.Clean(request.Remarks);
        var payment = await payments.RecordCustomerCreditAsync(invoice, request.Amount, remarks ?? "Customer credit applied", ct);
        var entry = await ledger.AppendAsync(customerId, CustomerCreditTransactionTypes.Applied, -request.Amount,
            new CustomerCreditLedger.CreditLinks(InvoiceId: invoice.InvoiceId, PaymentId: payment.PaymentId),
            remarks ?? $"Applied to invoice {invoice.InvoiceNumber}", ct);
        await billing.SaveChangesAsync(ct);
        await support.SyncOrderPaymentStatusAsync([invoice.OrderId], ct);
        await billing.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return new ApplyCustomerCreditResponse(payment.PaymentId, payment.PaymentNumber, invoice.InvoiceId, invoice.InvoiceNumber,
            request.Amount, entry.BalanceAfter, invoice.OutstandingAmount);
    }

    private async Task<string> RequireCustomerAsync(Guid customerId, CancellationToken ct)
    {
        if (!await billing.CustomerBelongsToShopAsync(customerId, support.ShopId, ct))
            throw new ResourceNotFoundException("Customer not found in this shop.");
        return (await billing.GetCustomerAsync(customerId, ct))?.CustomerName ?? string.Empty;
    }
}
