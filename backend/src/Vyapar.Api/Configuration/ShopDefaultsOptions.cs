namespace Vyapar.Api.Configuration;

/// <summary>
/// Initial values applied to a newly registered shop and its settings. Every value is editable per shop
/// afterwards through shop settings; these only seed new records.
/// </summary>
public sealed class ShopDefaultsOptions
{
    public const string SectionName = "ShopDefaults";

    public string Country { get; set; } = "India";
    public string DefaultLanguage { get; set; } = "en";
    public string TimeZone { get; set; } = "Asia/Kolkata";
    public string DateFormat { get; set; } = "dd/MM/yyyy";
    public string CurrencyCode { get; set; } = "INR";
    public string InvoicePrefix { get; set; } = "INV-";
    public long MaxLogoBytes { get; set; } = 2 * 1024 * 1024;
}
