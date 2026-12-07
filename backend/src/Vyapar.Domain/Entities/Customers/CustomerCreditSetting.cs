using Vyapar.Domain.Entities.Tenants;

namespace Vyapar.Domain.Entities.Customers;

/// <summary>Customer credit configuration. Absent row means credit is not allowed.</summary>
public sealed class CustomerCreditSetting : ITenantOwnedEntity
{
    public Guid CustomerCreditSettingId { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid CustomerId { get; set; }
    public bool CreditAllowed { get; set; }

    /// <summary>Maximum outstanding amount in the shop currency. Never negative.</summary>
    public decimal CreditLimit { get; set; }

    public int PaymentDueDays { get; set; }

    /// <summary>Internal notes, visible only to users who can manage credit.</summary>
    public string? CreditNotes { get; set; }

    public Guid? UpdatedByUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public Customer Customer { get; set; } = null!;
}
