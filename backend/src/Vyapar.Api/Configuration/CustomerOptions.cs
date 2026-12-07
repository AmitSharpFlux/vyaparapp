namespace Vyapar.Api.Configuration;

public sealed class CustomerOptions
{
    public const string SectionName = "Customers";

    /// <summary>Prefix of generated customer codes, e.g. CUS-000042.</summary>
    public string CodePrefix { get; set; } = "CUS-";

    public int CodeDigits { get; set; } = 6;
    public string DefaultCountry { get; set; } = "India";
    public int MaxDeliveryAddresses { get; set; } = 20;
    public int MaxImportRows { get; set; } = 5000;
    public long MaxImportFileBytes { get; set; } = 5 * 1024 * 1024;
    public int MaxExportRows { get; set; } = 50000;
}
