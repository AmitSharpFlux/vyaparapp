using System.ComponentModel.DataAnnotations;

namespace Vyapar.Api.Modules.Gst.DTOs;

public sealed class GstTaxRateRequest
{
    [Required, RegularExpression("^[A-Za-z0-9_-]{1,30}$")]
    public string RateCode { get; init; } = string.Empty;

    [Required, MaxLength(100)]
    public string RateName { get; init; } = string.Empty;

    [Range(typeof(decimal), "0", "100")]
    public decimal RatePercentage { get; init; }

    public DateOnly EffectiveFrom { get; init; }
    public DateOnly? EffectiveTo { get; init; }
}

public sealed class UpdateGstTaxRateRequest
{
    [Required, RegularExpression("^[A-Za-z0-9_-]{1,30}$")]
    public string RateCode { get; init; } = string.Empty;

    [Required, MaxLength(100)]
    public string RateName { get; init; } = string.Empty;

    [Range(typeof(decimal), "0", "100")]
    public decimal RatePercentage { get; init; }

    public DateOnly EffectiveFrom { get; init; }
    public DateOnly? EffectiveTo { get; init; }
}

public sealed class ProductTaxConfigurationRequest
{
    public Guid? ProductSkuId { get; init; }
    public Guid? GstTaxRateId { get; init; }
    public bool IsTaxExempt { get; init; }

    [RegularExpression("^[0-9]{4,8}$", ErrorMessage = "Use a 4-8 digit HSN/SAC code.")]
    public string? HsnSacCode { get; init; }
}

public sealed class GstCalculationRequest
{
    [Required, MaxLength(100)]
    public string PlaceOfSupplyState { get; init; } = string.Empty;

    public DateOnly? AsOfDate { get; init; }

    [Required, MinLength(1), MaxLength(200)]
    public IReadOnlyList<GstCalculationLineRequest> Lines { get; init; } = [];
}

public sealed class GstCalculationLineRequest
{
    public Guid ProductSkuId { get; init; }

    [Range(typeof(decimal), "0.0001", "999999999999")]
    public decimal Quantity { get; init; }

    [Range(typeof(decimal), "0", "999999999999")]
    public decimal UnitPrice { get; init; }
}
