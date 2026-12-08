using System.ComponentModel.DataAnnotations;

namespace Vyapar.Api.Modules.Billing.DTOs;

public sealed class PaymentAllocationRequest
{
    [Required] public Guid InvoiceId { get; init; }
    [Range(typeof(decimal), "0.01", "999999999999")] public decimal Amount { get; init; }
}

public class InvoicePaymentRequest
{
    [Required] public Guid PaymentMethodId { get; init; }
    [Range(typeof(decimal), "0.01", "999999999999")] public decimal Amount { get; init; }

    /// <summary>Defaults to today in the shop's time zone; cannot be in the future.</summary>
    public DateOnly? PaymentDate { get; init; }

    [MaxLength(100)] public string? ReferenceNumber { get; init; }
    [MaxLength(1000)] public string? Notes { get; init; }

    /// <summary>The staff member who received the money; defaults to the current user.</summary>
    public Guid? ReceivedByUserId { get; init; }
}

public sealed class RecordPaymentRequest : InvoicePaymentRequest
{
    [Required] public Guid CustomerId { get; init; }

    [MaxLength(50)] public IReadOnlyList<PaymentAllocationRequest> Allocations { get; init; } = [];

    /// <summary>
    /// Must be true to keep any part of the amount unallocated as a customer advance. Without it the
    /// allocations must account for the whole amount, and no allocation may exceed an invoice's outstanding amount.
    /// </summary>
    public bool AllowAdvance { get; init; }
}

public sealed class AllocatePaymentRequest
{
    [Required] public Guid InvoiceId { get; init; }
    [Range(typeof(decimal), "0.01", "999999999999")] public decimal Amount { get; init; }
}

public sealed class ReversalRequest
{
    [Required, MaxLength(1000)] public string Reason { get; init; } = string.Empty;
}

public sealed class PaymentListRequest
{
    public Guid? CustomerId { get; init; }
    [MaxLength(200)] public string? Customer { get; init; }
    public Guid? InvoiceId { get; init; }
    public Guid? PaymentMethodId { get; init; }
    [RegularExpression("^(recorded|reversed)$")] public string? Status { get; init; }
    public DateOnly? FromDate { get; init; }
    public DateOnly? ToDate { get; init; }
    public bool? HasUnallocated { get; init; }
    [Range(1, 100000)] public int Page { get; init; } = 1;
    [Range(1, 100)] public int PageSize { get; init; } = 20;
}

public sealed class CreatePaymentMethodRequest
{
    [Required, RegularExpression("^[a-z][a-z0-9_]{1,29}$", ErrorMessage = "Code must be 2-30 lowercase letters, digits or underscores, starting with a letter.")]
    public string MethodCode { get; init; } = string.Empty;

    [Required, MaxLength(60)] public string MethodName { get; init; } = string.Empty;
    public bool RequiresReference { get; init; }
    [Range(0, 1000)] public int SortOrder { get; init; } = 100;
}

public sealed class UpdatePaymentMethodRequest
{
    [Required, MaxLength(60)] public string MethodName { get; init; } = string.Empty;
    public bool RequiresReference { get; init; }
    public bool IsActive { get; init; } = true;
    [Range(0, 1000)] public int SortOrder { get; init; } = 100;
}
