using Vyapar.Domain.Entities.Products;
using Vyapar.Domain.Entities.Tenants;

namespace Vyapar.Domain.Entities.Pricing;

/// <summary>
/// The price of one SKU in one price list for a date range. A SKU can have a current and future (scheduled)
/// prices in a list; active ranges never overlap (database exclusion constraint). Every change to these rows is
/// recorded in <see cref="SkuPriceHistory"/> within the same transaction.
/// </summary>
public sealed class PriceListItem : ITenantOwnedEntity
{
    public Guid PriceListItemId { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid PriceListId { get; set; }
    public Guid ProductSkuId { get; set; }

    /// <summary>Price per selling unit of the SKU, in the list's currency.</summary>
    public decimal SellingPrice { get; set; }

    /// <summary>Optional minimum quantity (in selling units) at which this price applies.</summary>
    public decimal? MinSellingQuantity { get; set; }

    public DateOnly EffectiveFrom { get; set; }
    public DateOnly? EffectiveTo { get; set; }
    public bool IsActive { get; set; } = true;
    public Guid? CreatedByUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public PriceList PriceList { get; set; } = null!;
    public ProductSku Sku { get; set; } = null!;

    public bool IsEffectiveOn(DateOnly date) => IsActive && EffectiveFrom <= date && (EffectiveTo is null || EffectiveTo >= date);
}
