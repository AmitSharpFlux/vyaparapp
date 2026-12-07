using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Vyapar.Domain.Entities.Gst;
using Vyapar.Domain.Entities.Products;
using Vyapar.Domain.Entities.Shops;

namespace Vyapar.Infrastructure.Persistence.Configurations.Gst;

public sealed class GstTaxRateConfiguration : IEntityTypeConfiguration<GstTaxRate>
{
    public void Configure(EntityTypeBuilder<GstTaxRate> builder)
    {
        builder.ToTable("gst_tax_rates", table =>
        {
            table.HasCheckConstraint("ck_gst_tax_rates_percentage", "rate_percentage BETWEEN 0 AND 100");
            table.HasCheckConstraint("ck_gst_tax_rates_dates", "effective_to IS NULL OR effective_to >= effective_from");
            table.HasCheckConstraint("ck_gst_tax_rates_code", "rate_code ~ '^[A-Z0-9_-]{1,30}$'");
        });
        builder.HasKey(x => x.GstTaxRateId);
        builder.HasAlternateKey(x => new { x.TenantId, x.ShopId, x.GstTaxRateId });
        builder.Property(x => x.GstTaxRateId).ValueGeneratedNever();
        builder.Property(x => x.RateCode).HasMaxLength(30).IsRequired();
        builder.Property(x => x.RateName).HasMaxLength(100).IsRequired();
        builder.Property(x => x.RatePercentage).HasPrecision(5, 2);
        builder.HasOne(x => x.Shop).WithMany(x => x.GstTaxRates)
            .HasForeignKey(x => new { x.TenantId, x.ShopId })
            .HasPrincipalKey(x => new { x.TenantId, x.ShopId })
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_gst_tax_rates_shop");
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.RateCode, x.EffectiveFrom })
            .IsUnique().HasDatabaseName("ux_gst_tax_rates_shop_code_from");
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.EffectiveFrom, x.EffectiveTo })
            .HasDatabaseName("ix_gst_tax_rates_shop_effective");
    }
}

public sealed class ProductTaxConfigurationConfiguration : IEntityTypeConfiguration<ProductTaxConfiguration>
{
    public void Configure(EntityTypeBuilder<ProductTaxConfiguration> builder)
    {
        builder.ToTable("product_tax_configurations", table =>
        {
            table.HasCheckConstraint("ck_product_tax_configurations_rate_or_exempt",
                "(is_tax_exempt AND gst_tax_rate_id IS NULL) OR (NOT is_tax_exempt AND gst_tax_rate_id IS NOT NULL)");
            table.HasCheckConstraint("ck_product_tax_configurations_hsn_sac",
                "hsn_sac_code IS NULL OR hsn_sac_code ~ '^[0-9]{4,8}$'");
        });
        builder.HasKey(x => x.ProductTaxConfigurationId);
        builder.Property(x => x.ProductTaxConfigurationId).ValueGeneratedNever();
        builder.Property(x => x.HsnSacCode).HasMaxLength(8);
        builder.HasOne<Shop>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.ShopId })
            .HasPrincipalKey(x => new { x.TenantId, x.ShopId })
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_product_tax_configurations_shop");
        builder.HasOne<Product>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.ProductId })
            .HasPrincipalKey(x => new { x.TenantId, x.ProductId })
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_product_tax_configurations_product");
        builder.HasOne<ProductSku>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.ProductId, x.ProductSkuId })
            .HasPrincipalKey(x => new { x.TenantId, x.ProductId, x.ProductSkuId })
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_product_tax_configurations_sku");
        builder.HasOne(x => x.GstTaxRate).WithMany()
            .HasForeignKey(x => new { x.TenantId, x.ShopId, x.GstTaxRateId })
            .HasPrincipalKey(x => new { x.TenantId, x.ShopId, x.GstTaxRateId })
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_product_tax_configurations_rate");
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.ProductId, x.ProductSkuId })
            .IsUnique().AreNullsDistinct(false)
            .HasDatabaseName("ux_product_tax_configurations_target");
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.ProductId })
            .HasDatabaseName("ix_product_tax_configurations_product");
    }
}
