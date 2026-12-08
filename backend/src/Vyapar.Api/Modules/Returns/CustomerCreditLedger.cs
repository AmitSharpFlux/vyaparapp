using Vyapar.Api.Modules.Billing;
using Vyapar.Application.Common.Exceptions;
using Vyapar.Application.Returns;
using Vyapar.Domain.Entities.Returns;

namespace Vyapar.Api.Modules.Returns;

/// <summary>
/// Appends entries to a customer's credit ledger. Callers run inside a transaction; the customer's ledger is locked
/// (advisory lock) before the last balance is read, so concurrent writers queue up, and the database trigger checks
/// that each entry continues the previous one. Changes are saved by the caller.
/// </summary>
public sealed class CustomerCreditLedger(ISalesReturnRepository returns, BillingSupport support)
{
    public sealed record CreditLinks(
        Guid? SalesReturnId = null, Guid? CreditNoteId = null, Guid? InvoiceId = null, Guid? PaymentId = null, Guid? ReplacementOrderId = null);

    /// <summary>Locks the customer's ledger until the transaction ends (re-entrant within the transaction).</summary>
    public Task LockAsync(Guid customerId, CancellationToken ct) =>
        returns.LockCustomerCreditAsync(support.TenantId, support.ShopId, customerId, ct);

    public async Task<decimal> BalanceAsync(Guid customerId, CancellationToken ct) =>
        (await returns.GetLastCreditEntryAsync(customerId, ct))?.BalanceAfter ?? 0;

    public async Task<CustomerCreditTransaction> AppendAsync(
        Guid customerId, string transactionType, decimal amount, CreditLinks links, string? remarks, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(links);
        await LockAsync(customerId, ct);
        var last = await returns.GetLastCreditEntryAsync(customerId, ct);
        var balance = (last?.BalanceAfter ?? 0) + amount;
        if (balance < 0)
            throw new BusinessRuleViolationException(
                $"The customer's credit balance is {last?.BalanceAfter ?? 0:0.00}, which is not enough.", "insufficient_customer_credit",
                new { balance = last?.BalanceAfter ?? 0, requested = -amount });
        var entry = new CustomerCreditTransaction
        {
            TenantId = support.TenantId,
            ShopId = support.ShopId,
            CustomerId = customerId,
            EntryNumber = (last?.EntryNumber ?? 0) + 1,
            TransactionType = transactionType,
            Amount = amount,
            BalanceAfter = balance,
            SalesReturnId = links.SalesReturnId,
            CreditNoteId = links.CreditNoteId,
            InvoiceId = links.InvoiceId,
            PaymentId = links.PaymentId,
            ReplacementOrderId = links.ReplacementOrderId,
            Remarks = remarks,
            CreatedByUserId = support.UserId,
            CreatedAt = support.Now,
        };
        returns.Add(entry);
        return entry;
    }
}
