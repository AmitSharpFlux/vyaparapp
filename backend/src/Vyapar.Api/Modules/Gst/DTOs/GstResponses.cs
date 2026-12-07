using Vyapar.Domain.Entities.Gst;

namespace Vyapar.Api.Modules.Gst.DTOs;

public sealed record GstTaxRateResponse(
    Guid GstTaxRateId,
    Guid ShopId,
    string RateCode,
    string RateName,
    decimal RatePercentage,
    DateOnly EffectiveFrom,
    DateOnly? EffectiveTo,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt)
{
    public static GstTaxRateResponse From(GstTaxRate rate) => new(
        rate.GstTaxRateId, rate.ShopId, rate.RateCode, rate.RateName, rate.RatePercentage,
        rate.EffectiveFrom, rate.EffectiveTo, rate.CreatedAt, rate.UpdatedAt);
}

public sealed record ProductTaxConfigurationResponse(
    Guid ProductTaxConfigurationId,
    Guid ShopId,
    Guid ProductId,
    Guid? ProductSkuId,
    Guid? GstTaxRateId,
    string? RateCode,
    string? RateName,
    decimal? RatePercentage,
    bool IsTaxExempt,
    string? HsnSacCode,
    DateTimeOffset UpdatedAt)
{
    public static ProductTaxConfigurationResponse From(ProductTaxConfiguration configuration, GstTaxRate? applicableRate = null) => new(
        configuration.ProductTaxConfigurationId,
        configuration.ShopId,
        configuration.ProductId,
        configuration.ProductSkuId,
        (applicableRate ?? configuration.GstTaxRate)?.GstTaxRateId,
        (applicableRate ?? configuration.GstTaxRate)?.RateCode,
        (applicableRate ?? configuration.GstTaxRate)?.RateName,
        (applicableRate ?? configuration.GstTaxRate)?.RatePercentage,
        configuration.IsTaxExempt,
        configuration.HsnSacCode,
        configuration.UpdatedAt);
}

public sealed record GstCalculationLineResponse(
    Guid ProductSkuId,
    decimal Quantity,
    decimal UnitPrice,
    decimal TaxableAmount,
    decimal GstRate,
    decimal CgstAmount,
    decimal SgstAmount,
    decimal IgstAmount,
    decimal TotalTaxAmount,
    decimal FinalLineAmount,
    bool IsTaxExempt,
    string? HsnSacCode,
    GstTaxSnapshot TaxSnapshot);

public sealed record GstCalculationSummary(
    decimal TotalTaxableAmount,
    decimal TotalCgst,
    decimal TotalSgst,
    decimal TotalIgst,
    decimal TotalTax,
    decimal GrandTotal);

public sealed record GstCalculationResponse(
    Guid ShopId,
    DateOnly AsOfDate,
    string PriceMode,
    string PlaceOfSupplyState,
    IReadOnlyList<GstCalculationLineResponse> Lines,
    GstCalculationSummary Summary);
