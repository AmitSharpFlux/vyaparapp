using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using Vyapar.Application.Common.Exceptions;
using Vyapar.Application.Returns;
using Vyapar.Domain.Entities.Returns;

namespace Vyapar.Infrastructure.Persistence.Repositories.Returns;

public sealed class SalesReturnRepository(VyaparDbContext db) : ISalesReturnRepository
{
    private static readonly Dictionary<string, (string Message, string Code)> UniqueViolations = new(StringComparer.Ordinal)
    {
        ["ux_sales_returns_shop_return_number"] = ("This return number is already used. Try again.", "duplicate_return_number"),
        ["ux_sales_return_items_line_once"] = ("List each invoice line once.", "duplicate_return_line"),
        ["ux_credit_notes_one_per_return"] = ("A credit note has already been issued for this return.", "credit_note_exists"),
        ["ux_credit_notes_shop_number"] = ("This credit note number is already used. Try again.", "duplicate_credit_note_number"),
        ["ux_refund_transactions_shop_number"] = ("This refund number is already used. Try again.", "duplicate_refund_number"),
        ["ux_customer_credit_transactions_entry"] = ("The customer's credit balance changed meanwhile. Try again.", "customer_credit_conflict"),
        ["ux_replacement_orders_order"] = ("This order is already linked to a return.", "replacement_order_exists"),
    };

    private static readonly (string Prefix, string Message, string Code)[] RaisedErrors =
    [
        ("return_quantity_exceeded", "The return quantity is more than what is still returnable on the invoice. Reload and try again.", "return_quantity_exceeded"),
        ("customer_credit_ledger", "The customer's credit balance changed meanwhile, or is not enough. Reload and try again.", "customer_credit_conflict"),
        ("sales_return_locked", "This return can no longer be changed.", "sales_return_locked"),
    ];

    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pg
            && pg.ConstraintName is not null && UniqueViolations.TryGetValue(pg.ConstraintName, out var message))
        {
            throw new BusinessRuleViolationException(message.Message, message.Code);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.RaiseException } pg
            && RaisedErrors.Any(x => pg.MessageText.StartsWith(x.Prefix, StringComparison.Ordinal)))
        {
            var error = RaisedErrors.First(x => pg.MessageText.StartsWith(x.Prefix, StringComparison.Ordinal));
            throw new BusinessRuleViolationException(error.Message, error.Code);
        }
    }

    public Task<SalesReturn?> GetAsync(Guid salesReturnId, CancellationToken cancellationToken) =>
        db.SalesReturns
            .AsSplitQuery()
            .Include(x => x.Items)
            .Include(x => x.Approvals)
            .Include(x => x.Attachments)
            .Include(x => x.Resolutions)
            .Include(x => x.Dispositions)
            .SingleOrDefaultAsync(x => x.SalesReturnId == salesReturnId, cancellationToken);

    public async Task LockAsync(Guid tenantId, Guid shopId, Guid salesReturnId, CancellationToken cancellationToken)
    {
        await using var command = Command("""
            SELECT sales_return_id FROM sales_returns
            WHERE tenant_id = @tenantId AND shop_id = @shopId AND sales_return_id = @id
            FOR UPDATE
            """, ("tenantId", tenantId), ("shopId", shopId), ("id", salesReturnId));
        await command.ExecuteScalarAsync(cancellationToken);
    }

    public async Task<(List<SalesReturn> Items, int TotalCount, decimal TotalAmount)> SearchAsync(
        SalesReturnSearchCriteria criteria, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        var query = db.SalesReturns.AsQueryable();
        if (!string.IsNullOrWhiteSpace(criteria.ReturnNumber))
            query = query.Where(x => EF.Functions.ILike(x.ReturnNumber, "%" + EscapeLike(criteria.ReturnNumber.Trim()) + "%")
                || EF.Functions.ILike(x.InvoiceNumberSnapshot, "%" + EscapeLike(criteria.ReturnNumber.Trim()) + "%"));
        if (!string.IsNullOrWhiteSpace(criteria.Customer))
            query = query.Where(x => EF.Functions.ILike(x.CustomerNameSnapshot, "%" + EscapeLike(criteria.Customer.Trim()) + "%"));
        if (criteria.CustomerId is Guid customerId) query = query.Where(x => x.CustomerId == customerId);
        if (criteria.InvoiceId is Guid invoiceId) query = query.Where(x => x.InvoiceId == invoiceId);
        if (criteria.OrderId is Guid orderId) query = query.Where(x => x.OrderId == orderId);
        if (!string.IsNullOrWhiteSpace(criteria.Status)) query = query.Where(x => x.Status == criteria.Status);
        if (criteria.FromDate is DateOnly from) query = query.Where(x => x.ReturnDate >= from);
        if (criteria.ToDate is DateOnly to) query = query.Where(x => x.ReturnDate <= to);
        var total = await query.CountAsync(cancellationToken);
        var amount = await query.SumAsync(x => (decimal?)x.TotalAmount, cancellationToken) ?? 0;
        var items = await query
            .OrderByDescending(x => x.ReturnDate).ThenByDescending(x => x.CreatedAt).ThenBy(x => x.SalesReturnId)
            .Skip((criteria.Page - 1) * criteria.PageSize).Take(criteria.PageSize)
            .ToListAsync(cancellationToken);
        return (items, total, amount);
    }

    public async Task<List<ReturnedLineTotals>> GetReturnedTotalsAsync(
        Guid invoiceId, Guid? excludeSalesReturnId, CancellationToken cancellationToken)
    {
        var active = SalesReturnStatuses.Active.ToArray();
        var rows = await db.SalesReturnItems
            .Where(x => x.InvoiceId == invoiceId && active.Contains(x.SalesReturn!.Status)
                && (excludeSalesReturnId == null || x.SalesReturnId != excludeSalesReturnId))
            .GroupBy(x => x.InvoiceItemId)
            .Select(g => new
            {
                InvoiceItemId = g.Key,
                Quantity = g.Sum(x => x.Quantity),
                Taxable = g.Sum(x => x.TaxableAmount),
                Cgst = g.Sum(x => x.CgstAmount),
                Sgst = g.Sum(x => x.SgstAmount),
                Igst = g.Sum(x => x.IgstAmount),
            })
            .ToListAsync(cancellationToken);
        return rows.Select(x => new ReturnedLineTotals(x.InvoiceItemId, x.Quantity, x.Taxable, x.Cgst, x.Sgst, x.Igst)).ToList();
    }

    public Task<bool> InvoiceHasActiveReturnsAsync(Guid invoiceId, CancellationToken cancellationToken)
    {
        var active = SalesReturnStatuses.Active.ToArray();
        return db.SalesReturns.AnyAsync(x => x.InvoiceId == invoiceId && active.Contains(x.Status), cancellationToken);
    }

    public Task<List<SalesReturn>> GetInvoiceReturnsAsync(Guid invoiceId, CancellationToken cancellationToken) =>
        db.SalesReturns.Where(x => x.InvoiceId == invoiceId)
            .OrderBy(x => x.CreatedAt).ToListAsync(cancellationToken);

    public Task<CreditNote?> GetCreditNoteAsync(Guid creditNoteId, CancellationToken cancellationToken) =>
        db.CreditNotes.Include(x => x.Items).SingleOrDefaultAsync(x => x.CreditNoteId == creditNoteId, cancellationToken);

    public Task<CreditNote?> GetCreditNoteForReturnAsync(Guid salesReturnId, CancellationToken cancellationToken) =>
        db.CreditNotes.Include(x => x.Items).SingleOrDefaultAsync(x => x.SalesReturnId == salesReturnId, cancellationToken);

    public Task<List<CreditNote>> GetCreditNotesForInvoiceAsync(Guid invoiceId, CancellationToken cancellationToken) =>
        db.CreditNotes.Where(x => x.InvoiceId == invoiceId).OrderBy(x => x.CreatedAt).ToListAsync(cancellationToken);

    public Task<List<RefundTransaction>> GetRefundsAsync(Guid salesReturnId, CancellationToken cancellationToken) =>
        db.RefundTransactions.Where(x => x.SalesReturnId == salesReturnId).OrderBy(x => x.CreatedAt).ToListAsync(cancellationToken);

    public async Task<decimal> GetInvoiceRefundTotalAsync(Guid invoiceId, CancellationToken cancellationToken) =>
        await db.RefundTransactions.Where(x => x.InvoiceId == invoiceId).SumAsync(x => (decimal?)x.Amount, cancellationToken) ?? 0;

    public Task<List<ReplacementOrder>> GetReplacementsAsync(Guid salesReturnId, CancellationToken cancellationToken) =>
        db.ReplacementOrders.Where(x => x.SalesReturnId == salesReturnId).OrderBy(x => x.CreatedAt).ToListAsync(cancellationToken);

    public Task<bool> OrderIsReplacementAsync(Guid orderId, CancellationToken cancellationToken) =>
        db.ReplacementOrders.AnyAsync(x => x.OrderId == orderId, cancellationToken);

    public async Task LockCustomerCreditAsync(Guid tenantId, Guid shopId, Guid customerId, CancellationToken cancellationToken)
    {
        await using var command = Command(
            "SELECT pg_advisory_xact_lock(hashtextextended('customer_credit:' || @tenantId::text || ':' || @shopId::text || ':' || @customerId::text, 0))",
            ("tenantId", tenantId), ("shopId", shopId), ("customerId", customerId));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public Task<CustomerCreditTransaction?> GetLastCreditEntryAsync(Guid customerId, CancellationToken cancellationToken) =>
        db.CustomerCreditTransactions.Where(x => x.CustomerId == customerId)
            .OrderByDescending(x => x.EntryNumber).FirstOrDefaultAsync(cancellationToken);

    public async Task<(List<CustomerCreditTransaction> Items, int TotalCount)> GetCreditHistoryAsync(
        Guid customerId, int page, int pageSize, CancellationToken cancellationToken)
    {
        var query = db.CustomerCreditTransactions.Where(x => x.CustomerId == customerId);
        var total = await query.CountAsync(cancellationToken);
        var items = await query.OrderByDescending(x => x.EntryNumber)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken);
        return (items, total);
    }

    public Task<List<CustomerCreditTransaction>> GetCreditEntriesForPaymentAsync(Guid paymentId, CancellationToken cancellationToken) =>
        db.CustomerCreditTransactions.Where(x => x.PaymentId == paymentId).OrderBy(x => x.EntryNumber).ToListAsync(cancellationToken);

    public void Add(SalesReturn salesReturn) => db.SalesReturns.Add(salesReturn);
    public void Add(SalesReturnItem item) => db.SalesReturnItems.Add(item);
    public void Remove(SalesReturnItem item) => db.SalesReturnItems.Remove(item);
    public void Add(SalesReturnApproval approval) => db.SalesReturnApprovals.Add(approval);
    public void Add(SalesReturnAttachment attachment) => db.SalesReturnAttachments.Add(attachment);
    public void Add(SalesReturnResolution resolution) => db.SalesReturnResolutions.Add(resolution);
    public void Add(SalesReturnStockDisposition disposition) => db.SalesReturnStockDispositions.Add(disposition);
    public void Add(CreditNote creditNote) => db.CreditNotes.Add(creditNote);
    public void Add(CustomerCreditTransaction entry) => db.CustomerCreditTransactions.Add(entry);
    public void Add(RefundTransaction refund) => db.RefundTransactions.Add(refund);
    public void Add(ReplacementOrder replacement) => db.ReplacementOrders.Add(replacement);

    private DbCommand Command(string sql, params (string Name, object Value)[] parameters)
    {
        var command = db.Database.GetDbConnection().CreateCommand();
        command.Transaction = db.Database.CurrentTransaction?.GetDbTransaction();
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
        {
            var parameter = command.CreateParameter();
            parameter.ParameterName = name;
            parameter.Value = value;
            command.Parameters.Add(parameter);
        }
        return command;
    }

    private static string EscapeLike(string value) =>
        value.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("%", "\\%", StringComparison.Ordinal)
            .Replace("_", "\\_", StringComparison.Ordinal);
}

/// <summary>No inventory module exists yet: nothing is moved, and the return records whether stock is tracked.</summary>
public sealed class DeferredReturnInventoryGateway : IReturnInventoryGateway
{
    public Task<string> ApplyAsync(SalesReturn salesReturn, bool inventoryEnabled, CancellationToken cancellationToken) =>
        Task.FromResult(inventoryEnabled ? ReturnInventoryStatuses.PendingInventoryModule : ReturnInventoryStatuses.NotTracked);
}
