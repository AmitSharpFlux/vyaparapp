namespace Vyapar.Api.Configuration;

public sealed class ProductCatalogueOptions
{
    public const string SectionName = "ProductCatalogue";

    /// <summary>Prefix of generated product codes, e.g. PRD-000042.</summary>
    public string ProductCodePrefix { get; set; } = "PRD-";

    public int ProductCodeDigits { get; set; } = 6;

    /// <summary>Deepest allowed category level (1 = top level). Rice › Basmati Rice is level 2.</summary>
    public int MaxCategoryDepth { get; set; } = 5;

    public long MaxImageBytes { get; set; } = 2 * 1024 * 1024;

    /// <summary>Upper bound on predefined values per list attribute.</summary>
    public int MaxValuesPerAttribute { get; set; } = 200;

    /// <summary>Most SKUs created in one bulk request.</summary>
    public int MaxSkusPerBulkRequest { get; set; } = 100;

    /// <summary>Most SKUs returned when matching a product request ("rice").</summary>
    public int MaxSkuMatches { get; set; } = 50;
}
