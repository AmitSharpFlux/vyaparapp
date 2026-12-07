namespace Vyapar.Api.Modules.Shops.DTOs;

public sealed record ShopSettingsResponse(
    Guid ShopId,
    GeneralSettingsDto General,
    BillingSettingsDto Billing,
    TaxSettingsDto Tax,
    OrderSettingsDto Orders,
    InventorySettingsDto Inventory,
    bool IsPersisted,
    DateTimeOffset? UpdatedAt);
