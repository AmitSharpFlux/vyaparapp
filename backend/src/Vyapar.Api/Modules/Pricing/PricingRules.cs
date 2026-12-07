using Vyapar.Api.Modules.Pricing.DTOs;
using Vyapar.Domain.Entities.Pricing;
using Vyapar.Domain.Entities.Products;

namespace Vyapar.Api.Modules.Pricing;

/// <summary>Validation and arithmetic for prices. Money is always <see cref="decimal"/>, never floating point.</summary>
public static class PricingRules
{
    public const decimal MaxPrice = 1_000_000_000m;

    public static readonly IReadOnlyList<decimal> RoundingSteps = [0.01m, 0.05m, 0.10m, 0.50m, 1m, 5m, 10m];

    /// <summary>Problem with a price, or null: greater than zero, at most 2 decimal places, at most 1,000,000,000.</summary>
    public static string? PriceProblem(decimal price) =>
        price <= 0 ? "The price must be greater than zero."
        : price > MaxPrice ? "The price is too large."
        : decimal.Round(price, 2) != price ? "Use at most 2 decimal places."
        : null;

    /// <summary>Problem with a minimum selling quantity for the SKU, or null.</summary>
    public static string? MinQuantityProblem(decimal? quantity, ProductSku sku)
    {
        ArgumentNullException.ThrowIfNull(sku);
        if (quantity is not decimal q)
        {
            return null;
        }

        if (q <= 0 || q > 1_000_000m || decimal.Round(q, 4) != q)
        {
            return "The minimum quantity must be greater than zero with at most 4 decimal places.";
        }

        var loose = sku.PackagingOption.PackagingType == PackagingTypes.Loose;
        return (!loose || !sku.PackagingOption.SellingUnit.AllowsDecimal) && q != decimal.Truncate(q)
            ? "This SKU is sold in whole units, so the minimum quantity must be a whole number."
            : null;
    }

    /// <summary>Rounds to the nearest multiple of <paramref name="step"/> (halves away from zero).</summary>
    public static decimal Round(decimal value, decimal step) =>
        decimal.Round(Math.Round(value / step, MidpointRounding.AwayFromZero) * step, 2);

    /// <summary>The new price for an adjusting bulk mode.</summary>
    public static decimal Adjust(decimal price, string mode, decimal value, decimal step) => mode switch
    {
        BulkPriceModes.Percentage => Round(price * (1 + (value / 100m)), step),
        BulkPriceModes.FixedAmount => Round(price + value, step),
        _ => throw new ArgumentOutOfRangeException(nameof(mode)),
    };

    public static string? DateProblem(DateOnly from, DateOnly today, PriceList list)
    {
        ArgumentNullException.ThrowIfNull(list);
        if (from < today)
        {
            return "Prices cannot be changed for past dates; history must reflect what applied then.";
        }

        if (from < list.EffectiveFrom || (list.EffectiveTo is DateOnly end && from > end))
        {
            return $"The date must be within the price list's dates ({list.EffectiveFrom:yyyy-MM-dd} to {(list.EffectiveTo?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) ?? "open")}).";
        }

        return null;
    }

    /// <summary>The first date a change can apply: today, or the list's start if later.</summary>
    public static DateOnly DefaultEffectiveFrom(DateOnly today, PriceList list)
    {
        ArgumentNullException.ThrowIfNull(list);
        return list.EffectiveFrom > today ? list.EffectiveFrom : today;
    }

    public static SkuSummary Summary(ProductSku sku)
    {
        ArgumentNullException.ThrowIfNull(sku);
        return new SkuSummary(sku.ProductSkuId, sku.SkuCode, sku.Product.ProductName, sku.Variant?.VariantName, sku.PackagingOption.PackagingName, sku.PackagingOption.SellingUnit.Symbol, sku.IsActive);
    }

    public static PriceListItemResponse Map(PriceListItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new PriceListItemResponse(item.PriceListItemId, item.SellingPrice, item.MinSellingQuantity, item.EffectiveFrom, item.EffectiveTo);
    }
}
