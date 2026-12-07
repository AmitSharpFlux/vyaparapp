namespace Vyapar.Api.Modules.Authorization;

/// <summary>Permission codes seeded in <c>permissions</c>. Keep in sync with the authorization seed data.</summary>
public static class PermissionCodes
{
    public const string ShopsView = "shops.view";
    public const string ShopsManage = "shops.manage";
    public const string ShopSettingsManage = "shop_settings.manage";
    public const string CustomersView = "customers.view";
    public const string CustomersCreate = "customers.create";
    public const string CustomersUpdate = "customers.update";

    /// <summary>Deactivate and reactivate customers (customers are never hard-deleted).</summary>
    public const string CustomersDelete = "customers.delete";

    public const string CustomersImport = "customers.import";
    public const string CustomersExport = "customers.export";
    public const string CustomersCreditManage = "customers.credit.manage";
    public const string ProductsView = "products.view";
    public const string ProductsCreate = "products.create";
    public const string ProductsUpdate = "products.update";

    /// <summary>Deactivate and reactivate products (products are never hard-deleted).</summary>
    public const string ProductsDelete = "products.delete";

    /// <summary>Create, edit, activate, deactivate and delete categories, including category images.</summary>
    public const string ProductCategoriesManage = "products.categories.manage";

    /// <summary>Define attributes and their values. Assigning attributes to a product needs products.update.</summary>
    public const string ProductAttributesManage = "products.attributes.manage";

    public const string ProductImagesManage = "products.images.manage";
    public const string ProductVariantsView = "products.variants.view";
    public const string ProductVariantsManage = "products.variants.manage";
    public const string ProductSkusView = "products.skus.view";
    public const string ProductSkusManage = "products.skus.manage";

    /// <summary>Create and edit business units and unit conversions (system units are read-only).</summary>
    public const string ProductUnitsManage = "products.units.manage";

    public const string ProductPackagingManage = "products.packaging.manage";

    /// <summary>View price lists, SKU prices and resolve prices.</summary>
    public const string PricingView = "pricing.view";

    /// <summary>Create and edit price lists and set individual SKU prices.</summary>
    public const string PricingManage = "pricing.manage";

    public const string PricingHistoryView = "pricing.history.view";
    public const string PricingBulkUpdate = "pricing.bulk_update";
    public const string PricingImport = "pricing.import";
    public const string PricingExport = "pricing.export";
    public const string CustomerPricingView = "customer_pricing.view";
    public const string CustomerPricingManage = "customer_pricing.manage";
    public const string CustomerTypePricingManage = "customer_type_pricing.manage";
    public const string CustomerPriceListAssign = "customer_price_list.assign";
    public const string CustomerPricingHistoryView = "customer_pricing.history.view";

    /// <summary>Apply a one-time price override to a single transaction (never to stored prices).</summary>
    public const string PricingOverride = "pricing.override";
}

/// <summary>Fixed identifiers of seeded system roles.</summary>
public static class SystemRoles
{
    public static readonly Guid ShopOwnerRoleId = Guid.Parse("00000000-0000-0000-0000-000000000002");
}
