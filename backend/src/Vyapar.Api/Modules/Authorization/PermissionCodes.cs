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

    public const string OrdersView = "orders.view";
    public const string OrdersCreate = "orders.create";
    public const string OrdersUpdate = "orders.update";
    public const string OrdersConfirm = "orders.confirm";
    public const string OrdersCancel = "orders.cancel";

    public const string InvoicesView = "invoices.view";
    public const string InvoicesCreate = "invoices.create";

    /// <summary>Cancel an issued invoice (with a reason). Payments must be reversed first.</summary>
    public const string InvoicesCancel = "invoices.cancel";

    /// <summary>Change invoice numbering (prefix, suffix, financial year) and manually reset the sequence.</summary>
    public const string InvoiceNumberingManage = "invoices.numbering.manage";

    public const string PaymentsView = "payments.view";
    public const string PaymentsRecord = "payments.record";

    /// <summary>Reverse a payment or one of its allocations (with a reason).</summary>
    public const string PaymentsReverse = "payments.reverse";

    public const string PaymentMethodsManage = "payment_methods.manage";

    public const string ReturnsView = "returns.view";

    /// <summary>Create, edit, submit and cancel sales returns, upload attachments and record stock disposition.</summary>
    public const string ReturnsCreate = "returns.create";

    /// <summary>Approve or reject a submitted return and set its GST treatment.</summary>
    public const string ReturnsApprove = "returns.approve";

    /// <summary>Settle an approved return: credit note, refund, customer credit, replacement and completion.</summary>
    public const string ReturnsResolve = "returns.resolve";

    public const string CustomerCreditView = "customer_credit.view";

    /// <summary>Use a customer's credit balance to pay an invoice.</summary>
    public const string CustomerCreditApply = "customer_credit.apply";

    /// <summary>View stock, warehouses, transactions and low-stock items.</summary>
    public const string InventoryView = "inventory.view";

    /// <summary>Manage warehouses, inventory settings and low-stock thresholds.</summary>
    public const string InventoryManage = "inventory.manage";

    /// <summary>Record opening stock and stock received.</summary>
    public const string InventoryStockIn = "inventory.stock_in";

    /// <summary>Request stock adjustments (applied directly when they need no approval).</summary>
    public const string InventoryAdjust = "inventory.adjust";

    /// <summary>Approve or reject sensitive stock adjustments.</summary>
    public const string InventoryAdjustmentsApprove = "inventory.adjustments.approve";

    /// <summary>Create, complete and cancel warehouse transfers.</summary>
    public const string InventoryTransfer = "inventory.transfer";

    /// <summary>View inventory cost and valuation.</summary>
    public const string InventoryValuationView = "inventory.valuation.view";

    /// <summary>Open the dashboard (sections follow the matching view permissions).</summary>
    /// <summary>Add staff, change their role, and deactivate or reactivate them.</summary>
    public const string UsersManage = "users.manage";

    /// <summary>See this business's background events (outbox) and their failures.</summary>
    public const string BackgroundJobsView = "background_jobs.view";

    /// <summary>Retry failed or dead-lettered background events of this business.</summary>
    public const string BackgroundJobsManage = "background_jobs.manage";

    /// <summary>Platform monitoring: workers, scheduled jobs and outbox totals across all businesses.</summary>
    public const string SystemMonitor = "system.monitor";

    public const string DashboardAccess = "dashboard.access";

    /// <summary>Open business reports (each report also needs the view permissions of its data).</summary>
    public const string ReportsAccess = "reports.access";

    /// <summary>Export reports to CSV, Excel and PDF.</summary>
    public const string ReportsExport = "reports.export";
}

/// <summary>Fixed identifiers of seeded system roles.</summary>
public static class SystemRoles
{
    public static readonly Guid ShopOwnerRoleId = Guid.Parse("00000000-0000-0000-0000-000000000002");
}
