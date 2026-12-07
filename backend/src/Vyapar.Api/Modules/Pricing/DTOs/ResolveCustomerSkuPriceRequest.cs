using System.ComponentModel.DataAnnotations;

namespace Vyapar.Api.Modules.Pricing.DTOs;

public sealed class PricingLineRequest
{
    public Guid ProductSkuId { get; init; }

    /// <summary>Quantity in the SKU's selling units (default 1); quantity-based rules use it.</summary>
    public decimal? Quantity { get; init; }
}

/// <summary>A one-time price for this transaction. Needs <c>pricing.override</c>; never stored as a rule or price.</summary>
public sealed class PriceOverrideRequest
{
    public decimal Price { get; init; }
    [Required, MaxLength(500)] public string Reason { get; init; } = string.Empty;
}

/// <summary>Resolve final prices for lines of a future order or bill, in the active shop.</summary>
public sealed class ResolveCustomerSkuPriceRequest
{
    /// <summary>Optional customer; without one, only price lists apply.</summary>
    public Guid? CustomerId { get; init; }

    public IReadOnlyList<PricingLineRequest> Lines { get; init; } = [];

    /// <summary>Default today in the shop's time zone.</summary>
    public DateOnly? PricingDate { get; init; }

    /// <summary>Use this list instead of the customer's assigned and the shop's default list.</summary>
    public Guid? PriceListId { get; init; }

    /// <summary>Only with a single line.</summary>
    public PriceOverrideRequest? Override { get; init; }
}
