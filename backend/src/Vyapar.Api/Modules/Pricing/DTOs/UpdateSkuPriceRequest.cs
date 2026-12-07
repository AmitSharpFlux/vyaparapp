using System.ComponentModel.DataAnnotations;

namespace Vyapar.Api.Modules.Pricing.DTOs;

/// <summary>Sets a SKU's price in a price list from a date (today by default). Earlier prices stay in history.</summary>
public sealed class UpdateSkuPriceRequest
{
    public Guid ProductSkuId { get; init; }

    /// <summary>Price per selling unit, greater than zero, at most 2 decimal places.</summary>
    public decimal SellingPrice { get; init; }

    /// <summary>Optional minimum quantity (in selling units) for this price.</summary>
    public decimal? MinSellingQuantity { get; init; }

    /// <summary>Today (shop time zone) or later; a later date schedules the price.</summary>
    public DateOnly? EffectiveFrom { get; init; }

    /// <summary>Required when changing an existing price.</summary>
    [MaxLength(500)] public string? Reason { get; init; }
}

public sealed class RemoveSkuPriceRequest
{
    public DateOnly? EffectiveFrom { get; init; }
    [Required, MaxLength(500)] public string Reason { get; init; } = string.Empty;
}

public sealed class SkuPriceQuery
{
    /// <summary>SKU code, product or variant name (contains), or exact barcode.</summary>
    [MaxLength(100)] public string? Search { get; init; }

    /// <summary>Includes subcategories.</summary>
    public Guid? CategoryId { get; init; }

    public Guid? ProductId { get; init; }

    /// <summary><c>all</c> (default), <c>priced</c> or <c>unpriced</c>.</summary>
    [RegularExpression("^(all|priced|unpriced)$")] public string Prices { get; init; } = "all";

    /// <summary>Show prices as of this date (default today).</summary>
    public DateOnly? AsOf { get; init; }

    public bool IncludeInactiveSkus { get; init; }
    [Range(1, int.MaxValue)] public int Page { get; init; } = 1;
    [Range(1, 200)] public int PageSize { get; init; } = 50;
}

public sealed class PriceHistoryQuery
{
    public Guid? ProductSkuId { get; init; }
    public Guid? PriceListId { get; init; }
    [Range(1, int.MaxValue)] public int Page { get; init; } = 1;
    [Range(1, 200)] public int PageSize { get; init; } = 50;
}
