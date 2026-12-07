using Vyapar.Api.Modules.Products;
using Vyapar.Domain.Entities.Products;

namespace Vyapar.Infrastructure.IntegrationTests;

/// <summary>Category tree and code rules, without a database.</summary>
public sealed class ProductCatalogueRuleTests
{
    private static readonly Guid Rice = Guid.NewGuid();
    private static readonly Guid Basmati = Guid.NewGuid();
    private static readonly Guid Aged = Guid.NewGuid();
    private static readonly Guid Kolam = Guid.NewGuid();
    private static readonly Guid Wheat = Guid.NewGuid();

    private static ProductCategoryIndex Index() => new(
    [
        Category(Rice, null, "Rice", 1),
        Category(Basmati, Rice, "Basmati Rice", 2),
        Category(Kolam, Rice, "Kolam Rice", 1),
        Category(Aged, Basmati, "1121 Aged", 0),
        Category(Wheat, null, "Wheat", 2),
    ]);

    [Fact]
    public void IndexGivesLevelsPathsSubtreesAndHeights()
    {
        var index = Index();
        Assert.Equal(1, index.Level(Rice));
        Assert.Equal(3, index.Level(Aged));
        Assert.Equal(["Rice", "Basmati Rice", "1121 Aged"], index.Path(Aged));
        Assert.Equal([Rice, Wheat], index.Children(null).Select(x => x.ProductCategoryId));
        Assert.Equal([Kolam, Basmati], index.Children(Rice).Select(x => x.ProductCategoryId)); // display order
        Assert.Equal(new[] { Rice, Basmati, Kolam, Aged }.Order(), index.SubtreeIds(Rice).Order());
        Assert.Equal([Wheat], index.SubtreeIds(Wheat));
        Assert.Equal(3, index.Height(Rice));
        Assert.Equal(1, index.Height(Aged));
        Assert.Null(index.Find(Guid.NewGuid()));
    }

    [Theory]
    [InlineData("Basmati Rice", "BASMATI-RICE")]
    [InlineData("  Toor   Dal (1kg) ", "TOOR-DAL-1KG")]
    [InlineData("चावल", "CAT")]
    [InlineData("A very long category name that keeps going", "A-VERY-LONG-CATEGORY-NAME-THAT")]
    public void CodesDeriveFromNames(string name, string expected) => Assert.Equal(expected, CatalogueText.CodeFromName(name, "CAT"));

    [Fact]
    public void GeneratedCodesAvoidTakenOnes()
    {
        string[] taken = ["RICE", "RICE-2"];
        Assert.Equal("RICE-3", CatalogueText.Unique("RICE", taken.Contains));
        Assert.Equal("WHEAT", CatalogueText.Unique("WHEAT", taken.Contains));
        Assert.Equal("basmati rice", CatalogueText.NormalizeName("  Basmati \t RICE "));
    }

    private static ProductCategory Category(Guid id, Guid? parent, string name, int order) => new()
    {
        ProductCategoryId = id,
        ParentCategoryId = parent,
        CategoryName = name,
        NormalizedName = CatalogueText.NormalizeName(name),
        CategoryCode = CatalogueText.CodeFromName(name, "CAT"),
        DisplayOrder = order,
    };
}
