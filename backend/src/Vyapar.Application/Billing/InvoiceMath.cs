using Vyapar.Domain.Entities.Billing;

namespace Vyapar.Application.Billing;

/// <summary>Pure money and status rules for invoices and payments. All amounts are decimals rounded to paise.</summary>
public static class InvoiceMath
{
    public static decimal Round(decimal amount) => decimal.Round(amount, 2, MidpointRounding.AwayFromZero);

    /// <summary>Stored payment status from the totals. <c>overdue</c> is derived separately from the due date.</summary>
    public static string StoredPaymentStatus(string invoiceStatus, decimal grandTotal, decimal amountPaid)
    {
        if (invoiceStatus == InvoiceStatuses.Cancelled) return InvoicePaymentStatuses.Cancelled;
        if (amountPaid <= 0) return grandTotal == 0 ? InvoicePaymentStatuses.Paid : InvoicePaymentStatuses.Unpaid;
        return amountPaid >= grandTotal ? InvoicePaymentStatuses.Paid : InvoicePaymentStatuses.PartiallyPaid;
    }

    /// <summary>The status shown to users: an unpaid or partly paid invoice past its due date is overdue.</summary>
    public static string EffectivePaymentStatus(string storedStatus, DateOnly dueDate, DateOnly today) =>
        storedStatus is InvoicePaymentStatuses.Unpaid or InvoicePaymentStatuses.PartiallyPaid && dueDate < today
            ? InvoicePaymentStatuses.Overdue
            : storedStatus;

    public static int DaysOverdue(string effectiveStatus, DateOnly dueDate, DateOnly today) =>
        effectiveStatus == InvoicePaymentStatuses.Overdue ? today.DayNumber - dueDate.DayNumber : 0;

    /// <summary>Ageing bucket of an open invoice by days past due.</summary>
    public static string AgeingBucket(int daysOverdue) => daysOverdue switch
    {
        <= 0 => "current",
        <= 30 => "1_30",
        <= 60 => "31_60",
        <= 90 => "61_90",
        _ => "over_90",
    };

    /// <summary>Round-off to the nearest rupee: the signed amount to add to <paramref name="total"/>.</summary>
    public static decimal RoundOffToRupee(decimal total) =>
        decimal.Round(total, 0, MidpointRounding.AwayFromZero) - total;
}
