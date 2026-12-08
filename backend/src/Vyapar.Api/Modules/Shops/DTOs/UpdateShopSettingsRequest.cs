using System.ComponentModel.DataAnnotations;

namespace Vyapar.Api.Modules.Shops.DTOs;

/// <summary>Replaces all settings of a shop. Every section is required.</summary>
public sealed class UpdateShopSettingsRequest
{
    [Required] public GeneralSettingsDto General { get; init; } = null!;
    [Required] public BillingSettingsDto Billing { get; init; } = null!;
    [Required] public TaxSettingsDto Tax { get; init; } = null!;
    [Required] public OrderSettingsDto Orders { get; init; } = null!;
    [Required] public InventorySettingsDto Inventory { get; init; } = null!;
}

public sealed class GeneralSettingsDto
{
    /// <summary>Name shown in the app and on documents. Falls back to the shop name when empty.</summary>
    [MaxLength(200)] public string? DisplayName { get; init; }
    [Required, MaxLength(10)] public string DefaultLanguage { get; init; } = string.Empty;
    [Required, MaxLength(100)] public string TimeZone { get; init; } = string.Empty;
    [Required, MaxLength(30)] public string DateFormat { get; init; } = string.Empty;
    [Required, MaxLength(10)] public string CurrencyCode { get; init; } = string.Empty;
}

public sealed class BillingSettingsDto
{
    // Invoice numbering (prefix, sequence, financial-year suffix) is managed by /api/v1/invoice-numbering.
    [MaxLength(500)] public string? InvoiceFooterText { get; init; }
    [MaxLength(2000)] public string? InvoiceTermsText { get; init; }
    [MaxLength(1000)] public string? InvoicePaymentInstructions { get; init; }
    public bool ShowLogoOnInvoice { get; init; } = true;

    /// <summary>Days until payment is due. 0 means due on receipt.</summary>
    [Range(0, 365)] public int DefaultPaymentTermsDays { get; init; }
}

public sealed class TaxSettingsDto
{
    public bool GstEnabled { get; init; }
    [Required, MaxLength(20)] public string GstCalculationMode { get; init; } = string.Empty;

    /// <summary>The shop's GSTIN (stored on the shop profile). Required when GST is enabled.</summary>
    [MaxLength(15)] public string? BusinessGstin { get; init; }
}

public sealed class OrderSettingsDto
{
    [Required, MaxLength(30)] public string PriceLockMode { get; init; } = string.Empty;
    [Required, MaxLength(20), RegularExpression("^[A-Za-z0-9/_-]+$")]
    public string OrderNumberPrefix { get; init; } = "ORD-";
    public bool RequireOwnerConfirmation { get; init; } = true;
    public bool AllowPartialFulfillment { get; init; } = true;
}

public sealed class InventorySettingsDto
{
    public bool InventoryEnabled { get; init; }
    public bool AllowNegativeStock { get; init; }
}
