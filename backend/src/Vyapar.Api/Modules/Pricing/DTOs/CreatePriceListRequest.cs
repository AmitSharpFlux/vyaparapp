using System.ComponentModel.DataAnnotations;

namespace Vyapar.Api.Modules.Pricing.DTOs;

/// <summary>A price list in the active shop.</summary>
public sealed class CreatePriceListRequest
{
    [Required, MaxLength(100)] public string PriceListName { get; init; } = string.Empty;

    /// <summary>Optional; generated from the name when empty. Unique within the shop.</summary>
    [MaxLength(30)] public string? PriceListCode { get; init; }

    [MaxLength(500)] public string? Description { get; init; }

    /// <summary><c>retail</c>, <c>wholesale</c>, <c>distributor</c> or <c>special</c>.</summary>
    [Required] public string PriceListType { get; init; } = "retail";

    /// <summary>ISO 4217 code; defaults to the shop's currency.</summary>
    [MaxLength(3)] public string? CurrencyCode { get; init; }

    /// <summary>Defaults to today in the shop's time zone.</summary>
    public DateOnly? EffectiveFrom { get; init; }

    public DateOnly? EffectiveTo { get; init; }

    /// <summary>Rejected (409) if another active default list of the shop overlaps these dates.</summary>
    public bool IsDefault { get; init; }
}
