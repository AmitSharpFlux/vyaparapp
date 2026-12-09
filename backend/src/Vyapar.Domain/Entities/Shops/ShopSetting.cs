using System.Text.Json;
using Vyapar.Domain.Entities.Tenants;

namespace Vyapar.Domain.Entities.Shops;

public sealed class ShopSetting : ITenantOwnedEntity
{
    public Guid ShopSettingId { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid ShopId { get; set; }

    // General
    public string? DisplayName { get; set; }
    public string? DefaultLanguage { get; set; }
    public JsonDocument SupportedLanguages { get; set; } = JsonDocument.Parse("[]");
    public string? TimeZone { get; set; }
    public string? DateFormat { get; set; }
    public string? CurrencyCode { get; set; }

    // Billing (invoice numbering lives in invoice_number_settings)
    public string? InvoiceFooterText { get; set; }

    /// <summary>Terms and conditions printed on invoices.</summary>
    public string? InvoiceTermsText { get; set; }

    /// <summary>How customers can pay (bank account, IFSC, UPI ID), printed on invoices.</summary>
    public string? InvoicePaymentInstructions { get; set; }
    public bool ShowLogoOnInvoice { get; set; } = true;
    public int DefaultPaymentTermsDays { get; set; }

    // Tax (the business GSTIN itself is stored on shops.gst_number)
    public bool GstEnabled { get; set; }

    /// <summary>Default GST calculation mode: <c>inclusive</c> or <c>exclusive</c>.</summary>
    public string? DefaultTaxMode { get; set; }

    // Orders
    public string OrderPriceLockMode { get; set; } = ShopReferenceData.PriceLockAtConfirmation;
    public string OrderNumberPrefix { get; set; } = "ORD-";
    public bool RequireOrderConfirmation { get; set; } = true;
    public bool AllowPartialFulfillment { get; set; } = true;

    // Inventory
    public bool InventoryEnabled { get; set; }
    public bool AllowNegativeStock { get; set; }
    public bool LowStockAlertsEnabled { get; set; } = true;

    /// <summary>Reserve stock for confirmed orders (released on fulfillment or cancellation).</summary>
    public bool ReserveStockOnConfirmation { get; set; } = true;

    /// <summary>Stock decreases and write-offs entered as adjustments wait for approval.</summary>
    public bool RequireAdjustmentApproval { get; set; } = true;

    /// <summary><c>fifo</c> or <c>weighted_average</c>.</summary>
    public string StockValuationMethod { get; set; } = "weighted_average";

    public Guid? DefaultWarehouseId { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public Shop Shop { get; set; } = null!;
}
