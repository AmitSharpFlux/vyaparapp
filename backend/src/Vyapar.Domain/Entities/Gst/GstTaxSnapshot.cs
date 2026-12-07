namespace Vyapar.Domain.Entities.Gst;

/// <summary>Immutable tax values suitable for copying onto a future order or invoice line.</summary>
public sealed record GstTaxSnapshot(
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
    string PriceMode,
    string PlaceOfSupply,
    Guid? GstTaxRateId,
    string? RateCode);
