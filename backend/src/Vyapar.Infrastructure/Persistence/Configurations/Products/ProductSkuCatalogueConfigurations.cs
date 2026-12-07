using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Vyapar.Domain.Entities.Products;
using Vyapar.Domain.Entities.Tenants;

namespace Vyapar.Infrastructure.Persistence.Configurations.Products;

public sealed class MeasurementUnitConfiguration : IEntityTypeConfiguration<MeasurementUnit>
{
    /// <summary>Fixed ids of seeded system units, for seeds and tests.</summary>
    public static class Ids
    {
        public static readonly Guid Kilogram = Guid.Parse("00000000-0000-0000-0000-000000003001");
        public static readonly Guid Gram = Guid.Parse("00000000-0000-0000-0000-000000003002");
        public static readonly Guid Quintal = Guid.Parse("00000000-0000-0000-0000-000000003003");
        public static readonly Guid Tonne = Guid.Parse("00000000-0000-0000-0000-000000003004");
        public static readonly Guid Litre = Guid.Parse("00000000-0000-0000-0000-000000003005");
        public static readonly Guid Millilitre = Guid.Parse("00000000-0000-0000-0000-000000003006");
        public static readonly Guid Piece = Guid.Parse("00000000-0000-0000-0000-000000003007");
        public static readonly Guid Packet = Guid.Parse("00000000-0000-0000-0000-000000003008");
        public static readonly Guid Box = Guid.Parse("00000000-0000-0000-0000-000000003009");
        public static readonly Guid Bag = Guid.Parse("00000000-0000-0000-0000-000000003010");
        public static readonly Guid Bottle = Guid.Parse("00000000-0000-0000-0000-000000003011");
        public static readonly Guid Dozen = Guid.Parse("00000000-0000-0000-0000-000000003012");
    }

    public void Configure(EntityTypeBuilder<MeasurementUnit> builder)
    {
        builder.ToTable("measurement_units", t => t.HasCheckConstraint("ck_measurement_units_category", "unit_category IN ('weight', 'volume', 'count', 'length')"));
        builder.HasKey(x => x.MeasurementUnitId);
        // Target for conversions: lets the database require both units of a conversion to share its category.
        builder.HasAlternateKey(x => new { x.MeasurementUnitId, x.UnitCategory });
        builder.Property(x => x.MeasurementUnitId).ValueGeneratedNever();
        builder.Property(x => x.UnitCode).HasMaxLength(20).IsRequired();
        builder.Property(x => x.UnitName).HasMaxLength(50).IsRequired();
        builder.Property(x => x.Symbol).HasMaxLength(20).IsRequired();
        builder.Property(x => x.UnitCategory).HasMaxLength(20).IsRequired();
        builder.Ignore(x => x.IsSystemUnit);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.TenantId, x.UnitCode }).IsUnique().AreNullsDistinct(false).HasDatabaseName("ux_measurement_units_tenant_id_unit_code");

        (Guid Id, string Code, string Name, string Symbol, string Category, bool Decimal)[] seed =
        [
            (Ids.Kilogram, "kg", "Kilogram", "kg", UnitCategories.Weight, true),
            (Ids.Gram, "g", "Gram", "g", UnitCategories.Weight, false),
            (Ids.Quintal, "q", "Quintal", "q", UnitCategories.Weight, true),
            (Ids.Tonne, "ton", "Tonne", "ton", UnitCategories.Weight, true),
            (Ids.Litre, "l", "Litre", "L", UnitCategories.Volume, true),
            (Ids.Millilitre, "ml", "Millilitre", "ml", UnitCategories.Volume, false),
            (Ids.Piece, "pcs", "Piece", "pcs", UnitCategories.Count, false),
            (Ids.Packet, "packet", "Packet", "pkt", UnitCategories.Count, false),
            (Ids.Box, "box", "Box", "box", UnitCategories.Count, false),
            (Ids.Bag, "bag", "Bag", "bag", UnitCategories.Count, false),
            (Ids.Bottle, "bottle", "Bottle", "btl", UnitCategories.Count, false),
            (Ids.Dozen, "dozen", "Dozen", "doz", UnitCategories.Count, false),
        ];
        builder.HasData(seed.Select((u, i) => new MeasurementUnit
        {
            MeasurementUnitId = u.Id,
            TenantId = null,
            UnitCode = u.Code,
            UnitName = u.Name,
            Symbol = u.Symbol,
            UnitCategory = u.Category,
            AllowsDecimal = u.Decimal,
            DisplayOrder = (i + 1) * 10,
            CreatedAt = DateTimeOffset.UnixEpoch,
            UpdatedAt = DateTimeOffset.UnixEpoch,
        }));
    }
}

public sealed class UnitConversionConfiguration : IEntityTypeConfiguration<UnitConversion>
{
    public void Configure(EntityTypeBuilder<UnitConversion> builder)
    {
        builder.ToTable("unit_conversions", t =>
        {
            t.HasCheckConstraint("ck_unit_conversions_factor_positive", "factor > 0");
            t.HasCheckConstraint("ck_unit_conversions_distinct_units", "from_unit_id <> to_unit_id");
        });
        builder.HasKey(x => x.UnitConversionId);
        builder.Property(x => x.UnitConversionId).ValueGeneratedNever();
        builder.Property(x => x.UnitCategory).HasMaxLength(20).IsRequired();
        builder.Property(x => x.Factor).HasPrecision(24, 10);
        builder.Ignore(x => x.IsSystemConversion);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<MeasurementUnit>().WithMany()
            .HasForeignKey(x => new { x.FromUnitId, x.UnitCategory })
            .HasPrincipalKey(x => new { x.MeasurementUnitId, x.UnitCategory })
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_unit_conversions_from_unit_same_category");
        builder.HasOne<MeasurementUnit>().WithMany()
            .HasForeignKey(x => new { x.ToUnitId, x.UnitCategory })
            .HasPrincipalKey(x => new { x.MeasurementUnitId, x.UnitCategory })
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_unit_conversions_to_unit_same_category");
        builder.HasIndex(x => new { x.TenantId, x.FromUnitId, x.ToUnitId }).IsUnique().AreNullsDistinct(false).HasDatabaseName("ux_unit_conversions_pair");

        (int Id, Guid From, Guid To, string Category, decimal Factor)[] seed =
        [
            (3101, MeasurementUnitConfiguration.Ids.Kilogram, MeasurementUnitConfiguration.Ids.Gram, UnitCategories.Weight, 1000m),
            (3102, MeasurementUnitConfiguration.Ids.Quintal, MeasurementUnitConfiguration.Ids.Kilogram, UnitCategories.Weight, 100m),
            (3103, MeasurementUnitConfiguration.Ids.Tonne, MeasurementUnitConfiguration.Ids.Kilogram, UnitCategories.Weight, 1000m),
            (3104, MeasurementUnitConfiguration.Ids.Litre, MeasurementUnitConfiguration.Ids.Millilitre, UnitCategories.Volume, 1000m),
            (3105, MeasurementUnitConfiguration.Ids.Dozen, MeasurementUnitConfiguration.Ids.Piece, UnitCategories.Count, 12m),
        ];
        builder.HasData(seed.Select(c => new UnitConversion
        {
            UnitConversionId = Guid.Parse($"00000000-0000-0000-0000-{c.Id:000000000000}"),
            TenantId = null,
            FromUnitId = c.From,
            ToUnitId = c.To,
            UnitCategory = c.Category,
            Factor = c.Factor,
            CreatedAt = DateTimeOffset.UnixEpoch,
        }));
    }
}

public sealed class ProductVariantConfiguration : IEntityTypeConfiguration<ProductVariant>
{
    public void Configure(EntityTypeBuilder<ProductVariant> builder)
    {
        builder.ToTable("product_variants");
        builder.HasKey(x => x.ProductVariantId);
        builder.HasAlternateKey(x => new { x.TenantId, x.ProductId, x.ProductVariantId });
        builder.Property(x => x.ProductVariantId).ValueGeneratedNever();
        builder.Property(x => x.VariantCode).HasMaxLength(20).IsRequired();
        builder.Property(x => x.VariantName).HasMaxLength(150).IsRequired();
        builder.Property(x => x.NormalizedName).HasMaxLength(150).IsRequired();
        builder.Property(x => x.Description).HasMaxLength(1000);
        builder.HasOne<Product>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.ProductId })
            .HasPrincipalKey(x => new { x.TenantId, x.ProductId })
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_product_variants_product");
        builder.HasIndex(x => new { x.TenantId, x.ProductId, x.VariantCode }).IsUnique().HasDatabaseName("ux_product_variants_product_code");
        builder.HasIndex(x => new { x.TenantId, x.ProductId, x.NormalizedName }).IsUnique().HasDatabaseName("ux_product_variants_product_name");
        builder.HasIndex(x => x.NormalizedName).HasMethod("gin").HasOperators("gin_trgm_ops").HasDatabaseName("ix_product_variants_normalized_name_trgm");
    }
}

public sealed class ProductVariantAttributeValueConfiguration : IEntityTypeConfiguration<ProductVariantAttributeValue>
{
    public void Configure(EntityTypeBuilder<ProductVariantAttributeValue> builder)
    {
        builder.ToTable("product_variant_attribute_values", t =>
            t.HasCheckConstraint("ck_product_variant_attribute_values_one_value", "(product_attribute_value_id IS NULL) <> (text_value IS NULL)"));
        builder.HasKey(x => x.ProductVariantAttributeValueId);
        builder.Property(x => x.ProductVariantAttributeValueId).ValueGeneratedNever();
        builder.Property(x => x.TextValue).HasMaxLength(200);
        builder.HasOne<ProductVariant>().WithMany(x => x.AttributeValues)
            .HasForeignKey(x => new { x.TenantId, x.ProductId, x.ProductVariantId })
            .HasPrincipalKey(x => new { x.TenantId, x.ProductId, x.ProductVariantId })
            .OnDelete(DeleteBehavior.Cascade)
            .HasConstraintName("fk_product_variant_attribute_values_variant");
        // The attribute must be assigned to the variant's product (Prompt 07 assignment).
        builder.HasOne<ProductAttributeAssignment>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.ProductId, x.ProductAttributeId })
            .HasPrincipalKey(x => new { x.TenantId, x.ProductId, x.ProductAttributeId })
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_product_variant_attribute_values_assignment");
        builder.HasOne(x => x.Attribute).WithMany()
            .HasForeignKey(x => new { x.TenantId, x.ProductAttributeId })
            .HasPrincipalKey(x => new { x.TenantId, x.ProductAttributeId })
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_product_variant_attribute_values_attribute");
        builder.HasOne(x => x.AttributeValue).WithMany()
            .HasForeignKey(x => new { x.TenantId, x.ProductAttributeId, x.ProductAttributeValueId })
            .HasPrincipalKey(x => new { x.TenantId, x.ProductAttributeId, x.ProductAttributeValueId })
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_product_variant_attribute_values_value");
        builder.HasIndex(x => new { x.TenantId, x.ProductVariantId, x.ProductAttributeId }).IsUnique().HasDatabaseName("ux_product_variant_attribute_values_variant_attribute");
        builder.HasIndex(x => new { x.TenantId, x.ProductId, x.ProductAttributeId }).HasDatabaseName("ix_product_variant_attribute_values_product_attribute");
        builder.HasIndex(x => new { x.TenantId, x.ProductAttributeId, x.ProductAttributeValueId }).HasDatabaseName("ix_product_variant_attribute_values_attribute_value");
    }
}

public sealed class ProductPackagingOptionConfiguration : IEntityTypeConfiguration<ProductPackagingOption>
{
    public void Configure(EntityTypeBuilder<ProductPackagingOption> builder)
    {
        builder.ToTable("product_packaging_options", t =>
        {
            t.HasCheckConstraint("ck_product_packaging_options_shape",
                "(packaging_type = 'loose' AND pack_quantity IS NULL AND pack_unit_id IS NULL AND inner_packaging_option_id IS NULL AND quantity_step > 0)"
                + " OR (packaging_type = 'fixed' AND pack_quantity > 0 AND quantity_step IS NULL AND ((pack_unit_id IS NULL) <> (inner_packaging_option_id IS NULL)))");
            t.HasCheckConstraint("ck_product_packaging_options_base_quantity", "base_quantity > 0");
            t.HasCheckConstraint("ck_product_packaging_options_not_own_inner", "inner_packaging_option_id IS NULL OR inner_packaging_option_id <> product_packaging_option_id");
        });
        builder.HasKey(x => x.ProductPackagingOptionId);
        builder.HasAlternateKey(x => new { x.TenantId, x.ProductId, x.ProductPackagingOptionId });
        builder.Property(x => x.ProductPackagingOptionId).ValueGeneratedNever();
        builder.Property(x => x.PackagingType).HasMaxLength(10).IsRequired();
        builder.Property(x => x.PackagingName).HasMaxLength(100).IsRequired();
        builder.Property(x => x.PackQuantity).HasPrecision(18, 4);
        builder.Property(x => x.QuantityStep).HasPrecision(18, 4);
        builder.Property(x => x.BaseQuantity).HasPrecision(24, 10);
        builder.Ignore(x => x.IsLoose);
        builder.HasOne(x => x.Product).WithMany()
            .HasForeignKey(x => new { x.TenantId, x.ProductId })
            .HasPrincipalKey(x => new { x.TenantId, x.ProductId })
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_product_packaging_options_product");
        builder.HasOne<ProductVariant>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.ProductId, x.ProductVariantId })
            .HasPrincipalKey(x => new { x.TenantId, x.ProductId, x.ProductVariantId })
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_product_packaging_options_variant");
        builder.HasOne(x => x.InnerPackagingOption).WithMany()
            .HasForeignKey(x => new { x.TenantId, x.ProductId, x.InnerPackagingOptionId })
            .HasPrincipalKey(x => new { x.TenantId, x.ProductId, x.ProductPackagingOptionId })
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_product_packaging_options_inner");
        builder.HasOne(x => x.SellingUnit).WithMany().HasForeignKey(x => x.SellingUnitId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.PackUnit).WithMany().HasForeignKey(x => x.PackUnitId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.TenantId, x.ProductId, x.ProductVariantId, x.PackagingName }).IsUnique().AreNullsDistinct(false).HasDatabaseName("ux_product_packaging_options_name");
    }
}

public sealed class ProductSkuConfiguration : IEntityTypeConfiguration<ProductSku>
{
    public void Configure(EntityTypeBuilder<ProductSku> builder)
    {
        builder.ToTable("product_skus", t =>
        {
            t.HasCheckConstraint("ck_product_skus_min_order_quantity", "min_order_quantity > 0");
            t.HasCheckConstraint("ck_product_skus_max_order_quantity", "max_order_quantity IS NULL OR max_order_quantity >= min_order_quantity");
        });
        builder.HasKey(x => x.ProductSkuId);
        builder.HasAlternateKey(x => new { x.TenantId, x.ProductSkuId }); // target for tenant-scoped price references
        builder.HasAlternateKey(x => new { x.TenantId, x.ProductId, x.ProductSkuId });
        builder.Property(x => x.ProductSkuId).ValueGeneratedNever();
        builder.Property(x => x.SkuCode).HasMaxLength(60).IsRequired();
        builder.Property(x => x.Barcode).HasMaxLength(48);
        builder.Property(x => x.MinOrderQuantity).HasPrecision(18, 4);
        builder.Property(x => x.MaxOrderQuantity).HasPrecision(18, 4);
        builder.HasOne(x => x.Product).WithMany()
            .HasForeignKey(x => new { x.TenantId, x.ProductId })
            .HasPrincipalKey(x => new { x.TenantId, x.ProductId })
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_product_skus_product");
        builder.HasOne(x => x.Variant).WithMany()
            .HasForeignKey(x => new { x.TenantId, x.ProductId, x.ProductVariantId })
            .HasPrincipalKey(x => new { x.TenantId, x.ProductId, x.ProductVariantId })
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_product_skus_variant");
        builder.HasOne(x => x.PackagingOption).WithMany()
            .HasForeignKey(x => new { x.TenantId, x.ProductId, x.ProductPackagingOptionId })
            .HasPrincipalKey(x => new { x.TenantId, x.ProductId, x.ProductPackagingOptionId })
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_product_skus_packaging");
        builder.HasIndex(x => new { x.TenantId, x.SkuCode }).IsUnique().HasDatabaseName("ux_product_skus_tenant_id_sku_code");
        builder.HasIndex(x => new { x.TenantId, x.Barcode }).IsUnique().HasFilter("barcode IS NOT NULL").HasDatabaseName("ux_product_skus_tenant_id_barcode");
        builder.HasIndex(x => new { x.TenantId, x.ProductId, x.ProductVariantId, x.ProductPackagingOptionId }).IsUnique().AreNullsDistinct(false).HasDatabaseName("ux_product_skus_combination");
        builder.HasIndex(x => x.SkuCode).HasMethod("gin").HasOperators("gin_trgm_ops").HasDatabaseName("ix_product_skus_sku_code_trgm");
    }
}
