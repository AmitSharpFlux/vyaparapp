using Vyapar.Application.Gst;
using Vyapar.Domain.Entities.Gst;

namespace Vyapar.Infrastructure.IntegrationTests;

public sealed class GstCalculatorTests
{
    [Fact]
    public void ExclusiveIntrastateRateSplitsIntoCgstAndSgst()
    {
        var result = GstCalculator.Calculate(Guid.NewGuid(), 2m, 50m, 18m, "exclusive", true, false, "1234", "Maharashtra");

        Assert.Equal(100m, result.TaxableAmount);
        Assert.Equal(9m, result.CgstAmount);
        Assert.Equal(9m, result.SgstAmount);
        Assert.Equal(0m, result.IgstAmount);
        Assert.Equal(18m, result.TotalTaxAmount);
        Assert.Equal(118m, result.FinalLineAmount);
        Assert.Equal("1234", result.Snapshot.HsnSacCode);
    }

    [Fact]
    public void ExclusiveInterstateRateUsesIgst()
    {
        var result = GstCalculator.Calculate(Guid.NewGuid(), 1m, 100m, 18m, "exclusive", false, false, null, "Karnataka");

        Assert.Equal(0m, result.CgstAmount);
        Assert.Equal(0m, result.SgstAmount);
        Assert.Equal(18m, result.IgstAmount);
        Assert.Equal(118m, result.FinalLineAmount);
    }

    [Fact]
    public void InclusivePriceExtractsTaxWithoutChangingTheLineTotal()
    {
        var result = GstCalculator.Calculate(Guid.NewGuid(), 1m, 118m, 18m, "inclusive", true, false, null, "Maharashtra");

        Assert.Equal(100m, result.TaxableAmount);
        Assert.Equal(9m, result.CgstAmount);
        Assert.Equal(9m, result.SgstAmount);
        Assert.Equal(18m, result.TotalTaxAmount);
        Assert.Equal(118m, result.FinalLineAmount);
    }

    [Fact]
    public void MultipleRatesAndExemptItemsCanBeSummed()
    {
        var reduced = GstCalculator.Calculate(Guid.NewGuid(), 1m, 100m, 5m, "exclusive", true, false, null, "Delhi");
        var standard = GstCalculator.Calculate(Guid.NewGuid(), 1m, 100m, 18m, "exclusive", true, false, null, "Delhi");
        var exempt = GstCalculator.Calculate(Guid.NewGuid(), 2m, 25m, 0m, "exclusive", true, true, null, "Delhi");

        Assert.Equal(5m, reduced.TotalTaxAmount);
        Assert.Equal(18m, standard.TotalTaxAmount);
        Assert.Equal(0m, exempt.TotalTaxAmount);
        Assert.True(exempt.Snapshot.IsTaxExempt);
        Assert.Equal(273m, reduced.FinalLineAmount + standard.FinalLineAmount + exempt.FinalLineAmount);
    }

    [Fact]
    public void RoundsMoneyAwayFromZeroAndKeepsComponentsReconciled()
    {
        var result = GstCalculator.Calculate(Guid.NewGuid(), 1m, 0.10m, 5m, "exclusive", true, false, null, "Delhi");

        Assert.Equal(0.01m, result.TotalTaxAmount);
        Assert.Equal(result.TotalTaxAmount, result.CgstAmount + result.SgstAmount);
        Assert.Equal(0.11m, result.FinalLineAmount);
    }

    [Fact]
    public void EffectiveRateDateUsesInclusiveStartAndEnd()
    {
        var rate = new GstTaxRate
        {
            ShopId = Guid.NewGuid(),
            RateCode = "GST18",
            RateName = "Standard",
            RatePercentage = 18m,
            EffectiveFrom = new DateOnly(2026, 1, 1),
            EffectiveTo = new DateOnly(2026, 12, 31),
        };

        Assert.False(rate.IsEffectiveOn(new DateOnly(2025, 12, 31)));
        Assert.True(rate.IsEffectiveOn(new DateOnly(2026, 1, 1)));
        Assert.True(rate.IsEffectiveOn(new DateOnly(2026, 12, 31)));
        Assert.False(rate.IsEffectiveOn(new DateOnly(2027, 1, 1)));
    }

    [Fact]
    public void EffectiveDateSelectsCorrectVersionOfConfiguredRateCode()
    {
        var oldRate = Rate("GST18", 18m, new DateOnly(2026, 1, 1), new DateOnly(2026, 6, 30));
        var newRate = Rate("GST18", 12m, new DateOnly(2026, 7, 1), null);

        Assert.Same(oldRate, GstTaxRateSelector.SelectApplicableRate([oldRate, newRate], "GST18", new DateOnly(2026, 6, 30)));
        Assert.Same(newRate, GstTaxRateSelector.SelectApplicableRate([oldRate, newRate], "GST18", new DateOnly(2026, 7, 1)));
        Assert.Null(GstTaxRateSelector.SelectApplicableRate([oldRate, newRate], "GST18", new DateOnly(2025, 12, 31)));
    }

    private static GstTaxRate Rate(string code, decimal percentage, DateOnly from, DateOnly? to) => new()
    {
        ShopId = Guid.NewGuid(),
        RateCode = code,
        RateName = code,
        RatePercentage = percentage,
        EffectiveFrom = from,
        EffectiveTo = to,
    };
}
