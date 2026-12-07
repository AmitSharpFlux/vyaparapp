using Vyapar.Domain.Entities.Tenants;

namespace Vyapar.Domain.Entities.Pricing;

/// <summary>Where a price change came from.</summary>
public static class PriceChangeSources
{
    public const string Manual = "manual";
    public const string Bulk = "bulk";
    public const string Import = "import";
    public const string Copy = "copy";
}

/// <summary>What happened to the price.</summary>
public static class PriceChangeTypes
{
    /// <summary>A price was set (first price, new value, or a scheduled future price).</summary>
    public const string Set = "set";

    /// <summary>The SKU's price was removed from the list from the effective date on.</summary>
    public const string Removed = "removed";
}

/// <summary>
/// Append-only audit of SKU price changes. Rows are never updated or deleted: a database trigger rejects any
/// UPDATE or DELETE, and the row-level security policies only allow SELECT and INSERT.
/// </summary>
public sealed class SkuPriceHistory : ITenantOwnedEntity
{
    public Guid SkuPriceHistoryId { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid PriceListId { get; set; }
    public Guid ProductSkuId { get; set; }

    /// <summary>The price row created or changed (null only if it no longer applies, e.g. removal of a scheduled price).</summary>
    public Guid? PriceListItemId { get; set; }

    /// <summary><see cref="PriceChangeTypes"/>.</summary>
    public required string ChangeType { get; set; }

    /// <summary><see cref="PriceChangeSources"/>.</summary>
    public required string ChangeSource { get; set; }

    /// <summary>The price in effect on <see cref="EffectiveFrom"/> before the change; null if there was none.</summary>
    public decimal? PreviousPrice { get; set; }

    /// <summary>The new price; null when the price was removed.</summary>
    public decimal? NewPrice { get; set; }

    public decimal? PreviousMinSellingQuantity { get; set; }
    public decimal? NewMinSellingQuantity { get; set; }

    /// <summary>Date from which the change applies.</summary>
    public DateOnly EffectiveFrom { get; set; }

    public required string Reason { get; set; }

    /// <summary>Groups the rows of one bulk update, import or copy.</summary>
    public Guid? OperationId { get; set; }

    public Guid? ChangedByUserId { get; set; }
    public DateTimeOffset ChangedAt { get; set; } = DateTimeOffset.UtcNow;
}
