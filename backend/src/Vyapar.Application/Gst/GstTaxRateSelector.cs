using Vyapar.Domain.Entities.Gst;

namespace Vyapar.Application.Gst;

public static class GstTaxRateSelector
{
    public static GstTaxRate? SelectApplicableRate(
        IEnumerable<GstTaxRate> rates,
        string? rateCode,
        DateOnly date)
    {
        if (rateCode is null) return null;
        return rates.SingleOrDefault(rate => rate.RateCode == rateCode && rate.IsEffectiveOn(date));
    }
}
