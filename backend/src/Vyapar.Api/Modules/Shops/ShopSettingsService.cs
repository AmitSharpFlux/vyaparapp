using Vyapar.Api.Modules.Authorization;
using Vyapar.Api.Modules.Shops.DTOs;
using Vyapar.Application.Common.Exceptions;
using Vyapar.Application.Common.Interfaces;
using Vyapar.Application.Shops;
using Vyapar.Domain.Entities.Shops;
using Vyapar.Application.Caching;

namespace Vyapar.Api.Modules.Shops;

/// <summary>
/// Reads and replaces per-shop business settings stored in <c>shop_settings</c>. The business GSTIN is
/// not duplicated: tax settings read and write <c>shops.gst_number</c>. GST rate and product tax data
/// are managed by the GST module.
/// </summary>
public sealed class ShopSettingsService(
    IShopRepository shops, ITenantContext tenant, PermissionGuard guard, ShopService shopService, Inventory.InventoryContext inventory, ITenantCache cache)
{
    public Task<ShopSettingsResponse> GetCurrentAsync(CancellationToken cancellationToken) =>
        GetAsync(tenant.CurrentShopId ?? throw new PermissionDeniedException("Select a business before performing this action."), cancellationToken);

    public async Task<ShopSettingsResponse> GetAsync(Guid shopId, CancellationToken cancellationToken)
    {
        await guard.RequireAsync(PermissionCodes.ShopsView, cancellationToken);
        return await cache.GetOrCreateAsync($"shop-settings:{shopId:N}", [CacheRegion.Settings], perShop: false,
            ct => LoadAsync(shopId, ct), cancellationToken);
    }

    private async Task<ShopSettingsResponse> LoadAsync(Guid shopId, CancellationToken cancellationToken)
    {
        var shop = await FindAsync(shopId, cancellationToken);

        // Shops created before settings existed get default values until settings are first saved.
        var settings = shop.Setting ?? shopService.CreateDefaultSettings(shop, await shops.GetCurrentTenantAsync(cancellationToken));
        return Map(shop, settings, isPersisted: shop.Setting is not null);
    }

    public async Task<ShopSettingsResponse> UpdateAsync(Guid shopId, UpdateShopSettingsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await guard.RequireAsync(PermissionCodes.ShopSettingsManage, cancellationToken);
        var shop = await FindAsync(shopId, cancellationToken);
        var gstin = Validate(request, shop);

        var settings = shop.Setting;
        if (settings is null)
        {
            settings = new ShopSetting { TenantId = shop.TenantId, ShopId = shop.ShopId };
            shops.AddSettings(settings);
            shop.Setting = settings;
        }

        settings.DisplayName = Clean(request.General.DisplayName);
        settings.DefaultLanguage = request.General.DefaultLanguage;
        settings.TimeZone = request.General.TimeZone.Trim();
        settings.DateFormat = request.General.DateFormat;
        settings.CurrencyCode = request.General.CurrencyCode;

        settings.InvoiceFooterText = Clean(request.Billing.InvoiceFooterText);
        settings.InvoiceTermsText = Clean(request.Billing.InvoiceTermsText);
        settings.InvoicePaymentInstructions = Clean(request.Billing.InvoicePaymentInstructions);
        settings.ShowLogoOnInvoice = request.Billing.ShowLogoOnInvoice;
        settings.DefaultPaymentTermsDays = request.Billing.DefaultPaymentTermsDays;

        settings.GstEnabled = request.Tax.GstEnabled;
        settings.DefaultTaxMode = request.Tax.GstCalculationMode;
        if (shop.GstNumber != gstin)
        {
            shop.GstNumber = gstin;
            shop.UpdatedAt = DateTimeOffset.UtcNow;
        }

        settings.OrderPriceLockMode = request.Orders.PriceLockMode;
        settings.OrderNumberPrefix = request.Orders.OrderNumberPrefix.Trim().ToUpperInvariant();
        settings.RequireOrderConfirmation = request.Orders.RequireOwnerConfirmation;
        settings.AllowPartialFulfillment = request.Orders.AllowPartialFulfillment;

        settings.InventoryEnabled = request.Inventory.InventoryEnabled;
        settings.AllowNegativeStock = request.Inventory.AllowNegativeStock;
        settings.UpdatedAt = DateTimeOffset.UtcNow;
        // Switching inventory on in the active shop gives it a default warehouse now; other shops get one on first use.
        if (settings.InventoryEnabled && shopId == tenant.CurrentShopId)
            await inventory.DefaultWarehouseAsync(settings, cancellationToken);

        await shops.SaveChangesAsync(cancellationToken);
        return Map(shop, settings, isPersisted: true);
    }

    private static string? Validate(UpdateShopSettingsRequest request, Shop shop)
    {
        if (request.General is null || request.Billing is null || request.Tax is null || request.Orders is null || request.Inventory is null)
        {
            throw new RequestValidationException("settings", "All settings sections are required.");
        }

        var errors = new Dictionary<string, string[]>();
        if (!ShopReferenceData.IsValid(ShopReferenceData.Languages, request.General.DefaultLanguage))
        {
            errors["General.DefaultLanguage"] = ["Select a supported language."];
        }

        if (string.IsNullOrWhiteSpace(request.General.TimeZone) || !TimeZoneInfo.TryFindSystemTimeZoneById(request.General.TimeZone.Trim(), out _))
        {
            errors["General.TimeZone"] = ["Enter a valid IANA time zone, e.g. Asia/Kolkata."];
        }

        if (!ShopReferenceData.IsValid(ShopReferenceData.DateFormats, request.General.DateFormat))
        {
            errors["General.DateFormat"] = ["Select a supported date format."];
        }

        if (!ShopReferenceData.IsValid(ShopReferenceData.Currencies, request.General.CurrencyCode))
        {
            errors["General.CurrencyCode"] = ["Select a supported currency."];
        }

        if (!ShopReferenceData.IsValid(ShopReferenceData.GstCalculationModes, request.Tax.GstCalculationMode))
        {
            errors["Tax.GstCalculationMode"] = ["Select inclusive or exclusive."];
        }

        if (!ShopReferenceData.IsValid(ShopReferenceData.PriceLockModes, request.Orders.PriceLockMode))
        {
            errors["Orders.PriceLockMode"] = ["Select a valid price-locking method."];
        }

        if (string.IsNullOrWhiteSpace(request.Orders.OrderNumberPrefix)
            || request.Orders.OrderNumberPrefix.Length > 20
            || request.Orders.OrderNumberPrefix.Any(character =>
                !char.IsAsciiLetterOrDigit(character) && character is not '/' and not '_' and not '-'))
        {
            errors["Orders.OrderNumberPrefix"] = ["Use 1-20 letters, digits, '/', '_' or '-'."];
        }

        if (request.Inventory.AllowNegativeStock && !request.Inventory.InventoryEnabled)
        {
            errors["Inventory.AllowNegativeStock"] = ["Negative stock applies only when inventory management is enabled."];
        }

        if (errors.Count > 0)
        {
            throw new RequestValidationException(errors);
        }

        var gstin = ShopProfileValidator.ValidateGstin(request.Tax.BusinessGstin, shop.PanNumber, "Tax.BusinessGstin");
        if (request.Tax.GstEnabled && gstin is null)
        {
            throw new RequestValidationException("Tax.BusinessGstin", "A GSTIN is required when GST is enabled.");
        }

        return gstin;
    }

    private async Task<Shop> FindAsync(Guid shopId, CancellationToken cancellationToken) =>
        await shops.GetAsync(shopId, includeSettings: true, cancellationToken)
        ?? throw new ResourceNotFoundException("Shop not found.");

    private static ShopSettingsResponse Map(Shop shop, ShopSetting settings, bool isPersisted) => new(
        shop.ShopId,
        new GeneralSettingsDto
        {
            DisplayName = settings.DisplayName,
            DefaultLanguage = settings.DefaultLanguage ?? string.Empty,
            TimeZone = settings.TimeZone ?? string.Empty,
            DateFormat = settings.DateFormat ?? string.Empty,
            CurrencyCode = settings.CurrencyCode ?? string.Empty,
        },
        new BillingSettingsDto
        {
            InvoiceFooterText = settings.InvoiceFooterText,
            InvoiceTermsText = settings.InvoiceTermsText,
            InvoicePaymentInstructions = settings.InvoicePaymentInstructions,
            ShowLogoOnInvoice = settings.ShowLogoOnInvoice,
            DefaultPaymentTermsDays = settings.DefaultPaymentTermsDays,
        },
        new TaxSettingsDto
        {
            GstEnabled = settings.GstEnabled,
            GstCalculationMode = settings.DefaultTaxMode ?? ShopReferenceData.TaxModeExclusive,
            BusinessGstin = shop.GstNumber,
        },
        new OrderSettingsDto
        {
            PriceLockMode = settings.OrderPriceLockMode,
            OrderNumberPrefix = settings.OrderNumberPrefix,
            RequireOwnerConfirmation = settings.RequireOrderConfirmation,
            AllowPartialFulfillment = settings.AllowPartialFulfillment,
        },
        new InventorySettingsDto
        {
            InventoryEnabled = settings.InventoryEnabled,
            AllowNegativeStock = settings.AllowNegativeStock,
        },
        isPersisted,
        isPersisted ? settings.UpdatedAt : null);

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
