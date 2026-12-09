using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Vyapar.Domain.Entities.Customers;
using Vyapar.Domain.Entities.Shops;
using Vyapar.Domain.Entities.Tenants;

namespace Vyapar.Infrastructure.Persistence.Configurations.Customers;

public sealed class CustomerTypeConfiguration : IEntityTypeConfiguration<CustomerType>
{
    public void Configure(EntityTypeBuilder<CustomerType> builder)
    {
        builder.ToTable("customer_types");
        builder.HasKey(x => x.CustomerTypeId);
        builder.Property(x => x.CustomerTypeId).ValueGeneratedNever();
        builder.Property(x => x.TypeCode).HasMaxLength(50).IsRequired();
        builder.Property(x => x.TypeName).HasMaxLength(100).IsRequired();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(x => new { x.TenantId, x.TypeCode }).IsUnique().AreNullsDistinct(false).HasDatabaseName("ux_customer_types_tenant_id_type_code");

        string[][] seed =
        [
            ["retail_customer", "Retail Customer"],
            ["wholesale_customer", "Wholesale Customer"],
            ["regular_customer", "Regular Customer"],
            ["distributor", "Distributor"],
            ["business_customer", "Business Customer"],
        ];
        builder.HasData(seed.Select((type, index) => new CustomerType
        {
            CustomerTypeId = Guid.Parse($"00000000-0000-0000-0000-{2001 + index:000000000000}"),
            TenantId = null,
            TypeCode = type[0],
            TypeName = type[1],
            SortOrder = (index + 1) * 10,
            CreatedAt = DateTimeOffset.UnixEpoch,
        }));
    }
}

public sealed class CustomerConfiguration : IEntityTypeConfiguration<Customer>
{
    public void Configure(EntityTypeBuilder<Customer> builder)
    {
        builder.ToTable("customers");
        builder.HasKey(x => x.CustomerId);
        builder.HasAlternateKey(x => new { x.TenantId, x.CustomerId });
        builder.Property(x => x.CustomerId).ValueGeneratedNever();
        builder.Property(x => x.CustomerCode).HasMaxLength(30).IsRequired();
        builder.Property(x => x.CustomerName).HasMaxLength(200).IsRequired();
        builder.Property(x => x.NormalizedName).HasMaxLength(200).IsRequired();
        builder.Property(x => x.MobileNumber).HasMaxLength(20).IsRequired();
        builder.Property(x => x.AlternateMobileNumber).HasMaxLength(20);
        builder.Property(x => x.WhatsAppNumber).HasColumnName("whatsapp_number").HasMaxLength(20);
        builder.Property(x => x.Email).HasMaxLength(200);
        builder.Property(x => x.CompanyName).HasMaxLength(200);
        builder.Property(x => x.Gstin).HasMaxLength(15);
        builder.Property(x => x.PanNumber).HasMaxLength(10);
        builder.Property(x => x.BillingAddressLine1).HasMaxLength(250).IsRequired();
        builder.Property(x => x.BillingAddressLine2).HasMaxLength(250);
        builder.Property(x => x.City).HasMaxLength(100).IsRequired();
        builder.Property(x => x.State).HasMaxLength(100).IsRequired();
        builder.Property(x => x.Country).HasMaxLength(100).IsRequired();
        builder.Property(x => x.PinCode).HasMaxLength(10).IsRequired();
        builder.Property(x => x.Notes).HasMaxLength(2000);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.CustomerType).WithMany().HasForeignKey(x => x.CustomerTypeId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.TenantId, x.CustomerCode }).IsUnique().HasDatabaseName("ux_customers_tenant_id_customer_code");
        builder.HasIndex(x => new { x.TenantId, x.MobileNumber }).HasDatabaseName("ix_customers_tenant_id_mobile_number");
        builder.HasIndex(x => new { x.TenantId, x.AlternateMobileNumber }).HasFilter("alternate_mobile_number IS NOT NULL").HasDatabaseName("ix_customers_tenant_id_alternate_mobile_number");
        builder.HasIndex(x => new { x.TenantId, x.WhatsAppNumber }).HasFilter("whatsapp_number IS NOT NULL").HasDatabaseName("ix_customers_tenant_id_whatsapp_number");
        builder.HasIndex(x => new { x.TenantId, x.Gstin }).HasFilter("gstin IS NOT NULL").HasDatabaseName("ix_customers_tenant_id_gstin");
        builder.HasIndex(x => new { x.TenantId, x.NormalizedName }).HasDatabaseName("ix_customers_tenant_id_normalized_name");
        builder.HasIndex(x => x.NormalizedName).HasMethod("gin").HasOperators("gin_trgm_ops").HasDatabaseName("ix_customers_normalized_name_trgm");
        builder.HasIndex(x => new { x.TenantId, x.CustomerTypeId, x.IsActive }).HasDatabaseName("ix_customers_tenant_id_type_active");
    }
}

public sealed class CustomerAddressConfiguration : IEntityTypeConfiguration<CustomerAddress>
{
    public void Configure(EntityTypeBuilder<CustomerAddress> builder)
    {
        builder.ToTable("customer_addresses");
        builder.HasKey(x => x.CustomerAddressId);
        builder.Property(x => x.CustomerAddressId).ValueGeneratedNever();
        builder.Property(x => x.Label).HasMaxLength(50);
        builder.Property(x => x.ContactName).HasMaxLength(200);
        builder.Property(x => x.ContactPhone).HasMaxLength(20);
        builder.Property(x => x.AddressLine1).HasMaxLength(250).IsRequired();
        builder.Property(x => x.AddressLine2).HasMaxLength(250);
        builder.Property(x => x.Landmark).HasMaxLength(150);
        builder.Property(x => x.City).HasMaxLength(100).IsRequired();
        builder.Property(x => x.State).HasMaxLength(100).IsRequired();
        builder.Property(x => x.Country).HasMaxLength(100).IsRequired();
        builder.Property(x => x.PinCode).HasMaxLength(10).IsRequired();

        // Composite FK: an address can only belong to a customer of the same tenant.
        builder.HasOne(x => x.Customer).WithMany(x => x.Addresses)
            .HasForeignKey(x => new { x.TenantId, x.CustomerId })
            .HasPrincipalKey(x => new { x.TenantId, x.CustomerId })
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(x => new { x.TenantId, x.CustomerId }, "ix_customer_addresses_tenant_id_customer_id");
        builder.HasIndex(x => new { x.TenantId, x.CustomerId }, "ux_customer_addresses_default_per_customer").IsUnique().HasFilter("is_default");
    }
}

public sealed class CustomerCreditSettingConfiguration : IEntityTypeConfiguration<CustomerCreditSetting>
{
    public void Configure(EntityTypeBuilder<CustomerCreditSetting> builder)
    {
        builder.ToTable("customer_credit_settings", table =>
        {
            table.HasCheckConstraint("ck_customer_credit_settings_credit_limit", "credit_limit >= 0");
            table.HasCheckConstraint("ck_customer_credit_settings_payment_due_days", "payment_due_days BETWEEN 0 AND 365");
        });
        builder.HasKey(x => x.CustomerCreditSettingId);
        builder.Property(x => x.CustomerCreditSettingId).ValueGeneratedNever();
        builder.Property(x => x.CreditLimit).HasPrecision(18, 2);
        builder.Property(x => x.CreditNotes).HasMaxLength(1000);
        builder.HasOne(x => x.Customer).WithOne(x => x.CreditSetting)
            .HasForeignKey<CustomerCreditSetting>(x => new { x.TenantId, x.CustomerId })
            .HasPrincipalKey<Customer>(x => new { x.TenantId, x.CustomerId })
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(x => new { x.TenantId, x.CustomerId }).IsUnique().HasDatabaseName("ux_customer_credit_settings_tenant_id_customer_id");
    }
}

public sealed class CustomerShopMappingConfiguration : IEntityTypeConfiguration<CustomerShopMapping>
{
    public void Configure(EntityTypeBuilder<CustomerShopMapping> builder)
    {
        builder.ToTable("customer_shop_mappings");
        builder.HasKey(x => x.CustomerShopMappingId);
        builder.Property(x => x.CustomerShopMappingId).ValueGeneratedNever();
        builder.HasOne(x => x.Customer).WithMany(x => x.ShopMappings)
            .HasForeignKey(x => new { x.TenantId, x.CustomerId })
            .HasPrincipalKey(x => new { x.TenantId, x.CustomerId })
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Shop>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.ShopId })
            .HasPrincipalKey(x => new { x.TenantId, x.ShopId })
            .OnDelete(DeleteBehavior.Restrict);
        // Unique key, also the target of shop-scoped customer pricing (a customer must be linked to the shop).
        builder.HasAlternateKey(x => new { x.TenantId, x.CustomerId, x.ShopId }).HasName("ux_customer_shop_mappings_customer_shop");
        builder.HasIndex(x => new { x.TenantId, x.ShopId }).HasDatabaseName("ix_customer_shop_mappings_tenant_id_shop_id");
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.CreatedAt }).HasDatabaseName("ix_customer_shop_mappings_tenant_id_shop_id_created_at");
    }
}

public sealed class CustomerCodeSequenceConfiguration : IEntityTypeConfiguration<CustomerCodeSequence>
{
    public void Configure(EntityTypeBuilder<CustomerCodeSequence> builder)
    {
        builder.ToTable("customer_code_sequences", table => table.HasCheckConstraint("ck_customer_code_sequences_last_value", "last_value >= 0"));
        builder.HasKey(x => x.TenantId);
        builder.Property(x => x.TenantId).ValueGeneratedNever();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Cascade);
    }
}
