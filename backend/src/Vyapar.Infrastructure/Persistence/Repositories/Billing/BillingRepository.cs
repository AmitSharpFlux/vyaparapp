using System.Data.Common;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using Vyapar.Application.Billing;
using Vyapar.Application.Common.Exceptions;
using Vyapar.Domain.Entities.Billing;
using Vyapar.Domain.Entities.Customers;
using Vyapar.Domain.Entities.Shops;

namespace Vyapar.Infrastructure.Persistence.Repositories.Billing;

public sealed class BillingRepository(VyaparDbContext db) : IBillingRepository
{
    private static readonly Dictionary<string, (string Message, string Code)> UniqueViolations = new(StringComparer.Ordinal)
    {
        ["ux_invoices_shop_invoice_number"] = ("This invoice number is already used in this shop. Adjust invoice numbering and try again.", "duplicate_invoice_number"),
        ["ux_invoices_one_issued_full_order"] = ("This order already has an issued invoice.", "order_already_invoiced"),
        ["ux_payment_allocations_one_reversal"] = ("This allocation has already been reversed.", "allocation_already_reversed"),
        ["ux_payments_shop_payment_number"] = ("This payment number is already used. Try again.", "duplicate_payment_number"),
        ["ux_payment_methods_shop_code"] = ("A payment method with this code already exists.", "duplicate_payment_method"),
    };

    public async Task<IBillingTransaction> BeginTransactionAsync(CancellationToken cancellationToken)
    {
        var current = db.Database.CurrentTransaction;
        if (current is null) return new BillingTransaction(await db.Database.BeginTransactionAsync(cancellationToken));
        var savepoint = "billing_" + Guid.NewGuid().ToString("N");
        await current.CreateSavepointAsync(savepoint, cancellationToken);
        return new BillingTransaction(current, savepoint);
    }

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
            && pg.MessageText.StartsWith("invoice_quantity_exceeded", StringComparison.Ordinal))
        {
            throw new BusinessRuleViolationException(
                "The invoice would bill more than the ordered or fulfilled quantity. Reload and try again.", "invoice_quantity_exceeded");
        }
    }

    // Parties

    public Task<Shop?> GetShopWithSettingsAsync(Guid shopId, CancellationToken cancellationToken) =>
        db.Shops.Include(x => x.Setting).SingleOrDefaultAsync(x => x.ShopId == shopId, cancellationToken);

    public Task<Customer?> GetCustomerAsync(Guid customerId, CancellationToken cancellationToken) =>
        db.Customers.SingleOrDefaultAsync(x => x.CustomerId == customerId, cancellationToken);

    public Task<CustomerCreditSetting?> GetCustomerCreditAsync(Guid customerId, CancellationToken cancellationToken) =>
        db.CustomerCreditSettings.SingleOrDefaultAsync(x => x.CustomerId == customerId, cancellationToken);

    public Task<bool> CustomerBelongsToShopAsync(Guid customerId, Guid shopId, CancellationToken cancellationToken) =>
        db.CustomerShopMappings.AnyAsync(x => x.CustomerId == customerId && x.ShopId == shopId, cancellationToken);

    public Task<bool> TenantMemberIsActiveAsync(Guid userId, CancellationToken cancellationToken) =>
        db.TenantUsers.AnyAsync(x => x.UserId == userId && x.MembershipStatus == "active", cancellationToken);

    public async Task<Dictionary<Guid, string>> GetUserNamesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
    {
        if (userIds.Count == 0) return [];
        var rows = await db.TenantUsers
            .Where(x => userIds.Contains(x.UserId))
            .Select(x => new { x.UserId, x.User.FullName, x.User.Email })
            .ToListAsync(cancellationToken);
        return rows.GroupBy(x => x.UserId).ToDictionary(
            x => x.Key, x => x.First().FullName ?? x.First().Email ?? "User");
    }

    // Numbering

    public Task<InvoiceNumberSetting?> GetNumberSettingAsync(Guid shopId, CancellationToken cancellationToken) =>
        db.InvoiceNumberSettings.SingleOrDefaultAsync(x => x.ShopId == shopId, cancellationToken);

    public async Task LockNumberSettingAsync(Guid tenantId, Guid shopId, CancellationToken cancellationToken)
    {
        await using var command = Command("""
            SELECT shop_id FROM invoice_number_settings
            WHERE tenant_id = @tenantId AND shop_id = @shopId
            FOR UPDATE
            """, ("tenantId", tenantId), ("shopId", shopId));
        await command.ExecuteScalarAsync(cancellationToken);
    }

    public async Task ShareLockNumberSettingAsync(Guid tenantId, Guid shopId, CancellationToken cancellationToken)
    {
        await using var command = Command("""
            SELECT shop_id FROM invoice_number_settings
            WHERE tenant_id = @tenantId AND shop_id = @shopId
            FOR SHARE
            """, ("tenantId", tenantId), ("shopId", shopId));
        await command.ExecuteScalarAsync(cancellationToken);
    }

    public async Task EnsureNumberSettingAsync(Guid tenantId, Guid shopId, string prefix, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // Column defaults supply the rest of the default format (sequence + "-" + financial-year start, yearly reset).
        await using var command = Command("""
            INSERT INTO invoice_number_settings
                (tenant_id, shop_id, prefix, minimum_digits, suffix_mode, suffix_separator, financial_year_start_month,
                 reset_every_financial_year, starting_number, created_at, updated_at)
            VALUES (@tenantId, @shopId, @prefix, 0, 'fy_start_yy', '-', 4, TRUE, 1, @now, @now)
            ON CONFLICT DO NOTHING
            """, ("tenantId", tenantId), ("shopId", shopId), ("prefix", prefix), ("now", now));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<long> NextSequenceValueAsync(
        Guid tenantId, Guid shopId, string documentType, string periodKey, long startingNumber, CancellationToken cancellationToken)
    {
        // One atomic statement: the first number of a period is inserted, later ones increment under the row lock that
        // the upsert takes, so concurrent requests receive distinct consecutive numbers. A rolled-back transaction
        // also rolls back its increment, so numbers are not skipped.
        await using var command = Command("""
            INSERT INTO document_number_sequences (tenant_id, shop_id, document_type, period_key, last_value)
            VALUES (@tenantId, @shopId, @documentType, @periodKey, @startingNumber)
            ON CONFLICT (tenant_id, shop_id, document_type, period_key)
            DO UPDATE SET last_value = document_number_sequences.last_value + 1
            RETURNING last_value
            """,
            ("tenantId", tenantId), ("shopId", shopId), ("documentType", documentType),
            ("periodKey", periodKey), ("startingNumber", startingNumber));
        return Convert.ToInt64(await command.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture);
    }

    public async Task<long?> GetSequenceLastValueAsync(Guid shopId, string documentType, string periodKey, CancellationToken cancellationToken) =>
        await db.DocumentNumberSequences
            .Where(x => x.ShopId == shopId && x.DocumentType == documentType && x.PeriodKey == periodKey)
            .Select(x => (long?)x.LastValue)
            .SingleOrDefaultAsync(cancellationToken);

    public async Task SetSequenceLastValueAsync(
        Guid tenantId, Guid shopId, string documentType, string periodKey, long lastValue, CancellationToken cancellationToken)
    {
        await using var command = Command("""
            INSERT INTO document_number_sequences (tenant_id, shop_id, document_type, period_key, last_value)
            VALUES (@tenantId, @shopId, @documentType, @periodKey, @lastValue)
            ON CONFLICT (tenant_id, shop_id, document_type, period_key)
            DO UPDATE SET last_value = EXCLUDED.last_value
            """,
            ("tenantId", tenantId), ("shopId", shopId), ("documentType", documentType),
            ("periodKey", periodKey), ("lastValue", lastValue));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public Task<long?> HighestIssuedSequenceNumberAsync(Guid shopId, string periodKey, CancellationToken cancellationToken) =>
        db.Invoices.Where(x => x.ShopId == shopId && x.SequenceKey == periodKey)
            .MaxAsync(x => (long?)x.SequenceNumber, cancellationToken);

    public Task<List<InvoiceNumberingAudit>> GetNumberingAuditAsync(Guid shopId, int take, CancellationToken cancellationToken) =>
        db.InvoiceNumberingAudit.Where(x => x.ShopId == shopId)
            .OrderByDescending(x => x.ChangedAt).Take(take)
            .ToListAsync(cancellationToken);

    public void Add(InvoiceNumberSetting setting) => db.InvoiceNumberSettings.Add(setting);
    public void Add(InvoiceNumberingAudit audit) => db.InvoiceNumberingAudit.Add(audit);

    // Invoices

    public Task<List<InvoicedQuantity>> GetInvoicedQuantitiesAsync(Guid orderId, CancellationToken cancellationToken) =>
        db.InvoiceItems
            .Where(x => x.OrderId == orderId && x.Invoice.Status == InvoiceStatuses.Issued)
            .GroupBy(x => new { x.OrderItemId, x.OrderFulfillmentItemId })
            .Select(x => new InvoicedQuantity(x.Key.OrderItemId, x.Key.OrderFulfillmentItemId, x.Sum(i => i.Quantity)))
            .ToListAsync(cancellationToken);

    public Task<Invoice?> GetInvoiceAsync(Guid invoiceId, CancellationToken cancellationToken) =>
        db.Invoices
            .AsSplitQuery()
            .Include(x => x.Items)
            .Include(x => x.Adjustments)
            .Include(x => x.StatusHistory)
            .SingleOrDefaultAsync(x => x.InvoiceId == invoiceId, cancellationToken);

    public async Task LockInvoicesAsync(
        Guid tenantId, Guid shopId, IReadOnlyCollection<Guid> invoiceIds, CancellationToken cancellationToken)
    {
        if (invoiceIds.Count == 0) return;
        // Sorted ids give every transaction the same lock order, so two payments touching the same invoices cannot deadlock.
        await using var command = Command("""
            SELECT invoice_id FROM invoices
            WHERE tenant_id = @tenantId AND shop_id = @shopId AND invoice_id = ANY(@invoiceIds)
            ORDER BY invoice_id
            FOR UPDATE
            """, ("tenantId", tenantId), ("shopId", shopId), ("invoiceIds", invoiceIds.Order().ToArray()));
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
        }
    }

    public Task<List<Invoice>> GetOrderInvoicesAsync(Guid orderId, CancellationToken cancellationToken) =>
        db.Invoices.Where(x => x.OrderId == orderId)
            .OrderBy(x => x.CreatedAt)
            .ToListAsync(cancellationToken);

    public Task<List<Invoice>> GetInvoicesAsync(IReadOnlyCollection<Guid> invoiceIds, CancellationToken cancellationToken) =>
        db.Invoices.Where(x => invoiceIds.Contains(x.InvoiceId)).ToListAsync(cancellationToken);

    public async Task<(List<Invoice> Items, InvoiceTotals Totals)> SearchInvoicesAsync(
        InvoiceSearchCriteria criteria, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        var query = db.Invoices.AsQueryable();
        if (!string.IsNullOrWhiteSpace(criteria.InvoiceNumber))
            query = query.Where(x => EF.Functions.ILike(x.InvoiceNumber, "%" + EscapeLike(criteria.InvoiceNumber.Trim()) + "%"));
        if (!string.IsNullOrWhiteSpace(criteria.Customer))
            query = query.Where(x => EF.Functions.ILike(x.CustomerNameSnapshot, "%" + EscapeLike(criteria.Customer.Trim()) + "%"));
        if (criteria.CustomerId is Guid customerId) query = query.Where(x => x.CustomerId == customerId);
        if (criteria.OrderId is Guid orderId) query = query.Where(x => x.OrderId == orderId);
        if (criteria.InvoiceDateFrom is DateOnly from) query = query.Where(x => x.InvoiceDate >= from);
        if (criteria.InvoiceDateTo is DateOnly to) query = query.Where(x => x.InvoiceDate <= to);
        if (criteria.DueDateFrom is DateOnly dueFrom) query = query.Where(x => x.DueDate >= dueFrom);
        if (criteria.DueDateTo is DateOnly dueTo) query = query.Where(x => x.DueDate <= dueTo);
        if (criteria.OpenOnly) query = query.Where(x => x.Status == InvoiceStatuses.Issued && x.OutstandingAmount > 0);

        var today = criteria.Today;
        query = criteria.PaymentStatus switch
        {
            InvoicePaymentStatuses.Overdue => query.Where(x =>
                (x.PaymentStatus == InvoicePaymentStatuses.Unpaid || x.PaymentStatus == InvoicePaymentStatuses.PartiallyPaid) && x.DueDate < today),
            InvoicePaymentStatuses.Unpaid or InvoicePaymentStatuses.PartiallyPaid => query.Where(x =>
                x.PaymentStatus == criteria.PaymentStatus && x.DueDate >= today),
            InvoicePaymentStatuses.Paid or InvoicePaymentStatuses.Cancelled => query.Where(x => x.PaymentStatus == criteria.PaymentStatus),
            _ => query,
        };

        var totals = await query
            .GroupBy(_ => 1)
            .Select(x => new InvoiceTotals(
                x.Count(),
                x.Sum(i => i.Status == InvoiceStatuses.Issued ? i.GrandTotal : 0),
                x.Sum(i => i.Status == InvoiceStatuses.Issued ? i.AmountPaid : 0),
                x.Sum(i => i.Status == InvoiceStatuses.Issued ? i.OutstandingAmount : 0)))
            .SingleOrDefaultAsync(cancellationToken) ?? new InvoiceTotals(0, 0, 0, 0);

        var ordered = criteria.SortBy == "due_date"
            ? query.OrderBy(x => x.DueDate).ThenBy(x => x.InvoiceDate).ThenBy(x => x.SequenceNumber)
            : query.OrderByDescending(x => x.InvoiceDate).ThenByDescending(x => x.CreatedAt);
        var items = await ordered
            .Skip((criteria.Page - 1) * criteria.PageSize)
            .Take(criteria.PageSize)
            .ToListAsync(cancellationToken);
        return (items, totals);
    }

    public async Task<List<(DateOnly DueDate, decimal Outstanding)>> GetOpenInvoiceDueAmountsAsync(
        Guid? customerId, string? customer, CancellationToken cancellationToken)
    {
        var query = db.Invoices.Where(x => x.Status == InvoiceStatuses.Issued && x.OutstandingAmount > 0);
        if (customerId is Guid id) query = query.Where(x => x.CustomerId == id);
        if (!string.IsNullOrWhiteSpace(customer))
            query = query.Where(x => EF.Functions.ILike(x.CustomerNameSnapshot, "%" + EscapeLike(customer.Trim()) + "%"));
        var rows = await query.Select(x => new { x.DueDate, x.OutstandingAmount }).ToListAsync(cancellationToken);
        return rows.Select(x => (x.DueDate, x.OutstandingAmount)).ToList();
    }

    public void Add(Invoice invoice) => db.Invoices.Add(invoice);
    public void Add(InvoiceStatusHistory history) => db.InvoiceStatusHistory.Add(history);

    // Payment methods

    public async Task EnsureDefaultPaymentMethodsAsync(Guid tenantId, Guid shopId, CancellationToken cancellationToken)
    {
        // Idempotent and race-safe: concurrent first requests insert the built-in methods once.
        await using var command = Command("""
            INSERT INTO payment_methods
                (payment_method_id, tenant_id, shop_id, method_code, method_name, requires_reference, is_system, is_active, sort_order, created_at, updated_at)
            SELECT gen_random_uuid(), @tenantId, @shopId, v.code, v.name, v.requires_reference, TRUE, TRUE, v.sort_order, now(), now()
            FROM (VALUES
                ('cash', 'Cash', FALSE, 10),
                ('upi', 'UPI', TRUE, 20),
                ('bank_transfer', 'Bank transfer', TRUE, 30),
                ('card', 'Card', TRUE, 40),
                ('cheque', 'Cheque', TRUE, 50),
                ('customer_credit', 'Customer credit', FALSE, 900)) AS v(code, name, requires_reference, sort_order)
            ON CONFLICT (tenant_id, shop_id, method_code) DO NOTHING
            """, ("tenantId", tenantId), ("shopId", shopId));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public Task<List<PaymentMethod>> GetPaymentMethodsAsync(Guid shopId, CancellationToken cancellationToken) =>
        db.PaymentMethods.Where(x => x.ShopId == shopId && x.MethodCode != PaymentMethodCodes.CustomerCredit)
            .OrderBy(x => x.SortOrder).ThenBy(x => x.MethodName)
            .ToListAsync(cancellationToken);

    public Task<PaymentMethod?> GetPaymentMethodAsync(Guid paymentMethodId, CancellationToken cancellationToken) =>
        db.PaymentMethods.SingleOrDefaultAsync(x => x.PaymentMethodId == paymentMethodId, cancellationToken);

    public Task<PaymentMethod?> GetPaymentMethodByCodeAsync(string methodCode, CancellationToken cancellationToken) =>
        db.PaymentMethods.SingleOrDefaultAsync(x => x.MethodCode == methodCode, cancellationToken);

    public void Add(PaymentMethod method) => db.PaymentMethods.Add(method);

    // Payments

    public Task<Payment?> GetPaymentAsync(Guid paymentId, CancellationToken cancellationToken) =>
        db.Payments.Include(x => x.Allocations)
            .SingleOrDefaultAsync(x => x.PaymentId == paymentId, cancellationToken);

    public async Task LockPaymentAsync(Guid tenantId, Guid shopId, Guid paymentId, CancellationToken cancellationToken)
    {
        await using var command = Command("""
            SELECT payment_id FROM payments
            WHERE tenant_id = @tenantId AND shop_id = @shopId AND payment_id = @paymentId
            FOR UPDATE
            """, ("tenantId", tenantId), ("shopId", shopId), ("paymentId", paymentId));
        await command.ExecuteScalarAsync(cancellationToken);
    }

    public async Task<(List<PaymentListData> Items, int TotalCount, decimal TotalAmount)> SearchPaymentsAsync(
        PaymentSearchCriteria criteria, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        var query =
            from payment in db.Payments
            join customer in db.Customers
                on new { payment.TenantId, payment.CustomerId } equals new { customer.TenantId, customer.CustomerId }
            select new { Payment = payment, customer.CustomerName };
        if (criteria.CustomerId is Guid customerId) query = query.Where(x => x.Payment.CustomerId == customerId);
        if (!string.IsNullOrWhiteSpace(criteria.Customer))
            query = query.Where(x => EF.Functions.ILike(x.CustomerName, "%" + EscapeLike(criteria.Customer.Trim()) + "%"));
        if (criteria.InvoiceId is Guid invoiceId)
            query = query.Where(x => x.Payment.Allocations.Any(a => a.InvoiceId == invoiceId));
        if (criteria.PaymentMethodId is Guid methodId) query = query.Where(x => x.Payment.PaymentMethodId == methodId);
        if (!string.IsNullOrWhiteSpace(criteria.Status)) query = query.Where(x => x.Payment.Status == criteria.Status);
        if (criteria.FromDate is DateOnly from) query = query.Where(x => x.Payment.PaymentDate >= from);
        if (criteria.ToDate is DateOnly to) query = query.Where(x => x.Payment.PaymentDate <= to);
        if (criteria.HasUnallocated == true) query = query.Where(x => x.Payment.UnallocatedAmount > 0 && x.Payment.Status == PaymentStatuses.Recorded);

        var total = await query.CountAsync(cancellationToken);
        var amount = await query.Where(x => x.Payment.Status == PaymentStatuses.Recorded)
            .SumAsync(x => (decimal?)x.Payment.Amount, cancellationToken) ?? 0;
        var items = await query
            .OrderByDescending(x => x.Payment.PaymentDate).ThenByDescending(x => x.Payment.RecordedAt)
            .Skip((criteria.Page - 1) * criteria.PageSize)
            .Take(criteria.PageSize)
            .Select(x => new PaymentListData(x.Payment, x.CustomerName))
            .ToListAsync(cancellationToken);
        return (items, total, amount);
    }

    public async Task<List<(PaymentAllocation Allocation, Payment Payment)>> GetInvoiceAllocationsAsync(
        Guid invoiceId, CancellationToken cancellationToken)
    {
        var rows = await db.PaymentAllocations
            .Where(x => x.InvoiceId == invoiceId)
            .Include(x => x.Payment)
            .OrderBy(x => x.CreatedAt)
            .ToListAsync(cancellationToken);
        return rows.Select(x => (x, x.Payment)).ToList();
    }

    public void Add(Payment payment) => db.Payments.Add(payment);
    public void Add(PaymentAllocation allocation) => db.PaymentAllocations.Add(allocation);

    // Receivables

    public async Task<CustomerBalanceData?> GetCustomerBalanceAsync(
        Guid shopId, Guid customerId, DateOnly today, CancellationToken cancellationToken) =>
        (await BalanceQuery(shopId, today).SingleOrDefaultAsync(x => x.CustomerId == customerId, cancellationToken))?.ToData();

    public async Task<(List<CustomerBalanceData> Items, int TotalCount)> SearchCustomerBalancesAsync(
        Guid shopId, string? customer, bool outstandingOnly, DateOnly today, int page, int pageSize, CancellationToken cancellationToken)
    {
        var query = BalanceQuery(shopId, today);
        if (!string.IsNullOrWhiteSpace(customer))
        {
            var pattern = "%" + EscapeLike(customer.Trim()) + "%";
            query = query.Where(x => EF.Functions.ILike(x.CustomerName, pattern)
                || EF.Functions.ILike(x.CustomerCode, pattern) || EF.Functions.ILike(x.MobileNumber, pattern));
        }
        if (outstandingOnly) query = query.Where(x => x.Outstanding > 0 || x.AdvanceBalance > 0 || x.CreditBalance > 0);
        var total = await query.CountAsync(cancellationToken);
        var rows = await query.OrderByDescending(x => x.Outstanding).ThenBy(x => x.CustomerName).ThenBy(x => x.CustomerId)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .ToListAsync(cancellationToken);
        return (rows.Select(x => x.ToData()).ToList(), total);
    }

    // Projected with an object initializer (not a constructor) so that EF can still filter and sort on the members.
    // Each aggregate is an inline correlated subquery; EF cannot project a 'let'-bound IQueryable.
    private sealed class BalanceRow
    {
        public Guid CustomerId { get; init; }
        public string CustomerCode { get; init; } = string.Empty;
        public string CustomerName { get; init; } = string.Empty;
        public string MobileNumber { get; init; } = string.Empty;
        public int OpenInvoiceCount { get; init; }
        public decimal TotalInvoiced { get; init; }
        public decimal TotalPaid { get; init; }
        public decimal Outstanding { get; init; }
        public decimal OverdueAmount { get; init; }
        public decimal AdvanceBalance { get; init; }
        public DateOnly? OldestDueDate { get; init; }
        public decimal CreditBalance { get; init; }

        public CustomerBalanceData ToData() => new(CustomerId, CustomerCode, CustomerName, MobileNumber, OpenInvoiceCount,
            TotalInvoiced, TotalPaid, Outstanding, OverdueAmount, AdvanceBalance, OldestDueDate, CreditBalance);
    }

    private IQueryable<BalanceRow> BalanceQuery(Guid shopId, DateOnly today) =>
            from mapping in db.CustomerShopMappings
            where mapping.ShopId == shopId
            join customer in db.Customers
                on new { mapping.TenantId, mapping.CustomerId } equals new { customer.TenantId, customer.CustomerId }
            select new BalanceRow
            {
                CustomerId = customer.CustomerId,
                CustomerCode = customer.CustomerCode,
                CustomerName = customer.CustomerName,
                MobileNumber = customer.MobileNumber,
                OpenInvoiceCount = db.Invoices.Where(i => i.CustomerId == customer.CustomerId && i.Status == InvoiceStatuses.Issued).Count(i => i.OutstandingAmount > 0),
                TotalInvoiced = db.Invoices.Where(i => i.CustomerId == customer.CustomerId && i.Status == InvoiceStatuses.Issued).Sum(i => (decimal?)i.GrandTotal) ?? 0,
                TotalPaid = db.Invoices.Where(i => i.CustomerId == customer.CustomerId && i.Status == InvoiceStatuses.Issued).Sum(i => (decimal?)i.AmountPaid) ?? 0,
                Outstanding = db.Invoices.Where(i => i.CustomerId == customer.CustomerId && i.Status == InvoiceStatuses.Issued).Sum(i => (decimal?)i.OutstandingAmount) ?? 0,
                OverdueAmount = db.Invoices.Where(i => i.CustomerId == customer.CustomerId && i.Status == InvoiceStatuses.Issued).Where(i => i.OutstandingAmount > 0 && i.DueDate < today).Sum(i => (decimal?)i.OutstandingAmount) ?? 0,
                AdvanceBalance = db.Payments.Where(p => p.CustomerId == customer.CustomerId && p.Status == PaymentStatuses.Recorded)
                    .Sum(p => (decimal?)p.UnallocatedAmount) ?? 0,
                OldestDueDate = db.Invoices.Where(i => i.CustomerId == customer.CustomerId && i.Status == InvoiceStatuses.Issued).Where(i => i.OutstandingAmount > 0).Min(i => (DateOnly?)i.DueDate),
                // The ledger's running balance: the newest entry for the customer in this shop.
                CreditBalance = db.CustomerCreditTransactions.Where(c => c.CustomerId == customer.CustomerId && c.ShopId == shopId)
                    .OrderByDescending(c => c.EntryNumber).Select(c => (decimal?)c.BalanceAfter).FirstOrDefault() ?? 0,
            };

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

    private sealed class BillingTransaction(IDbContextTransaction transaction, string? savepoint = null) : IBillingTransaction
    {
        private bool completed;

        public async Task CommitAsync(CancellationToken cancellationToken)
        {
            if (savepoint is null) await transaction.CommitAsync(cancellationToken);
            else await transaction.ReleaseSavepointAsync(savepoint, cancellationToken);
            completed = true;
        }

        public async ValueTask DisposeAsync()
        {
            if (savepoint is null)
            {
                await transaction.DisposeAsync();
                return;
            }
            if (!completed) await transaction.RollbackToSavepointAsync(savepoint);
        }
    }
}
