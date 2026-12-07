using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Vyapar.Domain.Entities.Products;
using Vyapar.Domain.Entities.Tenants;

namespace Vyapar.Infrastructure.Persistence.Configurations.Products;

public sealed class ProductCategoryConfiguration : IEntityTypeConfiguration<ProductCategory>
{
    public void Configure(EntityTypeBuilder<ProductCategory> builder)
    {
        builder.ToTable("product_categories", t =>
            t.HasCheckConstraint("ck_product_categories_not_own_parent", "parent_category_id IS NULL OR parent_category_id <> product_category_id"));
        builder.HasKey(x => x.ProductCategoryId);
        builder.HasAlternateKey(x => new { x.TenantId, x.ProductCategoryId });
        builder.Property(x => x.ProductCategoryId).ValueGeneratedNever();
        builder.Property(x => x.CategoryCode).HasMaxLength(40).IsRequired();
        builder.Property(x => x.CategoryName).HasMaxLength(150).IsRequired();
        builder.Property(x => x.NormalizedName).HasMaxLength(150).IsRequired();
        builder.Property(x => x.Description).HasMaxLength(1000);
        builder.Property(x => x.ImageStorageKey).HasMaxLength(500);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);

        // Composite self-reference: a parent must belong to the same business. Restrict: categories with
        // subcategories cannot be deleted.
        builder.HasOne<ProductCategory>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.ParentCategoryId })
            .HasPrincipalKey(x => new { x.TenantId, x.ProductCategoryId })
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_product_categories_parent");

        builder.HasIndex(x => new { x.TenantId, x.CategoryCode }).IsUnique().HasDatabaseName("ux_product_categories_tenant_id_category_code");
        builder.HasIndex(x => new { x.TenantId, x.ParentCategoryId, x.NormalizedName }).IsUnique().AreNullsDistinct(false).HasDatabaseName("ux_product_categories_sibling_name");
        builder.HasIndex(x => new { x.TenantId, x.ParentCategoryId, x.DisplayOrder }).HasDatabaseName("ix_product_categories_tenant_id_parent_order");
    }
}

public sealed class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> builder)
    {
        builder.ToTable("products");
        builder.HasKey(x => x.ProductId);
        builder.HasAlternateKey(x => new { x.TenantId, x.ProductId });
        builder.Property(x => x.ProductId).ValueGeneratedNever();
        builder.Property(x => x.ProductCode).HasMaxLength(40).IsRequired();
        builder.Property(x => x.ProductName).HasMaxLength(200).IsRequired();
        builder.Property(x => x.NormalizedName).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Brand).HasMaxLength(100);
        builder.Property(x => x.Description).HasMaxLength(2000);
        builder.Property(x => x.ImageStorageKey).HasMaxLength(500);
        builder.Property(x => x.Barcode).HasMaxLength(48);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.Category).WithMany()
            .HasForeignKey(x => new { x.TenantId, x.ProductCategoryId })
            .HasPrincipalKey(x => new { x.TenantId, x.ProductCategoryId })
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_products_category");

        builder.HasIndex(x => new { x.TenantId, x.ProductCode }).IsUnique().HasDatabaseName("ux_products_tenant_id_product_code");
        builder.HasIndex(x => new { x.TenantId, x.Barcode }).IsUnique().HasFilter("barcode IS NOT NULL").HasDatabaseName("ux_products_tenant_id_barcode");
        builder.HasOne(x => x.BaseUnit).WithMany().HasForeignKey(x => x.BaseUnitId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.TenantId, x.ProductCategoryId, x.IsActive }).HasDatabaseName("ix_products_tenant_id_category_active");
        builder.HasIndex(x => new { x.TenantId, x.NormalizedName }).HasDatabaseName("ix_products_tenant_id_normalized_name");
        builder.HasIndex(x => new { x.TenantId, x.CreatedAt }).HasDatabaseName("ix_products_tenant_id_created_at");
        // Trigram indexes make contains-search (ILIKE '%term%') on name and code fast in large catalogues.
        builder.HasIndex(x => x.NormalizedName).HasMethod("gin").HasOperators("gin_trgm_ops").HasDatabaseName("ix_products_normalized_name_trgm");
        builder.HasIndex(x => x.ProductCode).HasMethod("gin").HasOperators("gin_trgm_ops").HasDatabaseName("ix_products_product_code_trgm");
    }
}

public sealed class ProductCodeSequenceConfiguration : IEntityTypeConfiguration<ProductCodeSequence>
{
    public void Configure(EntityTypeBuilder<ProductCodeSequence> builder)
    {
        builder.ToTable("product_code_sequences");
        builder.HasKey(x => x.TenantId);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class ProductAttributeConfiguration : IEntityTypeConfiguration<ProductAttribute>
{
    public void Configure(EntityTypeBuilder<ProductAttribute> builder)
    {
        builder.ToTable("product_attributes", t => t.HasCheckConstraint("ck_product_attributes_data_type", "data_type IN ('text', 'list')"));
        builder.HasKey(x => x.ProductAttributeId);
        builder.HasAlternateKey(x => new { x.TenantId, x.ProductAttributeId });
        builder.Property(x => x.ProductAttributeId).ValueGeneratedNever();
        builder.Property(x => x.AttributeCode).HasMaxLength(50).IsRequired();
        builder.Property(x => x.AttributeName).HasMaxLength(100).IsRequired();
        builder.Property(x => x.Description).HasMaxLength(500);
        builder.Property(x => x.DataType).HasMaxLength(10).IsRequired();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(x => x.Values).WithOne()
            .HasForeignKey(x => new { x.TenantId, x.ProductAttributeId })
            .HasPrincipalKey(x => new { x.TenantId, x.ProductAttributeId })
            .OnDelete(DeleteBehavior.Cascade)
            .HasConstraintName("fk_product_attribute_values_attribute");
        builder.HasIndex(x => new { x.TenantId, x.AttributeCode }).IsUnique().HasDatabaseName("ux_product_attributes_tenant_id_attribute_code");
    }
}

public sealed class ProductAttributeValueConfiguration : IEntityTypeConfiguration<ProductAttributeValue>
{
    public void Configure(EntityTypeBuilder<ProductAttributeValue> builder)
    {
        builder.ToTable("product_attribute_values");
        builder.HasKey(x => x.ProductAttributeValueId);
        // Target for assignments: guarantees an assigned value belongs to the assigned attribute and business.
        builder.HasAlternateKey(x => new { x.TenantId, x.ProductAttributeId, x.ProductAttributeValueId });
        builder.Property(x => x.ProductAttributeValueId).ValueGeneratedNever();
        builder.Property(x => x.Value).HasMaxLength(100).IsRequired();
        builder.Property(x => x.NormalizedValue).HasMaxLength(100).IsRequired();
        builder.HasIndex(x => new { x.TenantId, x.ProductAttributeId, x.NormalizedValue }).IsUnique().HasDatabaseName("ux_product_attribute_values_attribute_value");
    }
}

public sealed class ProductAttributeAssignmentConfiguration : IEntityTypeConfiguration<ProductAttributeAssignment>
{
    public void Configure(EntityTypeBuilder<ProductAttributeAssignment> builder)
    {
        builder.ToTable("product_attribute_assignments", t =>
            t.HasCheckConstraint("ck_product_attribute_assignments_single_value", "product_attribute_value_id IS NULL OR text_value IS NULL"));
        builder.HasKey(x => x.ProductAttributeAssignmentId);
        builder.Property(x => x.ProductAttributeAssignmentId).ValueGeneratedNever();
        builder.Property(x => x.TextValue).HasMaxLength(200);
        builder.HasOne<Product>().WithMany(x => x.AttributeAssignments)
            .HasForeignKey(x => new { x.TenantId, x.ProductId })
            .HasPrincipalKey(x => new { x.TenantId, x.ProductId })
            .OnDelete(DeleteBehavior.Cascade)
            .HasConstraintName("fk_product_attribute_assignments_product");
        builder.HasOne(x => x.Attribute).WithMany()
            .HasForeignKey(x => new { x.TenantId, x.ProductAttributeId })
            .HasPrincipalKey(x => new { x.TenantId, x.ProductAttributeId })
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_product_attribute_assignments_attribute");
        builder.HasOne(x => x.AttributeValue).WithMany()
            .HasForeignKey(x => new { x.TenantId, x.ProductAttributeId, x.ProductAttributeValueId })
            .HasPrincipalKey(x => new { x.TenantId, x.ProductAttributeId, x.ProductAttributeValueId })
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_product_attribute_assignments_value");
        // Unique key, also the target of variant attribute values (an attribute must be assigned before variants use it).
        builder.HasAlternateKey(x => new { x.TenantId, x.ProductId, x.ProductAttributeId }).HasName("ux_product_attribute_assignments_product_attribute");
        builder.HasIndex(x => new { x.TenantId, x.ProductAttributeId, x.ProductAttributeValueId }).HasDatabaseName("ix_product_attribute_assignments_attribute_value");
    }
}
