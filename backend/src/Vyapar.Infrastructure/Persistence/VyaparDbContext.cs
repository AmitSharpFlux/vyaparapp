using Vyapar.Domain.Entities.Inventory;
using Vyapar.Domain.Entities.Background;
using Vyapar.Domain.Entities.Notifications;
using Microsoft.EntityFrameworkCore;
using Vyapar.Application.Common.Interfaces;
using Vyapar.Domain.Entities.Authentication;
using Vyapar.Domain.Entities.Authorization;
using Vyapar.Domain.Entities.Customers;
using Vyapar.Domain.Entities.Gst;
using Vyapar.Domain.Entities.Billing;
using Vyapar.Domain.Entities.Orders;
using Vyapar.Domain.Entities.Pricing;
using Vyapar.Domain.Entities.Products;
using Vyapar.Domain.Entities.Reports;
using Vyapar.Domain.Entities.Returns;
using Vyapar.Domain.Entities.Shops;
using Vyapar.Domain.Entities.Tenants;
using Vyapar.Domain.Entities.Users;

namespace Vyapar.Infrastructure.Persistence;

public sealed class VyaparDbContext(DbContextOptions<VyaparDbContext> options, ITenantContext tenant) : DbContext(options)
{
    public DbSet<Role> Roles => Set<Role>();
    public DbSet<Permission> Permissions => Set<Permission>();
    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();
    public DbSet<UserRole> UserRoles => Set<UserRole>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<PasswordResetToken> PasswordResetTokens => Set<PasswordResetToken>();
    public DbSet<EmailVerificationToken> EmailVerificationTokens => Set<EmailVerificationToken>();
    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<User> Users => Set<User>();
    public DbSet<TenantUser> TenantUsers => Set<TenantUser>();
    public DbSet<Shop> Shops => Set<Shop>();
    public DbSet<ShopSetting> ShopSettings => Set<ShopSetting>();
    public DbSet<CustomerType> CustomerTypes => Set<CustomerType>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<CustomerAddress> CustomerAddresses => Set<CustomerAddress>();
    public DbSet<CustomerCreditSetting> CustomerCreditSettings => Set<CustomerCreditSetting>();
    public DbSet<CustomerShopMapping> CustomerShopMappings => Set<CustomerShopMapping>();
    public DbSet<CustomerCodeSequence> CustomerCodeSequences => Set<CustomerCodeSequence>();
    public DbSet<ProductCategory> ProductCategories => Set<ProductCategory>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<ProductCodeSequence> ProductCodeSequences => Set<ProductCodeSequence>();
    public DbSet<ProductAttribute> ProductAttributes => Set<ProductAttribute>();
    public DbSet<ProductAttributeValue> ProductAttributeValues => Set<ProductAttributeValue>();
    public DbSet<ProductAttributeAssignment> ProductAttributeAssignments => Set<ProductAttributeAssignment>();
    public DbSet<MeasurementUnit> MeasurementUnits => Set<MeasurementUnit>();
    public DbSet<UnitConversion> UnitConversions => Set<UnitConversion>();
    public DbSet<ProductVariant> ProductVariants => Set<ProductVariant>();
    public DbSet<ProductVariantAttributeValue> ProductVariantAttributeValues => Set<ProductVariantAttributeValue>();
    public DbSet<ProductPackagingOption> ProductPackagingOptions => Set<ProductPackagingOption>();
    public DbSet<ProductSku> ProductSkus => Set<ProductSku>();
    public DbSet<PriceList> PriceLists => Set<PriceList>();
    public DbSet<PriceListItem> PriceListItems => Set<PriceListItem>();
    public DbSet<SkuPriceHistory> SkuPriceHistory => Set<SkuPriceHistory>();
    public DbSet<CustomerSkuPrice> CustomerSkuPrices => Set<CustomerSkuPrice>();
    public DbSet<CustomerTypeSkuPrice> CustomerTypeSkuPrices => Set<CustomerTypeSkuPrice>();
    public DbSet<CustomerPriceListAssignment> CustomerPriceListAssignments => Set<CustomerPriceListAssignment>();
    public DbSet<CustomerPricingHistory> CustomerPricingHistory => Set<CustomerPricingHistory>();
    public DbSet<GstTaxRate> GstTaxRates => Set<GstTaxRate>();
    public DbSet<ProductTaxConfiguration> ProductTaxConfigurations => Set<ProductTaxConfiguration>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderItem> OrderItems => Set<OrderItem>();
    public DbSet<OrderStatusHistory> OrderStatusHistory => Set<OrderStatusHistory>();
    public DbSet<OrderNote> OrderNotes => Set<OrderNote>();
    public DbSet<OrderPriceAdjustment> OrderPriceAdjustments => Set<OrderPriceAdjustment>();
    public DbSet<OrderNumberSequence> OrderNumberSequences => Set<OrderNumberSequence>();
    public DbSet<OrderFulfillment> OrderFulfillments => Set<OrderFulfillment>();
    public DbSet<OrderFulfillmentItem> OrderFulfillmentItems => Set<OrderFulfillmentItem>();
    public DbSet<BulkOrderAmendment> BulkOrderAmendments => Set<BulkOrderAmendment>();
    public DbSet<BulkOrderAmendmentItem> BulkOrderAmendmentItems => Set<BulkOrderAmendmentItem>();
    public DbSet<InvoiceNumberSetting> InvoiceNumberSettings => Set<InvoiceNumberSetting>();
    public DbSet<DocumentNumberSequence> DocumentNumberSequences => Set<DocumentNumberSequence>();
    public DbSet<InvoiceNumberingAudit> InvoiceNumberingAudit => Set<InvoiceNumberingAudit>();
    public DbSet<Invoice> Invoices => Set<Invoice>();
    public DbSet<InvoiceItem> InvoiceItems => Set<InvoiceItem>();
    public DbSet<InvoiceAdjustment> InvoiceAdjustments => Set<InvoiceAdjustment>();
    public DbSet<InvoiceStatusHistory> InvoiceStatusHistory => Set<InvoiceStatusHistory>();
    public DbSet<PaymentMethod> PaymentMethods => Set<PaymentMethod>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<PaymentAllocation> PaymentAllocations => Set<PaymentAllocation>();
    public DbSet<Warehouse> Warehouses => Set<Warehouse>();
    public DbSet<InventoryStock> InventoryStock => Set<InventoryStock>();
    public DbSet<InventoryTransaction> InventoryTransactions => Set<InventoryTransaction>();
    public DbSet<InventoryAdjustment> InventoryAdjustments => Set<InventoryAdjustment>();
    public DbSet<WarehouseTransfer> WarehouseTransfers => Set<WarehouseTransfer>();
    public DbSet<WarehouseTransferItem> WarehouseTransferItems => Set<WarehouseTransferItem>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();
    public DbSet<SalesReturn> SalesReturns => Set<SalesReturn>();
    public DbSet<SalesReturnItem> SalesReturnItems => Set<SalesReturnItem>();
    public DbSet<SalesReturnApproval> SalesReturnApprovals => Set<SalesReturnApproval>();
    public DbSet<SalesReturnAttachment> SalesReturnAttachments => Set<SalesReturnAttachment>();
    public DbSet<SalesReturnResolution> SalesReturnResolutions => Set<SalesReturnResolution>();
    public DbSet<SalesReturnStockDisposition> SalesReturnStockDispositions => Set<SalesReturnStockDisposition>();
    public DbSet<CreditNote> CreditNotes => Set<CreditNote>();
    public DbSet<CreditNoteItem> CreditNoteItems => Set<CreditNoteItem>();
    public DbSet<CustomerCreditTransaction> CustomerCreditTransactions => Set<CustomerCreditTransaction>();
    public DbSet<RefundTransaction> RefundTransactions => Set<RefundTransaction>();
    public DbSet<ReplacementOrder> ReplacementOrders => Set<ReplacementOrder>();
    public DbSet<ReportExport> ReportExports => Set<ReportExport>();
    public DbSet<PushSubscription> PushSubscriptions => Set<PushSubscription>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<NotificationPreference> NotificationPreferences => Set<NotificationPreference>();
    public DbSet<EmailMessage> EmailMessages => Set<EmailMessage>();
    public DbSet<ScheduledJobRun> ScheduledJobRuns => Set<ScheduledJobRun>();
    public DbSet<WorkerInstance> WorkerInstances => Set<WorkerInstance>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(VyaparDbContext).Assembly);
        modelBuilder.Entity<UserRole>().HasQueryFilter(x => tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId);
        modelBuilder.Entity<Tenant>().HasQueryFilter(x => tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId);
        modelBuilder.Entity<TenantUser>().HasQueryFilter(x => tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId);
        modelBuilder.Entity<Shop>().HasQueryFilter(x => tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId);
        modelBuilder.Entity<ShopSetting>().HasQueryFilter(x => tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId);
        modelBuilder.Entity<GstTaxRate>().HasQueryFilter(x => tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId);
        modelBuilder.Entity<ProductTaxConfiguration>().HasQueryFilter(x => tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId);
        modelBuilder.Entity<Order>().HasQueryFilter(x =>
            tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId && x.ShopId == tenant.CurrentShopId);
        modelBuilder.Entity<OrderItem>().HasQueryFilter(x =>
            tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId && x.ShopId == tenant.CurrentShopId);
        modelBuilder.Entity<OrderStatusHistory>().HasQueryFilter(x =>
            tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId && x.ShopId == tenant.CurrentShopId);
        modelBuilder.Entity<OrderNote>().HasQueryFilter(x =>
            tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId && x.ShopId == tenant.CurrentShopId);
        modelBuilder.Entity<OrderPriceAdjustment>().HasQueryFilter(x =>
            tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId && x.ShopId == tenant.CurrentShopId);
        modelBuilder.Entity<OrderNumberSequence>().HasQueryFilter(x =>
            tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId && x.ShopId == tenant.CurrentShopId);
        modelBuilder.Entity<OrderFulfillment>().HasQueryFilter(x =>
            tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId && x.ShopId == tenant.CurrentShopId);
        modelBuilder.Entity<OrderFulfillmentItem>().HasQueryFilter(x =>
            tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId && x.ShopId == tenant.CurrentShopId);
        modelBuilder.Entity<BulkOrderAmendment>().HasQueryFilter(x =>
            tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId && x.ShopId == tenant.CurrentShopId);
        modelBuilder.Entity<BulkOrderAmendmentItem>().HasQueryFilter(x =>
            tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId && x.ShopId == tenant.CurrentShopId);
        modelBuilder.HasPostgresExtension("pg_trgm");
        modelBuilder.Entity<InvoiceNumberSetting>().HasQueryFilter(x =>
            tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId && x.ShopId == tenant.CurrentShopId);
        modelBuilder.Entity<DocumentNumberSequence>().HasQueryFilter(x =>
            tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId && x.ShopId == tenant.CurrentShopId);
        modelBuilder.Entity<InvoiceNumberingAudit>().HasQueryFilter(x =>
            tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId && x.ShopId == tenant.CurrentShopId);
        modelBuilder.Entity<Invoice>().HasQueryFilter(x =>
            tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId && x.ShopId == tenant.CurrentShopId);
        modelBuilder.Entity<InvoiceItem>().HasQueryFilter(x =>
            tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId && x.ShopId == tenant.CurrentShopId);
        modelBuilder.Entity<InvoiceAdjustment>().HasQueryFilter(x =>
            tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId && x.ShopId == tenant.CurrentShopId);
        modelBuilder.Entity<InvoiceStatusHistory>().HasQueryFilter(x =>
            tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId && x.ShopId == tenant.CurrentShopId);
        modelBuilder.Entity<PaymentMethod>().HasQueryFilter(x =>
            tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId && x.ShopId == tenant.CurrentShopId);
        modelBuilder.Entity<Payment>().HasQueryFilter(x =>
            tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId && x.ShopId == tenant.CurrentShopId);
        modelBuilder.Entity<PaymentAllocation>().HasQueryFilter(x =>
            tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId && x.ShopId == tenant.CurrentShopId);
        modelBuilder.Entity<Warehouse>().HasQueryFilter(x =>
            tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId && x.ShopId == tenant.CurrentShopId);
        modelBuilder.Entity<InventoryStock>().HasQueryFilter(x =>
            tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId && x.ShopId == tenant.CurrentShopId);
        modelBuilder.Entity<InventoryTransaction>().HasQueryFilter(x =>
            tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId && x.ShopId == tenant.CurrentShopId);
        modelBuilder.Entity<InventoryAdjustment>().HasQueryFilter(x =>
            tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId && x.ShopId == tenant.CurrentShopId);
        modelBuilder.Entity<WarehouseTransfer>().HasQueryFilter(x =>
            tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId && x.ShopId == tenant.CurrentShopId);
        modelBuilder.Entity<WarehouseTransferItem>().HasQueryFilter(x =>
            tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId && x.ShopId == tenant.CurrentShopId);
        modelBuilder.Entity<OutboxMessage>().HasQueryFilter(x => tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId);
        modelBuilder.Entity<SalesReturn>().HasQueryFilter(x =>
            tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId && x.ShopId == tenant.CurrentShopId);
        modelBuilder.Entity<SalesReturnItem>().HasQueryFilter(x =>
            tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId && x.ShopId == tenant.CurrentShopId);
        modelBuilder.Entity<SalesReturnApproval>().HasQueryFilter(x =>
            tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId && x.ShopId == tenant.CurrentShopId);
        modelBuilder.Entity<SalesReturnAttachment>().HasQueryFilter(x =>
            tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId && x.ShopId == tenant.CurrentShopId);
        modelBuilder.Entity<SalesReturnResolution>().HasQueryFilter(x =>
            tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId && x.ShopId == tenant.CurrentShopId);
        modelBuilder.Entity<SalesReturnStockDisposition>().HasQueryFilter(x =>
            tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId && x.ShopId == tenant.CurrentShopId);
        modelBuilder.Entity<CreditNote>().HasQueryFilter(x =>
            tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId && x.ShopId == tenant.CurrentShopId);
        modelBuilder.Entity<CreditNoteItem>().HasQueryFilter(x =>
            tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId && x.ShopId == tenant.CurrentShopId);
        modelBuilder.Entity<CustomerCreditTransaction>().HasQueryFilter(x =>
            tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId && x.ShopId == tenant.CurrentShopId);
        modelBuilder.Entity<RefundTransaction>().HasQueryFilter(x =>
            tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId && x.ShopId == tenant.CurrentShopId);
        modelBuilder.Entity<ReplacementOrder>().HasQueryFilter(x =>
            tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId && x.ShopId == tenant.CurrentShopId);
        // Tenant-wide: a user sees their own exports of every shop they report on.
        modelBuilder.Entity<ReportExport>().HasQueryFilter(x => tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId);
        modelBuilder.Entity<Notification>().HasQueryFilter(x => tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId);
        modelBuilder.Entity<NotificationPreference>().HasQueryFilter(x => tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId);
        modelBuilder.Entity<EmailMessage>().HasQueryFilter(x => tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId);
        modelBuilder.Entity<CustomerType>().HasQueryFilter(x =>
            x.TenantId == null || (tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId));
        modelBuilder.Entity<Customer>().HasQueryFilter(x => tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId);
        modelBuilder.Entity<CustomerAddress>().HasQueryFilter(x => tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId);
        modelBuilder.Entity<CustomerCreditSetting>().HasQueryFilter(x => tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId);
        modelBuilder.Entity<CustomerShopMapping>().HasQueryFilter(x => tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId);
        modelBuilder.Entity<CustomerCodeSequence>().HasQueryFilter(x => tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId);
        modelBuilder.Entity<ProductCategory>().HasQueryFilter(x => tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId);
        modelBuilder.Entity<Product>().HasQueryFilter(x => tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId);
        modelBuilder.Entity<ProductCodeSequence>().HasQueryFilter(x => tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId);
        modelBuilder.Entity<ProductAttribute>().HasQueryFilter(x => tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId);
        modelBuilder.Entity<ProductAttributeValue>().HasQueryFilter(x => tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId);
        modelBuilder.Entity<ProductAttributeAssignment>().HasQueryFilter(x => tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId);
        modelBuilder.Entity<MeasurementUnit>().HasQueryFilter(x =>
            x.TenantId == null || (tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId));
        modelBuilder.Entity<UnitConversion>().HasQueryFilter(x =>
            x.TenantId == null || (tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId));
        modelBuilder.Entity<ProductVariant>().HasQueryFilter(x => tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId);
        modelBuilder.Entity<ProductVariantAttributeValue>().HasQueryFilter(x => tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId);
        modelBuilder.Entity<ProductPackagingOption>().HasQueryFilter(x => tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId);
        modelBuilder.Entity<ProductSku>().HasQueryFilter(x => tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId);
        modelBuilder.HasPostgresExtension("btree_gist");
        modelBuilder.Entity<PriceList>().HasQueryFilter(x => tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId);
        modelBuilder.Entity<PriceListItem>().HasQueryFilter(x => tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId);
        modelBuilder.Entity<SkuPriceHistory>().HasQueryFilter(x => tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId);
        modelBuilder.Entity<CustomerSkuPrice>().HasQueryFilter(x => tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId);
        modelBuilder.Entity<CustomerTypeSkuPrice>().HasQueryFilter(x => tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId);
        modelBuilder.Entity<CustomerPriceListAssignment>().HasQueryFilter(x => tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId);
        modelBuilder.Entity<CustomerPricingHistory>().HasQueryFilter(x => tenant.IsTenantResolved && x.TenantId == tenant.CurrentTenantId);
        PostgreSqlNamingConvention.Apply(modelBuilder);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        EnforceTenantOwnership();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void EnforceTenantOwnership()
    {
        foreach (var entry in ChangeTracker.Entries<ITenantOwnedEntity>()
                     .Where(entry => entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted))
        {
            if (!tenant.IsTenantResolved || tenant.CurrentTenantId is not Guid tenantId)
                throw new InvalidOperationException("Tenant context required.");
            if (entry.State == EntityState.Added && entry.Entity.TenantId == Guid.Empty)
                entry.Entity.TenantId = tenantId;
            if (entry.Entity.TenantId != tenantId)
                throw new InvalidOperationException("Cross-tenant write denied.");
        }
    }
}
