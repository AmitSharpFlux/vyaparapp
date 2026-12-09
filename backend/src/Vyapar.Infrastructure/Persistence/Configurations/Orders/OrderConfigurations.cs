using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Vyapar.Domain.Entities.Customers;
using Vyapar.Domain.Entities.Orders;
using Vyapar.Domain.Entities.Products;
using Vyapar.Domain.Entities.Shops;
using Vyapar.Domain.Entities.Tenants;

namespace Vyapar.Infrastructure.Persistence.Configurations.Orders;

public sealed class OrderConfiguration : IEntityTypeConfiguration<Order>
{
    public void Configure(EntityTypeBuilder<Order> builder)
    {
        builder.ToTable("orders", table =>
        {
            table.HasCheckConstraint("ck_orders_status", "status IN ('draft','pending_confirmation','confirmed','processing','ready_for_collection','completed','cancelled')");
            table.HasCheckConstraint("ck_orders_fulfillment_type", "fulfillment_type IN ('delivery','collection')");
            table.HasCheckConstraint("ck_orders_payment_status", "payment_status IN ('unpaid','partially_paid','paid','refunded')");
            table.HasCheckConstraint("ck_orders_amounts", "subtotal >= 0 AND discount_amount >= 0 AND taxable_amount >= 0 AND tax_amount >= 0 AND grand_total >= 0");
        });
        builder.HasKey(x => x.OrderId);
        builder.HasAlternateKey(x => new { x.TenantId, x.ShopId, x.OrderId });
        builder.HasIndex(x => new { x.TenantId, x.ClientDraftId }).IsUnique().HasFilter("client_draft_id IS NOT NULL").HasDatabaseName("ux_orders_client_draft");
        builder.Property(x => x.OrderId).ValueGeneratedNever();
        builder.Property(x => x.OrderNumber).HasMaxLength(40).IsRequired();
        builder.Property(x => x.Status).HasMaxLength(30).IsRequired();
        builder.Property(x => x.FulfillmentType).HasMaxLength(20).IsRequired();
        builder.Property(x => x.PaymentStatus).HasMaxLength(30).IsRequired();
        builder.Property(x => x.DeliveryAddressSnapshot).HasColumnType("jsonb");
        builder.Property(x => x.PlaceOfSupplyState).HasMaxLength(100);
        builder.Property(x => x.CancellationReason).HasMaxLength(1000);
        builder.Property(x => x.RemainingCloseReason).HasMaxLength(1000);
        builder.Property(x => x.Subtotal).HasPrecision(18, 2);
        builder.Property(x => x.DiscountAmount).HasPrecision(18, 2);
        builder.Property(x => x.TaxableAmount).HasPrecision(18, 2);
        builder.Property(x => x.TaxAmount).HasPrecision(18, 2);
        builder.Property(x => x.GrandTotal).HasPrecision(18, 2);
        builder.HasOne<Shop>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.ShopId })
            .HasPrincipalKey(x => new { x.TenantId, x.ShopId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CustomerShopMapping>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.CustomerId, x.ShopId })
            .HasPrincipalKey(x => new { x.TenantId, x.CustomerId, x.ShopId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.OrderNumber }).IsUnique();
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.Status, x.CreatedAt });
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.CustomerId, x.CreatedAt });
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.CreatedAt });
    }
}

public sealed class OrderItemConfiguration : IEntityTypeConfiguration<OrderItem>
{
    public void Configure(EntityTypeBuilder<OrderItem> builder)
    {
        builder.ToTable("order_items", table =>
        {
            table.HasCheckConstraint("ck_order_items_quantity", "quantity > 0");
            table.HasCheckConstraint("ck_order_items_amounts", "base_unit_price >= 0 AND unit_price >= 0 AND discount_amount >= 0 AND taxable_amount >= 0 AND tax_amount >= 0 AND final_line_amount >= 0");
        });
        builder.HasKey(x => x.OrderItemId);
        builder.HasAlternateKey(x => new { x.TenantId, x.ShopId, x.OrderId, x.OrderItemId });
        builder.Property(x => x.OrderItemId).ValueGeneratedNever();
        builder.Property(x => x.ProductNameSnapshot).HasMaxLength(200).IsRequired();
        builder.Property(x => x.SkuCodeSnapshot).HasMaxLength(100).IsRequired();
        builder.Property(x => x.VariantSnapshot).HasMaxLength(300);
        builder.Property(x => x.PackagingSnapshot).HasMaxLength(300);
        builder.Property(x => x.UnitNameSnapshot).HasMaxLength(50).IsRequired();
        builder.Property(x => x.Quantity).HasPrecision(18, 4);
        builder.Property(x => x.BaseUnitPrice).HasPrecision(18, 2);
        builder.Property(x => x.UnitPrice).HasPrecision(18, 2);
        builder.Property(x => x.OverrideUnitPrice).HasPrecision(18, 2);
        builder.Property(x => x.ManualDiscountPercent).HasPrecision(5, 2);
        builder.Property(x => x.AdjustmentReason).HasMaxLength(500);
        builder.Property(x => x.DiscountAmount).HasPrecision(18, 2);
        builder.Property(x => x.TaxableAmount).HasPrecision(18, 2);
        builder.Property(x => x.CgstAmount).HasPrecision(18, 2);
        builder.Property(x => x.SgstAmount).HasPrecision(18, 2);
        builder.Property(x => x.IgstAmount).HasPrecision(18, 2);
        builder.Property(x => x.TaxAmount).HasPrecision(18, 2);
        builder.Property(x => x.FinalLineAmount).HasPrecision(18, 2);
        builder.Property(x => x.PricingSource).HasMaxLength(50);
        builder.Property(x => x.PriceSnapshotJson).HasColumnType("jsonb");
        builder.Property(x => x.TaxSnapshotJson).HasColumnType("jsonb");
        builder.HasOne(x => x.Order).WithMany(x => x.Items)
            .HasForeignKey(x => new { x.TenantId, x.ShopId, x.OrderId })
            .HasPrincipalKey(x => new { x.TenantId, x.ShopId, x.OrderId })
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<ProductSku>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.ProductId, x.ProductSkuId })
            .HasPrincipalKey(x => new { x.TenantId, x.ProductId, x.ProductSkuId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.OrderId });
        builder.HasIndex(x => new { x.TenantId, x.ProductSkuId });
    }
}

public sealed class OrderStatusHistoryConfiguration : IEntityTypeConfiguration<OrderStatusHistory>
{
    public void Configure(EntityTypeBuilder<OrderStatusHistory> builder)
    {
        builder.ToTable("order_status_history", table =>
        {
            table.HasCheckConstraint("ck_order_status_history_new_status",
                "new_status IN ('draft','pending_confirmation','confirmed','processing','ready_for_collection','completed','cancelled')");
            table.HasCheckConstraint("ck_order_status_history_previous_status",
                "previous_status IS NULL OR previous_status IN ('draft','pending_confirmation','confirmed','processing','ready_for_collection','completed','cancelled')");
        });
        builder.HasKey(x => x.OrderStatusHistoryId);
        builder.Property(x => x.OrderStatusHistoryId).ValueGeneratedNever();
        builder.Property(x => x.PreviousStatus).HasMaxLength(30);
        builder.Property(x => x.NewStatus).HasMaxLength(30).IsRequired();
        builder.Property(x => x.Remark).HasMaxLength(1000);
        builder.HasOne<Order>().WithMany(x => x.StatusHistory)
            .HasForeignKey(x => new { x.TenantId, x.ShopId, x.OrderId })
            .HasPrincipalKey(x => new { x.TenantId, x.ShopId, x.OrderId })
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.OrderId, x.ChangedAt });
    }
}

public sealed class OrderNoteConfiguration : IEntityTypeConfiguration<OrderNote>
{
    public void Configure(EntityTypeBuilder<OrderNote> builder)
    {
        builder.ToTable("order_notes");
        builder.HasKey(x => x.OrderNoteId);
        builder.Property(x => x.OrderNoteId).ValueGeneratedNever();
        builder.Property(x => x.Note).HasMaxLength(2000).IsRequired();
        builder.HasOne<Order>().WithMany(x => x.Notes)
            .HasForeignKey(x => new { x.TenantId, x.ShopId, x.OrderId })
            .HasPrincipalKey(x => new { x.TenantId, x.ShopId, x.OrderId })
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.OrderId, x.CreatedAt });
    }
}

public sealed class OrderPriceAdjustmentConfiguration : IEntityTypeConfiguration<OrderPriceAdjustment>
{
    public void Configure(EntityTypeBuilder<OrderPriceAdjustment> builder)
    {
        builder.ToTable("order_price_adjustments", table =>
        {
            table.HasCheckConstraint("ck_order_price_adjustments_type", "adjustment_type IN ('manual_discount','price_override')");
            table.HasCheckConstraint("ck_order_price_adjustments_amount", "amount >= 0");
        });
        builder.HasKey(x => x.OrderPriceAdjustmentId);
        builder.Property(x => x.OrderPriceAdjustmentId).ValueGeneratedNever();
        builder.Property(x => x.AdjustmentType).HasMaxLength(30).IsRequired();
        builder.Property(x => x.Amount).HasPrecision(18, 2);
        builder.Property(x => x.Reason).HasMaxLength(500).IsRequired();
        builder.HasOne<Order>().WithMany(x => x.PriceAdjustments)
            .HasForeignKey(x => new { x.TenantId, x.ShopId, x.OrderId })
            .HasPrincipalKey(x => new { x.TenantId, x.ShopId, x.OrderId })
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<OrderItem>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.ShopId, x.OrderId, x.OrderItemId })
            .HasPrincipalKey(x => new { x.TenantId, x.ShopId, x.OrderId, x.OrderItemId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.OrderId });
    }
}

public sealed class OrderNumberSequenceConfiguration : IEntityTypeConfiguration<OrderNumberSequence>
{
    public void Configure(EntityTypeBuilder<OrderNumberSequence> builder)
    {
        builder.ToTable("order_number_sequences", table =>
            table.HasCheckConstraint("ck_order_number_sequences_last_value", "last_value >= 0"));
        builder.HasKey(x => new { x.TenantId, x.ShopId });
        builder.HasOne<Shop>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.ShopId })
            .HasPrincipalKey(x => new { x.TenantId, x.ShopId })
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class OrderFulfillmentConfiguration : IEntityTypeConfiguration<OrderFulfillment>
{
    public void Configure(EntityTypeBuilder<OrderFulfillment> builder)
    {
        builder.ToTable("order_fulfillments", table =>
        {
            table.HasCheckConstraint("ck_order_fulfillments_number", "fulfillment_number > 0");
            table.HasCheckConstraint("ck_order_fulfillments_type", "fulfillment_type IN ('collection','delivery')");
            table.HasCheckConstraint("ck_order_fulfillments_status",
                "status IN ('pending','scheduled','in_progress','partially_completed','completed','cancelled')");
        });
        builder.HasKey(x => x.OrderFulfillmentId);
        builder.HasAlternateKey(x => new { x.TenantId, x.ShopId, x.OrderId, x.OrderFulfillmentId });
        builder.Property(x => x.OrderFulfillmentId).ValueGeneratedNever();
        builder.Property(x => x.FulfillmentType).HasMaxLength(20).IsRequired();
        builder.Property(x => x.Status).HasMaxLength(30).IsRequired();
        builder.Property(x => x.Notes).HasMaxLength(2000);
        builder.Property(x => x.CancellationReason).HasMaxLength(1000);
        builder.HasOne(x => x.Order).WithMany(x => x.Fulfillments)
            .HasForeignKey(x => new { x.TenantId, x.ShopId, x.OrderId })
            .HasPrincipalKey(x => new { x.TenantId, x.ShopId, x.OrderId })
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.OrderId, x.FulfillmentNumber }).IsUnique();
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.OrderId, x.Status, x.ScheduledDate });
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.Status });
    }
}

public sealed class OrderFulfillmentItemConfiguration : IEntityTypeConfiguration<OrderFulfillmentItem>
{
    public void Configure(EntityTypeBuilder<OrderFulfillmentItem> builder)
    {
        builder.ToTable("order_fulfillment_items", table =>
        {
            table.HasCheckConstraint("ck_order_fulfillment_items_quantities",
                "planned_quantity > 0 AND fulfilled_quantity >= 0 AND fulfilled_quantity <= planned_quantity");
            table.HasCheckConstraint("ck_order_fulfillment_items_unit_price", "unit_price >= 0");
        });
        builder.HasKey(x => x.OrderFulfillmentItemId);
        builder.Property(x => x.OrderFulfillmentItemId).ValueGeneratedNever();
        builder.Property(x => x.PlannedQuantity).HasPrecision(18, 4);
        builder.Property(x => x.FulfilledQuantity).HasPrecision(18, 4);
        builder.Property(x => x.UnitPrice).HasPrecision(18, 2);
        builder.Property(x => x.PriceSnapshotJson).HasColumnType("jsonb");
        builder.Property(x => x.TaxSnapshotJson).HasColumnType("jsonb");
        builder.HasOne(x => x.Fulfillment).WithMany(x => x.Items)
            .HasForeignKey(x => new { x.TenantId, x.ShopId, x.OrderId, x.OrderFulfillmentId })
            .HasPrincipalKey(x => new { x.TenantId, x.ShopId, x.OrderId, x.OrderFulfillmentId })
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(x => x.OrderItem).WithMany(x => x.FulfillmentItems)
            .HasForeignKey(x => new { x.TenantId, x.ShopId, x.OrderId, x.OrderItemId })
            .HasPrincipalKey(x => new { x.TenantId, x.ShopId, x.OrderId, x.OrderItemId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.OrderId, x.OrderFulfillmentId, x.OrderItemId }).IsUnique();
    }
}

public sealed class BulkOrderAmendmentConfiguration : IEntityTypeConfiguration<BulkOrderAmendment>
{
    public void Configure(EntityTypeBuilder<BulkOrderAmendment> builder)
    {
        builder.ToTable("bulk_order_amendments", table =>
            table.HasCheckConstraint("ck_bulk_order_amendments_status", "status IN ('requested','approved','rejected')"));
        builder.HasKey(x => x.BulkOrderAmendmentId);
        builder.HasAlternateKey(x => new { x.TenantId, x.ShopId, x.OrderId, x.BulkOrderAmendmentId });
        builder.Property(x => x.BulkOrderAmendmentId).ValueGeneratedNever();
        builder.Property(x => x.Status).HasMaxLength(20).IsRequired();
        builder.Property(x => x.Reason).HasMaxLength(1000).IsRequired();
        builder.Property(x => x.ReviewRemark).HasMaxLength(1000);
        builder.HasOne(x => x.Order).WithMany(x => x.BulkAmendments)
            .HasForeignKey(x => new { x.TenantId, x.ShopId, x.OrderId })
            .HasPrincipalKey(x => new { x.TenantId, x.ShopId, x.OrderId })
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.OrderId, x.RequestedAt });
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.OrderId })
            .IsUnique()
            .HasFilter("status = 'requested'");
    }
}

public sealed class BulkOrderAmendmentItemConfiguration : IEntityTypeConfiguration<BulkOrderAmendmentItem>
{
    public void Configure(EntityTypeBuilder<BulkOrderAmendmentItem> builder)
    {
        builder.ToTable("bulk_order_amendment_items", table =>
        {
            table.HasCheckConstraint("ck_bulk_order_amendment_items_quantities",
                "previous_quantity > 0 AND (requested_quantity IS NULL OR requested_quantity > 0)");
            table.HasCheckConstraint("ck_bulk_order_amendment_items_prices",
                "previous_unit_price >= 0 AND (requested_unit_price IS NULL OR requested_unit_price >= 0)");
            table.HasCheckConstraint("ck_bulk_order_amendment_items_change",
                "requested_quantity IS NOT NULL OR requested_unit_price IS NOT NULL");
        });
        builder.HasKey(x => x.BulkOrderAmendmentItemId);
        builder.Property(x => x.BulkOrderAmendmentItemId).ValueGeneratedNever();
        builder.Property(x => x.PreviousQuantity).HasPrecision(18, 4);
        builder.Property(x => x.RequestedQuantity).HasPrecision(18, 4);
        builder.Property(x => x.PreviousUnitPrice).HasPrecision(18, 2);
        builder.Property(x => x.RequestedUnitPrice).HasPrecision(18, 2);
        builder.Property(x => x.PreviousSnapshotJson).HasColumnType("jsonb").IsRequired();
        builder.Property(x => x.ApprovedSnapshotJson).HasColumnType("jsonb");
        builder.HasOne(x => x.Amendment).WithMany(x => x.Items)
            .HasForeignKey(x => new { x.TenantId, x.ShopId, x.OrderId, x.BulkOrderAmendmentId })
            .HasPrincipalKey(x => new { x.TenantId, x.ShopId, x.OrderId, x.BulkOrderAmendmentId })
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(x => x.OrderItem).WithMany(x => x.BulkAmendmentItems)
            .HasForeignKey(x => new { x.TenantId, x.ShopId, x.OrderId, x.OrderItemId })
            .HasPrincipalKey(x => new { x.TenantId, x.ShopId, x.OrderId, x.OrderItemId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.OrderId, x.BulkOrderAmendmentId, x.OrderItemId }).IsUnique();
    }
}
