using System.Text.Json;
using Vyapar.Api.Modules.Pricing;
using Vyapar.Domain.Entities.Pricing;

namespace Vyapar.Infrastructure.IntegrationTests;

/// <summary>The pricing decision procedure in isolation: priority, quantities, conflicts, discounts, overrides.</summary>
public sealed class PricingEngineTests
{
    private static readonly DateOnly Day = new(2026, 12, 7);
    private static readonly ListPrice Retail = List(PricingSourceCodes.ShopDefaultPriceList, "RETAIL", 120m);
    private static readonly ListPrice Wholesale = List(PricingSourceCodes.CustomerPriceList, "WHOLESALE", 110m);

    [Fact]
    public void HigherPriorityLevelsWin()
    {
        var customer = CustomerRule(115m);
        var type = TypeRule(CustomerTypeRuleTypes.FixedPrice, 105m);
        Assert.Equal((115m, PricingSourceCodes.CustomerSpecific), Price(Inputs(1, [customer], [type], Wholesale, Retail)));
        Assert.Equal((105m, PricingSourceCodes.CustomerType), Price(Inputs(1, [], [type], Wholesale, Retail)));
        Assert.Equal((110m, PricingSourceCodes.CustomerPriceList), Price(Inputs(1, [], [], Wholesale, Retail)));
        Assert.Equal((120m, PricingSourceCodes.ShopDefaultPriceList), Price(Inputs(1, [], [], null, Retail)));

        var none = PricingRuleEvaluator.Evaluate(Inputs(1, [], [], null, null));
        Assert.Equal("no_price_list", none.Status);
        Assert.Null(none.SellingPrice);
    }

    [Fact]
    public void QuantityRangesSelectTheRuleAndFallThroughOutsideThem()
    {
        var small = CustomerRule(115m, max: 9);
        var bulk = CustomerRule(110m, min: 10);
        Assert.Equal(115m, Price(Inputs(9, [small, bulk], [], null, Retail)).Price);
        Assert.Equal(110m, Price(Inputs(10, [small, bulk], [], null, Retail)).Price);
        Assert.Equal((120m, PricingSourceCodes.ShopDefaultPriceList), Price(Inputs(10, [small], [], null, Retail))); // outside the only rule

        // A list price with a minimum quantity is skipped below it; without a quantity, only unconditional rules apply.
        var assignedWithMinimum = Wholesale with { MinQuantity = 10 };
        Assert.Equal((120m, PricingSourceCodes.ShopDefaultPriceList), Price(Inputs(5, [], [], assignedWithMinimum, Retail)));
        Assert.Equal(120m, Price(Inputs(null, [bulk], [], null, Retail)).Price);
    }

    [Fact]
    public void RulesAtTheSameLevelConflictInsteadOfPickingOne()
    {
        var conflict = PricingRuleEvaluator.Evaluate(Inputs(5, [CustomerRule(115m), CustomerRule(112m, min: 2)], [], null, Retail));
        Assert.Equal(PriceDecisionStatuses.Conflict, conflict.Status);
        Assert.Null(conflict.SellingPrice);
        Assert.Equal(2, conflict.Conflicts.Count);
        Assert.Equal(120m, conflict.StandardPrice!.Price); // the standard price is still reported

        var samePriority = PricingRuleEvaluator.Evaluate(Inputs(1, [], [TypeRule(CustomerTypeRuleTypes.FixedPrice, 105m), TypeRule(CustomerTypeRuleTypes.FixedPrice, 104m)], null, Retail));
        Assert.Equal(PriceDecisionStatuses.Conflict, samePriority.Status);

        // An explicit priority resolves overlapping customer-type rules.
        var ranked = Inputs(1, [], [TypeRule(CustomerTypeRuleTypes.FixedPrice, 105m, priority: 100), TypeRule(CustomerTypeRuleTypes.FixedPrice, 104m, priority: 10)], null, Retail);
        Assert.Equal(104m, Price(ranked).Price);
    }

    [Fact]
    public void DiscountsApplyToTheBasePriceAndNeverGoToZero()
    {
        Assert.Equal(108m, Price(Inputs(1, [], [TypeRule(CustomerTypeRuleTypes.PercentageDiscount, 10m)], null, Retail)).Price);
        Assert.Equal(99m, Price(Inputs(1, [], [TypeRule(CustomerTypeRuleTypes.PercentageDiscount, 10m)], Wholesale, Retail)).Price); // base = assigned list
        Assert.Equal(115m, Price(Inputs(1, [], [TypeRule(CustomerTypeRuleTypes.AmountDiscount, 5m)], null, Retail)).Price);
        Assert.Equal(113.17m, Price(Inputs(1, [], [TypeRule(CustomerTypeRuleTypes.PercentageDiscount, 5.69m)], null, Retail)).Price); // 113.172 rounded

        var tooMuch = PricingRuleEvaluator.Evaluate(Inputs(1, [], [TypeRule(CustomerTypeRuleTypes.AmountDiscount, 120m)], null, Retail));
        Assert.Equal(PriceDecisionStatuses.InvalidRule, tooMuch.Status);
        Assert.Null(tooMuch.SellingPrice);

        var noBase = PricingRuleEvaluator.Evaluate(Inputs(1, [], [TypeRule(CustomerTypeRuleTypes.PercentageDiscount, 10m)], null, null));
        Assert.Equal("no_price_list", noBase.Status);
        Assert.Null(noBase.SellingPrice);
    }

    [Fact]
    public void OverridesReplaceOnlyTheReturnedPriceAndKeepAnAudit()
    {
        var rule = CustomerRule(115m);
        var over = new PricingOverrideInput(99m, "Damaged pack", Guid.NewGuid(), DateTimeOffset.UnixEpoch);
        var result = PricingRuleEvaluator.Evaluate(Inputs(1, [rule], [], null, Retail, over));
        Assert.Equal((99m, PricingSourceCodes.TransactionOverride), (result.SellingPrice, result.PricingSource));
        Assert.Equal(115m, result.Override!.OriginalPrice);
        Assert.Equal("Damaged pack", result.Override.Reason);
        Assert.Equal(115m, rule.SellingPrice); // the stored rule is untouched

        var noPrice = PricingRuleEvaluator.Evaluate(Inputs(1, [], [], null, null, over));
        Assert.Equal(PricingSourceCodes.TransactionOverride, noPrice.PricingSource);
        Assert.Null(noPrice.Override!.OriginalPrice);
    }

    [Fact]
    public void DecisionsAreDeterministic()
    {
        var inputs = Inputs(3, [CustomerRule(115m, max: 9), CustomerRule(110m, min: 10)], [TypeRule(CustomerTypeRuleTypes.PercentageDiscount, 10m)], Wholesale, Retail);
        var first = JsonSerializer.Serialize(PricingRuleEvaluator.Evaluate(inputs));
        Assert.All(Enumerable.Range(0, 5), _ => Assert.Equal(first, JsonSerializer.Serialize(PricingRuleEvaluator.Evaluate(inputs))));
    }

    private static (decimal? Price, string? Source) Price(PricingInputs inputs)
    {
        var d = PricingRuleEvaluator.Evaluate(inputs);
        return (d.SellingPrice, d.PricingSource);
    }

    private static PricingInputs Inputs(decimal? quantity, IReadOnlyList<CustomerSkuPrice> customer, IReadOnlyList<CustomerTypeSkuPrice> type, ListPrice? assigned, ListPrice? baseList, PricingOverrideInput? over = null) =>
        new(quantity, "INR", customer, type, assigned, [], baseList, baseList is null ? "no_price_list" : "missing_price", "No price.", over);

    private static ListPrice List(string source, string code, decimal price) =>
        new(source, Guid.NewGuid(), code, code, Guid.NewGuid(), price, "INR", null, Day, null);

    private static CustomerSkuPrice CustomerRule(decimal price, decimal? min = null, decimal? max = null) =>
        new() { SellingPrice = price, CurrencyCode = "INR", MinQuantity = min, MaxQuantity = max, EffectiveFrom = Day, Reason = "Loyal customer" };

    private static CustomerTypeSkuPrice TypeRule(string type, decimal value, int priority = 100) => new()
    {
        RuleType = type,
        FixedPrice = type == CustomerTypeRuleTypes.FixedPrice ? value : null,
        DiscountPercent = type == CustomerTypeRuleTypes.PercentageDiscount ? value : null,
        DiscountAmount = type == CustomerTypeRuleTypes.AmountDiscount ? value : null,
        CurrencyCode = "INR",
        Priority = priority,
        EffectiveFrom = Day,
        Description = "Type rule",
    };
}
