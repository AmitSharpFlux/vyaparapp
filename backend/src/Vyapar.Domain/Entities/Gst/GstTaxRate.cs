using Vyapar.Domain.Entities.Shops;
using Vyapar.Domain.Entities.Tenants;

namespace Vyapar.Domain.Entities.Gst;

public sealed class GstTaxRate : ITenantOwnedEntity
{
    public Guid GstTaxRateId { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid ShopId { get; set; }
    public required string RateCode { get; set; }
    public required string RateName { get; set; }
    public decimal RatePercentage { get; set; }
    public DateOnly EffectiveFrom { get; set; }
    public DateOnly? EffectiveTo { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public Shop Shop { get; set; } = null!;

    public bool IsEffectiveOn(DateOnly date) =>
        date >= EffectiveFrom && (EffectiveTo is null || date <= EffectiveTo.Value);
}
