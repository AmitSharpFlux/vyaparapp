using Vyapar.Domain.Entities.Tenants;

namespace Vyapar.Domain.Entities.Gst;

public sealed class ProductTaxConfiguration : ITenantOwnedEntity
{
    public Guid ProductTaxConfigurationId { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid ShopId { get; set; }
    public Guid ProductId { get; set; }
    public Guid? ProductSkuId { get; set; }
    public Guid? GstTaxRateId { get; set; }
    public bool IsTaxExempt { get; set; }
    public string? HsnSacCode { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public GstTaxRate? GstTaxRate { get; set; }
}
