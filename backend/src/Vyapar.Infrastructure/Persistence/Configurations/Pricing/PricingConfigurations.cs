using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Vyapar.Domain.Entities.Pricing;
using Vyapar.Domain.Entities.Products;
using Vyapar.Domain.Entities.Shops;

namespace Vyapar.Infrastructure.Persistence.Configurations.Pricing;

// Overlap rules (one active default list per shop and date; non-overlapping active prices per list and SKU) are
// PostgreSQL exclusion constraints, and history immutability is a trigger; both are created in the migration SQL.

public sealed class PriceListConfiguration : IEntityTypeConfiguration<PriceList>
{
    public void Configure(EntityTypeBuilder<PriceList> builder)
    {
        builder.ToTable("price_lists", t =>
        {
            t.HasCheckConstraint("ck_price_lists_type", "price_list_type IN ('retail', 'wholesale', 'distributor', 'special')");
            t.HasCheckConstraint("ck_price_lists_dates", "effective_to IS NULL OR effective_to >= effective_from");
            t.HasCheckConstraint("ck_price_lists_currency", "currency_code ~ '^[A-Z]{3}$'");
        });
        builder.HasKey(x => x.PriceListId);
        builder.HasAlternateKey(x => new { x.TenantId, x.PriceListId });
        builder.HasAlternateKey(x => new { x.TenantId, x.ShopId, x.PriceListId }); // target for shop-scoped assignments
        builder.Property(x => x.PriceListId).ValueGeneratedNever();
        builder.Property(x => x.PriceListCode).HasMaxLength(30).IsRequired();
        builder.Property(x => x.PriceListName).HasMaxLength(100).IsRequired();
        builder.Property(x => x.Description).HasMaxLength(500);
        builder.Property(x => x.CurrencyCode).HasMaxLength(3).IsFixedLength().IsRequired();
        builder.Property(x => x.PriceListType).HasMaxLength(20).IsRequired();
        builder.HasOne<Shop>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.ShopId })
            .HasPrincipalKey(x => new { x.TenantId, x.ShopId })
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_price_lists_shop");
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.PriceListCode }).IsUnique().HasDatabaseName("ux_price_lists_shop_code");
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.IsActive }).HasDatabaseName("ix_price_lists_shop_active");
    }
}

public sealed class PriceListItemConfiguration : IEntityTypeConfiguration<PriceListItem>
{
    public void Configure(EntityTypeBuilder<PriceListItem> builder)
    {
        builder.ToTable("price_list_items", t =>
        {
            t.HasCheckConstraint("ck_price_list_items_price_positive", "selling_price > 0");
            t.HasCheckConstraint("ck_price_list_items_min_quantity", "min_selling_quantity IS NULL OR min_selling_quantity > 0");
            t.HasCheckConstraint("ck_price_list_items_dates", "effective_to IS NULL OR effective_to >= effective_from");
        });
        builder.HasKey(x => x.PriceListItemId);
        builder.HasAlternateKey(x => new { x.TenantId, x.PriceListItemId });
        builder.Property(x => x.PriceListItemId).ValueGeneratedNever();
        builder.Property(x => x.SellingPrice).HasPrecision(18, 2);
        builder.Property(x => x.MinSellingQuantity).HasPrecision(18, 4);
        builder.HasOne(x => x.PriceList).WithMany()
            .HasForeignKey(x => new { x.TenantId, x.PriceListId })
            .HasPrincipalKey(x => new { x.TenantId, x.PriceListId })
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_price_list_items_price_list");
        builder.HasOne(x => x.Sku).WithMany()
            .HasForeignKey(x => new { x.TenantId, x.ProductSkuId })
            .HasPrincipalKey(x => new { x.TenantId, x.ProductSkuId })
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_price_list_items_sku");
        builder.HasIndex(x => new { x.TenantId, x.PriceListId, x.ProductSkuId, x.EffectiveFrom }).HasDatabaseName("ix_price_list_items_list_sku_from");
        builder.HasIndex(x => new { x.TenantId, x.ProductSkuId }).HasDatabaseName("ix_price_list_items_sku");
    }
}

public sealed class SkuPriceHistoryConfiguration : IEntityTypeConfiguration<SkuPriceHistory>
{
    public void Configure(EntityTypeBuilder<SkuPriceHistory> builder)
    {
        builder.ToTable("sku_price_history", t =>
        {
            t.HasCheckConstraint("ck_sku_price_history_change_type", "change_type IN ('set', 'removed')");
            t.HasCheckConstraint("ck_sku_price_history_source", "change_source IN ('manual', 'bulk', 'import', 'copy')");
            t.HasCheckConstraint("ck_sku_price_history_new_price", "(change_type = 'set' AND new_price > 0) OR (change_type = 'removed' AND new_price IS NULL)");
        });
        builder.HasKey(x => x.SkuPriceHistoryId);
        builder.Property(x => x.SkuPriceHistoryId).ValueGeneratedNever();
        builder.Property(x => x.ChangeType).HasMaxLength(20).IsRequired();
        builder.Property(x => x.ChangeSource).HasMaxLength(20).IsRequired();
        builder.Property(x => x.PreviousPrice).HasPrecision(18, 2);
        builder.Property(x => x.NewPrice).HasPrecision(18, 2);
        builder.Property(x => x.PreviousMinSellingQuantity).HasPrecision(18, 4);
        builder.Property(x => x.NewMinSellingQuantity).HasPrecision(18, 4);
        builder.Property(x => x.Reason).HasMaxLength(500).IsRequired();
        builder.HasOne<PriceList>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.PriceListId })
            .HasPrincipalKey(x => new { x.TenantId, x.PriceListId })
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_sku_price_history_price_list");
        builder.HasOne<ProductSku>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.ProductSkuId })
            .HasPrincipalKey(x => new { x.TenantId, x.ProductSkuId })
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_sku_price_history_sku");
        builder.HasOne<PriceListItem>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.PriceListItemId })
            .HasPrincipalKey(x => new { x.TenantId, x.PriceListItemId })
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_sku_price_history_item");
        builder.HasIndex(x => new { x.TenantId, x.ProductSkuId, x.ChangedAt }).HasDatabaseName("ix_sku_price_history_sku_changed");
        builder.HasIndex(x => new { x.TenantId, x.PriceListId, x.ChangedAt }).HasDatabaseName("ix_sku_price_history_list_changed");
        builder.HasIndex(x => new { x.TenantId, x.OperationId }).HasFilter("operation_id IS NOT NULL").HasDatabaseName("ix_sku_price_history_operation");
    }
}
