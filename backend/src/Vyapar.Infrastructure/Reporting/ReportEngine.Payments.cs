using Microsoft.EntityFrameworkCore;
using Vyapar.Application.Reports;
using Vyapar.Domain.Entities.Billing;
using Vyapar.Domain.Entities.Returns;
using Vyapar.Infrastructure.Persistence.Repositories.Billing;

namespace Vyapar.Infrastructure.Reporting;

/// <summary>
/// Money received comes from payment records (never from invoice totals); open amounts come from each invoice's
/// stored outstanding amount, which the payment allocations maintain. An unpaid or partly paid invoice past its due
/// date is overdue (the same rule as the invoice screens). Customer balances reuse <see cref="CustomerBalanceQuery"/>.
/// </summary>
public sealed partial class ReportEngine
{
    public sealed class PaymentHistoryRow
    {
        public Guid PaymentId { get; init; }
        public string PaymentNumber { get; init; } = string.Empty;
        public DateOnly PaymentDate { get; init; }
        public Guid CustomerId { get; init; }
        public string? CustomerName { get; init; }
        public string MethodName { get; init; } = string.Empty;
        public string? ReferenceNumber { get; init; }
        public string Status { get; init; } = string.Empty;
        public decimal Amount { get; init; }
        public decimal Allocated { get; init; }
        public decimal Unallocated { get; init; }
    }

    public sealed class InvoiceStatusRow
    {
        public Guid InvoiceId { get; init; }
        public string InvoiceNumber { get; init; } = string.Empty;
        public DateOnly InvoiceDate { get; init; }
        public DateOnly DueDate { get; init; }
        public Guid CustomerId { get; init; }
        public string CustomerName { get; init; } = string.Empty;
        public string PaymentStatus { get; init; } = string.Empty;
        public decimal Total { get; init; }
        public decimal Paid { get; init; }
        public decimal Outstanding { get; init; }
        public DateOnly Today { get; init; }

        public int DaysOverdue => PaymentStatus == InvoicePaymentStatuses.Overdue ? Today.DayNumber - DueDate.DayNumber : 0;
    }

    public sealed class OutstandingRow
    {
        public Guid CustomerId { get; init; }
        public string CustomerCode { get; init; } = string.Empty;
        public string CustomerName { get; init; } = string.Empty;
        public string MobileNumber { get; init; } = string.Empty;
        public int OpenInvoices { get; init; }
        public decimal Invoiced { get; init; }
        public decimal Paid { get; init; }
        public decimal Outstanding { get; init; }
        public decimal Overdue { get; init; }
        public decimal Advance { get; init; }
        public decimal Credit { get; init; }
        public decimal NetBalance { get; init; }
        public DateOnly? OldestDueDate { get; init; }
    }

    private void RegisterPayments()
    {
        Add("payments.methods", ReportAreas.Payments, "Collections by method",
            "Payments received per method (cash, UPI, bank transfer, card, cheque…) from recorded payments.",
            [F.Dates, F.Customer], ReportDefaultRanges.Month, "amount", true, Pie("methodName", "amount"),
            PaymentMethodColumns(), (info, q, ct) => Table(info, q, PaymentsByMethod(q), ct),
            "Customer credit is a settlement from return credit, not money received.");

        Add("payments.history", ReportAreas.Payments, "Payment collection history",
            "Every payment recorded in the period with its allocation to invoices. Reversed payments are listed with status reversed.",
            [F.Dates, F.Customer, F.Status], ReportDefaultRanges.Month, "paymentDate", true, null,
            [Text("paymentNumber", "Payment"), Date("paymentDate", "Date"), Text("customerName", "Customer"), Text("methodName", "Method"),
             Text("referenceNumber", "Reference"), Status("status", "Status"), Money("amount", "Amount"),
             Money("allocated", "Allocated"), Money("unallocated", "Advance")],
            (info, q, ct) => Table(info, q, PaymentHistory(q), ct),
            "Totals include reversed payments only when the status filter selects them.");

        Add("payments.invoices", ReportAreas.Payments, "Invoices by payment status",
            "Issued invoices with total, paid and outstanding. Filter status: paid, partially_paid, unpaid, overdue or open.",
            [F.Dates, F.Customer, F.Status], ReportDefaultRanges.All, "invoiceDate", true, null,
            InvoiceStatusColumns(), (info, q, ct) => Table(info, q, InvoicesByStatus(q), ct));

        Add("payments.outstanding", ReportAreas.Payments, "Customer outstanding balances",
            "Open balance per customer today: outstanding and overdue invoices, advances and return credit.",
            [F.Customer], ReportDefaultRanges.None, "outstanding", true, Bar("customerName", "outstanding"),
            OutstandingColumns(), (info, q, ct) => Table(info, q, Outstanding(q), ct),
            "Net balance = outstanding − advance − customer credit.");
    }

    private static ReportColumn[] InvoiceStatusColumns() =>
        [Text("invoiceNumber", "Invoice"), Date("invoiceDate", "Date"), Date("dueDate", "Due"), Text("customerName", "Customer"),
         Status("paymentStatus", "Payment status"), Money("total", "Invoice total"), Money("paid", "Paid"),
         Money("outstanding", "Outstanding"), new("daysOverdue", "Days overdue", ReportColumnTypes.Count, Sortable: false)];

    private static ReportColumn[] OutstandingColumns() =>
        [Text("customerName", "Customer"), Text("customerCode", "Code"), Text("mobileNumber", "Mobile"),
         Count("openInvoices", "Open invoices"), Money("invoiced", "Invoiced"), Money("paid", "Paid"),
         Money("outstanding", "Outstanding"), Money("overdue", "Overdue"), Money("advance", "Advance"),
         Money("credit", "Customer credit"), Money("netBalance", "Net balance"), Date("oldestDueDate", "Oldest due")];

    private IQueryable<PaymentHistoryRow> PaymentHistory(ReportQuery q)
    {
        var payments = db.Payments.IgnoreQueryFilters().Where(x => x.TenantId == q.TenantId && x.ShopId == q.ShopId);
        if (q.From is DateOnly from) payments = payments.Where(x => x.PaymentDate >= from);
        if (q.To is DateOnly to) payments = payments.Where(x => x.PaymentDate <= to);
        if (q.CustomerId is Guid customerId) payments = payments.Where(x => x.CustomerId == customerId);
        payments = payments.Where(x => x.Status == (string.IsNullOrWhiteSpace(q.Status) ? PaymentStatuses.Recorded : q.Status));
        return payments.Select(x => new PaymentHistoryRow
        {
            PaymentId = x.PaymentId,
            PaymentNumber = x.PaymentNumber,
            PaymentDate = x.PaymentDate,
            CustomerId = x.CustomerId,
            CustomerName = db.Customers.IgnoreQueryFilters().Where(cn => cn.CustomerId == x.CustomerId).Select(cn => cn.CustomerName).FirstOrDefault(),
            MethodName = x.MethodNameSnapshot,
            ReferenceNumber = x.ReferenceNumber,
            Status = x.Status,
            Amount = x.Amount,
            Allocated = x.AllocatedAmount,
            Unallocated = x.UnallocatedAmount,
        });
    }

    private IQueryable<InvoiceStatusRow> InvoicesByStatus(ReportQuery q)
    {
        var today = q.Today;
        var invoices = IssuedInvoices(q);
        invoices = q.Status switch
        {
            InvoicePaymentStatuses.Paid => invoices.Where(x => x.PaymentStatus == InvoicePaymentStatuses.Paid),
            InvoicePaymentStatuses.PartiallyPaid => invoices.Where(x => x.PaymentStatus == InvoicePaymentStatuses.PartiallyPaid && x.DueDate >= today),
            InvoicePaymentStatuses.Unpaid => invoices.Where(x => x.PaymentStatus == InvoicePaymentStatuses.Unpaid && x.DueDate >= today),
            InvoicePaymentStatuses.Overdue => invoices.Where(x =>
                (x.PaymentStatus == InvoicePaymentStatuses.Unpaid || x.PaymentStatus == InvoicePaymentStatuses.PartiallyPaid) && x.DueDate < today),
            "open" => invoices.Where(x => x.OutstandingAmount > 0),
            _ => invoices,
        };
        return invoices.Select(x => new InvoiceStatusRow
        {
            InvoiceId = x.InvoiceId,
            InvoiceNumber = x.InvoiceNumber,
            InvoiceDate = x.InvoiceDate,
            DueDate = x.DueDate,
            CustomerId = x.CustomerId,
            CustomerName = x.CustomerNameSnapshot,
            PaymentStatus = (x.PaymentStatus == InvoicePaymentStatuses.Unpaid || x.PaymentStatus == InvoicePaymentStatuses.PartiallyPaid) && x.DueDate < today
                ? InvoicePaymentStatuses.Overdue
                : x.PaymentStatus,
            Total = x.GrandTotal,
            Paid = x.AmountPaid,
            Outstanding = x.OutstandingAmount,
            Today = today,
        });
    }

    private IQueryable<OutstandingRow> Outstanding(ReportQuery q)
    {
        var balances = CustomerBalanceQuery.Build(db, q.ShopId, q.Today);
        if (q.CustomerId is Guid customerId) balances = balances.Where(x => x.CustomerId == customerId);
        return balances
            .Where(x => x.Outstanding != 0 || x.AdvanceBalance != 0 || x.CreditBalance != 0)
            .Select(x => new OutstandingRow
            {
                CustomerId = x.CustomerId,
                CustomerCode = x.CustomerCode,
                CustomerName = x.CustomerName,
                MobileNumber = x.MobileNumber,
                OpenInvoices = x.OpenInvoiceCount,
                Invoiced = x.TotalInvoiced,
                Paid = x.TotalPaid,
                Outstanding = x.Outstanding,
                Overdue = x.OverdueAmount,
                Advance = x.AdvanceBalance,
                Credit = x.CreditBalance,
                NetBalance = x.Outstanding - x.AdvanceBalance - x.CreditBalance,
                OldestDueDate = x.OldestDueDate,
            });
    }
}
