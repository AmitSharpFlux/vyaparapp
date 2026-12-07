using System.ComponentModel.DataAnnotations;

namespace Vyapar.Api.Modules.Pricing.DTOs;

public sealed class UpdatePriceListRequest
{
    [Required, MaxLength(100)] public string PriceListName { get; init; } = string.Empty;
    [Required, MaxLength(30)] public string PriceListCode { get; init; } = string.Empty;
    [MaxLength(500)] public string? Description { get; init; }
    [Required] public string PriceListType { get; init; } = "retail";

    /// <summary>Can change only while the list has no prices.</summary>
    [Required, MaxLength(3)] public string CurrencyCode { get; init; } = string.Empty;

    public DateOnly EffectiveFrom { get; init; }
    public DateOnly? EffectiveTo { get; init; }
}

public sealed class CopyPriceListRequest
{
    [Required, MaxLength(100)] public string PriceListName { get; init; } = string.Empty;
    [MaxLength(30)] public string? PriceListCode { get; init; }
    public string? PriceListType { get; init; }
    public DateOnly? EffectiveFrom { get; init; }
    public DateOnly? EffectiveTo { get; init; }

    /// <summary>Optional percentage applied to every copied price (e.g. -5 for 5 % lower).</summary>
    public decimal? AdjustmentPercent { get; init; }

    /// <summary>Rounds copied prices to this step (0.01, 0.05, 0.10, 0.50, 1, 5, 10).</summary>
    public decimal? RoundTo { get; init; }
}

public sealed class PriceListQuery
{
    [MaxLength(100)] public string? Search { get; init; }
    public bool? IsActive { get; init; }
    public string? PriceListType { get; init; }
}

public sealed record SetActivationRequest(bool IsActive);
