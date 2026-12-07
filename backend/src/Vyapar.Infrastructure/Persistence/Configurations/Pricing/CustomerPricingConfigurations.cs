using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Vyapar.Domain.Entities.Customers;
using Vyapar.Domain.Entities.Pricing;
using Vyapar.Domain.Entities.Shops;

namespace Vyapar.Infrastructure.Persistence.Configurations.Pricing;

// Overlap rules (no overlapping active customer prices, type rules of equal priority, or assignments) are
// PostgreSQL exclusion constraints created in the migration, as is the append-only history trigger.

public sealed class CustomerSkuPriceConfiguration : IEntityTypeConfiguration<CustomerSkuPrice>
{
    public void Configure(EntityTypeBuilder<CustomerSkuPrice> builder)
    {
        builder.ToTable("customer_sku_prices", t =>
        {
            t.HasCheckConstraint("ck_customer_sku_prices_price", "selling_price > 0");
            t.HasCheckConstraint("ck_customer_sku_prices_quantities", "(min_quantity IS NULL OR min_quantity > 0) AND (max_quantity IS NULL OR max_quantity >= COALESCE(min_quantity, 0) AND max_quantity > 0)");
            t.HasCheckConstraint("ck_customer_sku_prices_dates", "effective_to IS NULL OR effective_to >= effective_from");
        });
        builder.HasKey(x => x.CustomerSkuPriceId);
        builder.Property(x => x.CustomerSkuPriceId).ValueGeneratedNever();
        builder.Property(x => x.SellingPrice).HasPrecision(18, 2);
        builder.Property(x => x.CurrencyCode).HasMaxLength(3).IsFixedLength().IsRequired();
        builder.Property(x => x.MinQuantity).HasPrecision(18, 4);
        builder.Property(x => x.MaxQuantity).HasPrecision(18, 4);
        builder.Property(x => x.Reason).HasMaxLength(500).IsRequired();
        builder.HasOne<Shop>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.ShopId })
            .HasPrincipalKey(x => new { x.TenantId, x.ShopId })
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_customer_sku_prices_shop");
        // The customer must be linked to the shop (Prompt 06 customer-shop mapping).
        builder.HasOne<CustomerShopMapping>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.CustomerId, x.ShopId })
            .HasPrincipalKey(x => new { x.TenantId, x.CustomerId, x.ShopId })
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_customer_sku_prices_customer_shop");
        builder.HasOne(x => x.Customer).WithMany()
            .HasForeignKey(x => new { x.TenantId, x.CustomerId })
            .HasPrincipalKey(x => new { x.TenantId, x.CustomerId })
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_customer_sku_prices_customer");
        builder.HasOne(x => x.Sku).WithMany()
            .HasForeignKey(x => new { x.TenantId, x.ProductSkuId })
            .HasPrincipalKey(x => new { x.TenantId, x.ProductSkuId })
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_customer_sku_prices_sku");
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.CustomerId, x.ProductSkuId }).HasDatabaseName("ix_customer_sku_prices_lookup");
    }
}

public sealed class CustomerTypeSkuPriceConfiguration : IEntityTypeConfiguration<CustomerTypeSkuPrice>
{
    public void Configure(EntityTypeBuilder<CustomerTypeSkuPrice> builder)
    {
        builder.ToTable("customer_type_sku_prices", t =>
        {
            t.HasCheckConstraint("ck_customer_type_sku_prices_rule",
                "(rule_type = 'fixed_price' AND fixed_price > 0 AND discount_percent IS NULL AND discount_amount IS NULL)"
                + " OR (rule_type = 'percentage_discount' AND discount_percent > 0 AND discount_percent < 100 AND fixed_price IS NULL AND discount_amount IS NULL)"
                + " OR (rule_type = 'amount_discount' AND discount_amount > 0 AND fixed_price IS NULL AND discount_percent IS NULL)");
            t.HasCheckConstraint("ck_customer_type_sku_prices_quantities", "(min_quantity IS NULL OR min_quantity > 0) AND (max_quantity IS NULL OR max_quantity >= COALESCE(min_quantity, 0) AND max_quantity > 0)");
            t.HasCheckConstraint("ck_customer_type_sku_prices_dates", "effective_to IS NULL OR effective_to >= effective_from");
            t.HasCheckConstraint("ck_customer_type_sku_prices_priority", "priority BETWEEN 1 AND 1000");
        });
        builder.HasKey(x => x.CustomerTypeSkuPriceId);
        builder.Property(x => x.CustomerTypeSkuPriceId).ValueGeneratedNever();
        builder.Property(x => x.RuleType).HasMaxLength(30).IsRequired();
        builder.Property(x => x.FixedPrice).HasPrecision(18, 2);
        builder.Property(x => x.DiscountPercent).HasPrecision(5, 2);
        builder.Property(x => x.DiscountAmount).HasPrecision(18, 2);
        builder.Property(x => x.CurrencyCode).HasMaxLength(3).IsFixedLength().IsRequired();
        builder.Property(x => x.MinQuantity).HasPrecision(18, 4);
        builder.Property(x => x.MaxQuantity).HasPrecision(18, 4);
        builder.Property(x => x.Description).HasMaxLength(500).IsRequired();
        builder.HasOne<Shop>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.ShopId })
            .HasPrincipalKey(x => new { x.TenantId, x.ShopId })
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_customer_type_sku_prices_shop");
        builder.HasOne(x => x.CustomerType).WithMany().HasForeignKey(x => x.CustomerTypeId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.Sku).WithMany()
            .HasForeignKey(x => new { x.TenantId, x.ProductSkuId })
            .HasPrincipalKey(x => new { x.TenantId, x.ProductSkuId })
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_customer_type_sku_prices_sku");
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.CustomerTypeId, x.ProductSkuId }).HasDatabaseName("ix_customer_type_sku_prices_lookup");
    }
}

public sealed class CustomerPriceListAssignmentConfiguration : IEntityTypeConfiguration<CustomerPriceListAssignment>
{
    public void Configure(EntityTypeBuilder<CustomerPriceListAssignment> builder)
    {
        builder.ToTable("customer_price_list_assignments", t => t.HasCheckConstraint("ck_customer_price_list_assignments_dates", "effective_to IS NULL OR effective_to >= effective_from"));
        builder.HasKey(x => x.CustomerPriceListAssignmentId);
        builder.Property(x => x.CustomerPriceListAssignmentId).ValueGeneratedNever();
        builder.Property(x => x.Reason).HasMaxLength(500);
        builder.HasOne<CustomerShopMapping>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.CustomerId, x.ShopId })
            .HasPrincipalKey(x => new { x.TenantId, x.CustomerId, x.ShopId })
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_customer_price_list_assignments_customer_shop");
        // The price list must belong to the same shop.
        builder.HasOne(x => x.PriceList).WithMany()
            .HasForeignKey(x => new { x.TenantId, x.ShopId, x.PriceListId })
            .HasPrincipalKey(x => new { x.TenantId, x.ShopId, x.PriceListId })
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_customer_price_list_assignments_price_list");
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.CustomerId, x.EffectiveFrom }).HasDatabaseName("ix_customer_price_list_assignments_customer");
        builder.HasIndex(x => new { x.TenantId, x.PriceListId }).HasDatabaseName("ix_customer_price_list_assignments_price_list");
    }
}

public sealed class CustomerPricingHistoryConfiguration : IEntityTypeConfiguration<CustomerPricingHistory>
{
    public void Configure(EntityTypeBuilder<CustomerPricingHistory> builder)
    {
        builder.ToTable("customer_pricing_history", t =>
        {
            t.HasCheckConstraint("ck_customer_pricing_history_kind", "rule_kind IN ('customer_sku_price', 'customer_type_price', 'price_list_assignment')");
            t.HasCheckConstraint("ck_customer_pricing_history_action", "action IN ('created', 'updated', 'deactivated', 'reactivated', 'ended')");
        });
        builder.HasKey(x => x.CustomerPricingHistoryId);
        builder.Property(x => x.CustomerPricingHistoryId).ValueGeneratedNever();
        builder.Property(x => x.RuleKind).HasMaxLength(30).IsRequired();
        builder.Property(x => x.Action).HasMaxLength(20).IsRequired();
        builder.Property(x => x.PreviousPrice).HasPrecision(18, 2);
        builder.Property(x => x.NewPrice).HasPrecision(18, 2);
        builder.Property(x => x.PreviousValues).HasColumnType("jsonb");
        builder.Property(x => x.NewValues).HasColumnType("jsonb");
        builder.Property(x => x.Reason).HasMaxLength(500).IsRequired();
        builder.HasOne<Shop>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.ShopId })
            .HasPrincipalKey(x => new { x.TenantId, x.ShopId })
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_customer_pricing_history_shop");
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.CustomerId, x.ChangedAt }).HasDatabaseName("ix_customer_pricing_history_customer");
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.CustomerTypeId, x.ChangedAt }).HasDatabaseName("ix_customer_pricing_history_type");
        builder.HasIndex(x => new { x.TenantId, x.RuleId }).HasDatabaseName("ix_customer_pricing_history_rule");
    }
}
