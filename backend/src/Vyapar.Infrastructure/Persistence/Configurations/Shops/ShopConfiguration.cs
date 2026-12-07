using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Vyapar.Domain.Entities.Shops;

namespace Vyapar.Infrastructure.Persistence.Configurations.Shops;

public sealed class ShopConfiguration : IEntityTypeConfiguration<Shop>
{
    public void Configure(EntityTypeBuilder<Shop> builder)
    {
        builder.ToTable("shops");
        builder.HasKey(x => x.ShopId);
        builder.HasAlternateKey(x => new { x.TenantId, x.ShopId });
        builder.Property(x => x.ShopId).ValueGeneratedNever();
        builder.Property(x => x.ShopName).HasMaxLength(200).IsRequired();
        builder.Property(x => x.LegalBusinessName).HasMaxLength(200);
        builder.Property(x => x.ShopCode).HasMaxLength(50);
        builder.Property(x => x.ShopType).HasMaxLength(50);
        builder.Property(x => x.OwnerName).HasMaxLength(200);
        builder.Property(x => x.PhoneNumber).HasMaxLength(20);
        builder.Property(x => x.Email).HasMaxLength(200);
        builder.Property(x => x.GstNumber).HasMaxLength(20);
        builder.Property(x => x.PanNumber).HasMaxLength(10);
        builder.Property(x => x.City).HasMaxLength(100);
        builder.Property(x => x.State).HasMaxLength(100);
        builder.Property(x => x.Pincode).HasMaxLength(20);
        builder.Property(x => x.Country).HasMaxLength(100);
        builder.Property(x => x.LogoStorageKey).HasMaxLength(500);
        builder.Property(x => x.Description).HasMaxLength(1000);
        builder.HasOne(x => x.Tenant).WithMany(x => x.Shops).HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => x.TenantId).IsUnique().HasFilter("is_default").HasDatabaseName("ux_shops_default_per_tenant");
        builder.HasIndex(x => new { x.TenantId, x.ShopCode }).IsUnique().HasFilter("shop_code IS NOT NULL");
        builder.HasIndex(x => new { x.TenantId, x.IsActive }).HasDatabaseName("ix_shops_tenant_id_is_active");
        builder.ToTable(table => table.HasCheckConstraint("ck_shops_default_is_active", "NOT is_default OR is_active"));
    }
}
