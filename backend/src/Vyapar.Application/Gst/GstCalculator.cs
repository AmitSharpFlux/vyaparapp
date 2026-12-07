using Vyapar.Domain.Entities.Gst;

namespace Vyapar.Application.Gst;

public sealed record GstLineCalculation(
    decimal TaxableAmount,
    decimal CgstAmount,
    decimal SgstAmount,
    decimal IgstAmount,
    decimal TotalTaxAmount,
    decimal FinalLineAmount,
    GstTaxSnapshot Snapshot);

/// <summary>Pure GST arithmetic shared by previews and future transaction workflows.</summary>
public static class GstCalculator
{
    public static GstLineCalculation Calculate(
        Guid productSkuId,
        decimal quantity,
        decimal unitPrice,
        decimal gstRate,
        string priceMode,
        bool intraState,
        bool isTaxExempt,
        string? hsnSacCode,
        string placeOfSupply,
        Guid? gstTaxRateId = null,
        string? rateCode = null)
    {
        if (quantity <= 0 || decimal.Round(quantity, 4) != quantity)
            throw new ArgumentOutOfRangeException(nameof(quantity), "Quantity must be positive with at most 4 decimals.");
        if (unitPrice < 0 || decimal.Round(unitPrice, 2) != unitPrice)
            throw new ArgumentOutOfRangeException(nameof(unitPrice), "Unit price must be non-negative with at most 2 decimals.");
        if (gstRate is < 0 or > 100 || decimal.Round(gstRate, 2) != gstRate)
            throw new ArgumentOutOfRangeException(nameof(gstRate), "GST rate must be between 0 and 100 with at most 2 decimals.");
        if (priceMode is not ("inclusive" or "exclusive"))
            throw new ArgumentException("Price mode must be inclusive or exclusive.", nameof(priceMode));

        var lineAmount = Round(unitPrice * quantity);
        var rate = isTaxExempt ? 0m : gstRate;
        decimal taxable;
        decimal totalTax;
        if (isTaxExempt || rate == 0)
        {
            taxable = lineAmount;
            totalTax = 0m;
        }
        else if (priceMode == "inclusive")
        {
            taxable = Round(lineAmount / (1m + rate / 100m));
            totalTax = lineAmount - taxable;
        }
        else
        {
            taxable = lineAmount;
            totalTax = Round(taxable * rate / 100m);
        }

        var cgst = 0m;
        var sgst = 0m;
        var igst = 0m;
        if (intraState && totalTax != 0)
        {
            cgst = Round(taxable * (rate / 2m) / 100m);
            sgst = totalTax - cgst;
        }
        else if (totalTax != 0)
        {
            igst = totalTax;
        }

        var finalAmount = priceMode == "inclusive" ? lineAmount : lineAmount + totalTax;
        var snapshot = new GstTaxSnapshot(
            productSkuId, quantity, unitPrice, taxable, rate, cgst, sgst, igst,
            totalTax, finalAmount, isTaxExempt, hsnSacCode, priceMode, placeOfSupply, gstTaxRateId, rateCode);
        return new GstLineCalculation(taxable, cgst, sgst, igst, totalTax, finalAmount, snapshot);
    }

    private static decimal Round(decimal amount) => decimal.Round(amount, 2, MidpointRounding.AwayFromZero);
}
