using Vyapar.Domain.Entities.Tenants;

namespace Vyapar.Domain.Entities.Orders;

public sealed class OrderItem : ITenantOwnedEntity
{
    public Guid OrderItemId { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid ShopId { get; set; }
    public Guid OrderId { get; set; }
    public Guid ProductId { get; set; }
    public Guid ProductSkuId { get; set; }
    public required string ProductNameSnapshot { get; set; }
    public required string SkuCodeSnapshot { get; set; }
    public string? VariantSnapshot { get; set; }
    public string? PackagingSnapshot { get; set; }
    public required string UnitNameSnapshot { get; set; }
    public decimal Quantity { get; set; }
    public decimal BaseUnitPrice { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal? OverrideUnitPrice { get; set; }
    public decimal ManualDiscountPercent { get; set; }
    public string? AdjustmentReason { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal TaxableAmount { get; set; }
    public decimal CgstAmount { get; set; }
    public decimal SgstAmount { get; set; }
    public decimal IgstAmount { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal FinalLineAmount { get; set; }
    public string? PricingSource { get; set; }
    public string? PriceSnapshotJson { get; set; }
    public string? TaxSnapshotJson { get; set; }
    public DateTimeOffset? PriceLockedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public Order Order { get; set; } = null!;
    public ICollection<OrderFulfillmentItem> FulfillmentItems { get; } = [];
    public ICollection<BulkOrderAmendmentItem> BulkAmendmentItems { get; } = [];
}
