using Vyapar.Api.Modules.Products;
using Vyapar.Domain.Entities.Products;

namespace Vyapar.Infrastructure.IntegrationTests;

/// <summary>Unit conversion graph, quantity rules and selection tokens, without a database.</summary>
public sealed class ProductSkuRuleTests
{
    private static readonly MeasurementUnit Kg = Unit("kg", UnitCategories.Weight, true);
    private static readonly MeasurementUnit Gram = Unit("g", UnitCategories.Weight, false);
    private static readonly MeasurementUnit Quintal = Unit("q", UnitCategories.Weight, true);
    private static readonly MeasurementUnit Litre = Unit("l", UnitCategories.Volume, true);
    private static readonly MeasurementUnit Pcs = Unit("pcs", UnitCategories.Count, false);
    private static readonly MeasurementUnit Third = Unit("third", UnitCategories.Count, true);
    private static readonly MeasurementUnit Bag = Unit("bag", UnitCategories.Count, false);

    private static UnitConversionGraph Graph() => new(
        [Kg, Gram, Quintal, Litre, Pcs, Third, Bag],
        [Conversion(Kg, Gram, 1000), Conversion(Quintal, Kg, 100), Conversion(Pcs, Third, 3)]);

    [Fact]
    public void ConversionsChainAndInvertWithinACategory()
    {
        var graph = Graph();
        Assert.Equal(100000m, graph.Factor(Quintal.MeasurementUnitId, Gram.MeasurementUnitId));
        Assert.Equal(0.00001m, graph.Factor(Gram.MeasurementUnitId, Quintal.MeasurementUnitId));
        Assert.Equal(1m, graph.Factor(Kg.MeasurementUnitId, Kg.MeasurementUnitId));
        Assert.Equal(0.3333333333m, graph.Factor(Third.MeasurementUnitId, Pcs.MeasurementUnitId)); // rounded to 10 places
        Assert.Null(graph.Factor(Kg.MeasurementUnitId, Litre.MeasurementUnitId)); // different categories
        Assert.Null(graph.Factor(Bag.MeasurementUnitId, Pcs.MeasurementUnitId));  // same category, no conversion defined
        Assert.Null(graph.Factor(Kg.MeasurementUnitId, Guid.NewGuid()));
    }

    [Theory]
    [InlineData("loose", 2.75, true)]
    [InlineData("loose", 2.3, false)]  // not a multiple of the 0.25 step
    [InlineData("loose", 0.25, false)] // below the minimum of 0.5
    [InlineData("loose", 2.12345, false)]
    [InlineData("fixed", 3, true)]
    [InlineData("fixed", 1.5, false)]  // whole packs only
    [InlineData("fixed", 21, false)]   // above the maximum
    [InlineData("fixed", 0, false)]
    public void QuantitiesFollowPackagingRules(string type, double quantity, bool valid)
    {
        var option = type == "loose"
            ? new ProductPackagingOption { PackagingType = PackagingTypes.Loose, PackagingName = "Loose (kg)", SellingUnit = Kg, QuantityStep = 0.25m, BaseQuantity = 1 }
            : new ProductPackagingOption { PackagingType = PackagingTypes.Fixed, PackagingName = "25 kg bag", SellingUnit = Bag, PackQuantity = 25, PackUnit = Kg, BaseQuantity = 25 };
        var sku = new ProductSku { SkuCode = "X", PackagingOption = option, MinOrderQuantity = type == "loose" ? 0.5m : 1, MaxOrderQuantity = type == "loose" ? null : 20 };
        Assert.Equal(valid, ProductPackagingService.QuantityErrors(sku, (decimal)quantity).Count == 0);
    }

    [Fact]
    public void LooseUnitsWithoutDecimalsNeedWholeQuantities()
    {
        var option = new ProductPackagingOption { PackagingType = PackagingTypes.Loose, PackagingName = "Loose (pcs)", SellingUnit = Pcs, QuantityStep = 1, BaseQuantity = 1 };
        var sku = new ProductSku { SkuCode = "X", PackagingOption = option, MinOrderQuantity = 1 };
        Assert.Empty(ProductPackagingService.QuantityErrors(sku, 6));
        Assert.Contains(ProductPackagingService.QuantityErrors(sku, 6.5m), e => e.Contains("whole numbers", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Basmati 5kg", new[] { "basmati", "5", "kg" })]
    [InlineData("  RICE  rice 25KG bag ", new[] { "rice", "25", "kg", "bag" })]
    [InlineData("500g", new[] { "500", "g" })]
    public void SelectionTokensSplitNumbersFromUnits(string text, string[] expected) =>
        Assert.Equal(expected, ProductSelectionService.Tokens(text));

    private static MeasurementUnit Unit(string code, string category, bool allowsDecimal) =>
        new() { UnitCode = code, UnitName = code, Symbol = code, UnitCategory = category, AllowsDecimal = allowsDecimal };

    private static UnitConversion Conversion(MeasurementUnit from, MeasurementUnit to, decimal factor) =>
        new() { FromUnitId = from.MeasurementUnitId, ToUnitId = to.MeasurementUnitId, UnitCategory = from.UnitCategory, Factor = factor };
}
