using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Vyapar.Domain.Entities.Shops;

namespace Vyapar.Infrastructure.Persistence.Configurations.Shops;

public sealed class ShopSettingConfiguration : IEntityTypeConfiguration<ShopSetting>
{
    public void Configure(EntityTypeBuilder<ShopSetting> builder)
    {
        builder.ToTable("shop_settings", table =>
        {
            table.HasCheckConstraint("ck_shop_settings_default_tax_mode", "default_tax_mode IS NULL OR default_tax_mode IN ('inclusive', 'exclusive')");
            table.HasCheckConstraint("ck_shop_settings_order_price_lock_mode", "order_price_lock_mode IN ('at_confirmation', 'at_fulfillment')");
            table.HasCheckConstraint("ck_shop_settings_invoice_sequence", "invoice_sequence >= 0");
            table.HasCheckConstraint("ck_shop_settings_payment_terms", "default_payment_terms_days BETWEEN 0 AND 365");
        });
        builder.HasKey(x => x.ShopSettingId);
        builder.Property(x => x.ShopSettingId).ValueGeneratedNever();
        builder.Property(x => x.DisplayName).HasMaxLength(200);
        builder.Property(x => x.DefaultLanguage).HasMaxLength(10);
        builder.Property(x => x.SupportedLanguages).HasColumnType("jsonb");
        builder.Property(x => x.TimeZone).HasMaxLength(100);
        builder.Property(x => x.DateFormat).HasMaxLength(30);
        builder.Property(x => x.CurrencyCode).HasMaxLength(10);
        builder.Property(x => x.DefaultTaxMode).HasMaxLength(20);
        builder.Property(x => x.InvoiceTermsText).HasMaxLength(2000);
        builder.Property(x => x.InvoicePaymentInstructions).HasMaxLength(1000);
        builder.Property(x => x.InvoiceFooterText).HasMaxLength(500);
        builder.Property(x => x.ShowLogoOnInvoice).HasDefaultValue(true);
        builder.Property(x => x.DefaultPaymentTermsDays).HasDefaultValue(0);
        builder.Property(x => x.OrderPriceLockMode).HasMaxLength(30).IsRequired().HasDefaultValue(ShopReferenceData.PriceLockAtConfirmation);
        builder.Property(x => x.OrderNumberPrefix).HasMaxLength(20).IsRequired().HasDefaultValue("ORD-");
        builder.Property(x => x.RequireOrderConfirmation).HasDefaultValue(true);
        builder.Property(x => x.AllowPartialFulfillment).HasDefaultValue(true);
        builder.Property(x => x.AllowNegativeStock).HasDefaultValue(false);
        builder.Property(x => x.LowStockAlertsEnabled).HasDefaultValue(true);
        builder.Property(x => x.ReserveStockOnConfirmation).HasDefaultValue(true);
        builder.Property(x => x.RequireAdjustmentApproval).HasDefaultValue(true);
        builder.Property(x => x.StockValuationMethod).HasMaxLength(20).IsRequired().HasDefaultValue("weighted_average");
        builder.ToTable(t => t.HasCheckConstraint("ck_shop_settings_stock_valuation_method", "stock_valuation_method IN ('fifo','weighted_average')"));
        builder.HasOne<Vyapar.Domain.Entities.Inventory.Warehouse>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.ShopId, x.DefaultWarehouseId })
            .HasPrincipalKey(x => new { x.TenantId, x.ShopId, x.WarehouseId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.Shop).WithOne(x => x.Setting).HasForeignKey<ShopSetting>(x => new { x.TenantId, x.ShopId }).HasPrincipalKey<Shop>(x => new { x.TenantId, x.ShopId }).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(x => new { x.TenantId, x.ShopId }).IsUnique();
    }
}
