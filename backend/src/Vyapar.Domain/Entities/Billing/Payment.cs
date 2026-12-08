using Vyapar.Domain.Entities.Tenants;

namespace Vyapar.Domain.Entities.Billing;

public static class PaymentStatuses
{
    public const string Recorded = "recorded";
    public const string Reversed = "reversed";
}

/// <summary>Built-in method codes created for every shop. Shops can add their own codes.</summary>
public static class PaymentMethodCodes
{
    public const string Cash = "cash";
    public const string Upi = "upi";
    public const string BankTransfer = "bank_transfer";
    public const string Card = "card";
    public const string Cheque = "cheque";

    /// <summary>
    /// Reserved system method used when customer credit (from returns) is applied to an invoice. It cannot be
    /// chosen when recording money received, and is not listed with the shop's payment methods.
    /// </summary>
    public const string CustomerCredit = "customer_credit";
}

public sealed class PaymentMethod : ITenantOwnedEntity
{
    public Guid PaymentMethodId { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid ShopId { get; set; }
    public required string MethodCode { get; set; }
    public required string MethodName { get; set; }
    public bool RequiresReference { get; set; }
    public bool IsSystem { get; set; }
    public bool IsActive { get; set; } = true;
    public int SortOrder { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>
/// Money received from a customer. The amount never changes after recording; corrections reverse the
/// payment (with a reason) and record a new one. Unallocated money is the customer's advance.
/// </summary>
public sealed class Payment : ITenantOwnedEntity
{
    public Guid PaymentId { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid ShopId { get; set; }
    public Guid CustomerId { get; set; }
    public required string PaymentNumber { get; set; }
    public Guid PaymentMethodId { get; set; }
    public required string MethodCodeSnapshot { get; set; }
    public required string MethodNameSnapshot { get; set; }
    public required string CurrencyCode { get; set; }
    public decimal Amount { get; set; }

    /// <summary>Net of active allocations. Maintained in the same transaction as each allocation row.</summary>
    public decimal AllocatedAmount { get; set; }

    public decimal UnallocatedAmount { get; set; }
    public DateOnly PaymentDate { get; set; }
    public string? ReferenceNumber { get; set; }
    public string? Notes { get; set; }
    public bool IsAdvance { get; set; }
    public string Status { get; set; } = PaymentStatuses.Recorded;
    public Guid ReceivedByUserId { get; set; }
    public Guid RecordedByUserId { get; set; }
    public DateTimeOffset RecordedAt { get; set; } = DateTimeOffset.UtcNow;
    public Guid? ReversedByUserId { get; set; }
    public DateTimeOffset? ReversedAt { get; set; }
    public string? ReversalReason { get; set; }

    public ICollection<PaymentAllocation> Allocations { get; } = [];
}

/// <summary>
/// Append-only link between a payment and an invoice. A reversal is a new row with a negative amount
/// that points at the allocation it reverses; rows are never updated or deleted.
/// </summary>
public sealed class PaymentAllocation : ITenantOwnedEntity
{
    public Guid PaymentAllocationId { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid ShopId { get; set; }
    public Guid PaymentId { get; set; }
    public Guid InvoiceId { get; set; }
    public Guid CustomerId { get; set; }
    public decimal Amount { get; set; }
    public Guid? ReversesAllocationId { get; set; }
    public string? Reason { get; set; }
    public Guid CreatedByUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public Payment Payment { get; set; } = null!;
}
