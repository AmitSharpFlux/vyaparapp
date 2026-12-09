using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Vyapar.Domain.Entities.Inventory;
using Vyapar.Domain.Entities.Orders;
using Vyapar.Domain.Entities.Products;
using Vyapar.Domain.Entities.Returns;
using Vyapar.Domain.Entities.Shops;
using Vyapar.Domain.Entities.Tenants;

namespace Vyapar.Infrastructure.Persistence.Configurations.Inventory;

// Stock is a ledger: inventory_transactions are append-only, inventory_stock rows are a cache of their sums (checked
// at commit by a deferred trigger), and deletes are restricted everywhere. Quantities are numeric(18,4), costs
// numeric(18,4) per unit.

internal static class InventoryModel
{
    public static void Quantity<T>(EntityTypeBuilder<T> builder, params string[] properties) where T : class
    {
        foreach (var property in properties) builder.Property<decimal>(property).HasPrecision(18, 4);
    }

    public static void BelongsToShop<T>(EntityTypeBuilder<T> builder) where T : class =>
        builder.HasOne<Shop>().WithMany()
            .HasForeignKey("TenantId", "ShopId")
            .HasPrincipalKey(nameof(Shop.TenantId), nameof(Shop.ShopId))
            .OnDelete(DeleteBehavior.Restrict);

    public static void InWarehouse<T>(EntityTypeBuilder<T> builder, string property) where T : class =>
        builder.HasOne<Warehouse>().WithMany()
            .HasForeignKey("TenantId", "ShopId", property)
            .HasPrincipalKey(nameof(Warehouse.TenantId), nameof(Warehouse.ShopId), nameof(Warehouse.WarehouseId))
            .OnDelete(DeleteBehavior.Restrict);

    public static void OfSku<T>(EntityTypeBuilder<T> builder) where T : class =>
        builder.HasOne<ProductSku>().WithMany()
            .HasForeignKey("TenantId", "ProductSkuId")
            .HasPrincipalKey(nameof(ProductSku.TenantId), nameof(ProductSku.ProductSkuId))
            .OnDelete(DeleteBehavior.Restrict);
}

public sealed class WarehouseConfiguration : IEntityTypeConfiguration<Warehouse>
{
    public void Configure(EntityTypeBuilder<Warehouse> builder)
    {
        builder.ToTable("warehouses", t =>
        {
            t.HasCheckConstraint("ck_warehouses_code", "warehouse_code ~ '^[A-Z0-9_-]{1,20}$'");
            t.HasCheckConstraint("ck_warehouses_name", "length(btrim(warehouse_name)) > 0");
        });
        builder.HasKey(x => x.WarehouseId);
        builder.HasAlternateKey(x => new { x.TenantId, x.ShopId, x.WarehouseId });
        builder.Property(x => x.WarehouseCode).HasMaxLength(20).IsRequired();
        builder.Property(x => x.WarehouseName).HasMaxLength(150).IsRequired();
        builder.Property(x => x.AddressLine1).HasMaxLength(250);
        builder.Property(x => x.AddressLine2).HasMaxLength(250);
        builder.Property(x => x.City).HasMaxLength(100);
        builder.Property(x => x.State).HasMaxLength(100);
        builder.Property(x => x.PostalCode).HasMaxLength(10);
        builder.Property(x => x.ContactName).HasMaxLength(150);
        builder.Property(x => x.ContactPhone).HasMaxLength(20);
        builder.Property(x => x.ContactEmail).HasMaxLength(255);
        builder.Property(x => x.IsActive).HasDefaultValue(true);
        InventoryModel.BelongsToShop(builder);
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.WarehouseCode }).IsUnique().HasDatabaseName("ux_warehouses_shop_code");
    }
}

public sealed class InventoryStockConfiguration : IEntityTypeConfiguration<InventoryStock>
{
    public void Configure(EntityTypeBuilder<InventoryStock> builder)
    {
        builder.ToTable("inventory_stock", t =>
        {
            t.HasCheckConstraint("ck_inventory_stock_reserved", "reserved_quantity >= 0");
            t.HasCheckConstraint("ck_inventory_stock_damaged", "damaged_quantity >= 0");
            t.HasCheckConstraint("ck_inventory_stock_defective", "defective_quantity >= 0");
            t.HasCheckConstraint("ck_inventory_stock_minimum", "minimum_quantity IS NULL OR minimum_quantity >= 0");
        });
        builder.HasKey(x => x.InventoryStockId);
        builder.HasAlternateKey(x => new { x.TenantId, x.ShopId, x.InventoryStockId });
        InventoryModel.Quantity(builder, nameof(InventoryStock.OnHandQuantity), nameof(InventoryStock.ReservedQuantity),
            nameof(InventoryStock.DamagedQuantity), nameof(InventoryStock.DefectiveQuantity));
        builder.Property(x => x.MinimumQuantity).HasPrecision(18, 4);
        builder.Ignore(x => x.AvailableQuantity);
        builder.Ignore(x => x.TotalQuantity);
        InventoryModel.BelongsToShop(builder);
        InventoryModel.InWarehouse(builder, nameof(InventoryStock.WarehouseId));
        InventoryModel.OfSku(builder);
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.ProductSkuId, x.WarehouseId }).IsUnique()
            .HasDatabaseName("ux_inventory_stock_sku_warehouse");
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.WarehouseId });
    }
}

public sealed class InventoryTransactionConfiguration : IEntityTypeConfiguration<InventoryTransaction>
{
    public void Configure(EntityTypeBuilder<InventoryTransaction> builder)
    {
        builder.ToTable("inventory_transactions", t =>
        {
            t.HasCheckConstraint("ck_inventory_transactions_type",
                "transaction_type IN ('opening_stock','stock_in','sales_out','customer_return','supplier_return','stock_adjustment',"
                + "'warehouse_transfer','damage','correction','reservation','reservation_release')");
            t.HasCheckConstraint("ck_inventory_transactions_bucket", "stock_bucket IN ('on_hand','reserved','damaged','defective')");
            t.HasCheckConstraint("ck_inventory_transactions_quantity", "quantity <> 0 AND updated_quantity = previous_quantity + quantity");
            t.HasCheckConstraint("ck_inventory_transactions_cost", "unit_cost IS NULL OR unit_cost >= 0");
            t.HasCheckConstraint("ck_inventory_transactions_reservation_bucket",
                "(transaction_type IN ('reservation','reservation_release')) = (stock_bucket = 'reserved')");
        });
        builder.HasKey(x => x.InventoryTransactionId);
        builder.Property(x => x.SequenceNumber).UseIdentityAlwaysColumn();
        builder.Property(x => x.TransactionType).HasMaxLength(30).IsRequired();
        builder.Property(x => x.StockBucket).HasMaxLength(20).IsRequired();
        InventoryModel.Quantity(builder, nameof(InventoryTransaction.Quantity), nameof(InventoryTransaction.PreviousQuantity),
            nameof(InventoryTransaction.UpdatedQuantity));
        builder.Property(x => x.UnitCost).HasPrecision(18, 4);
        builder.Property(x => x.ReferenceType).HasMaxLength(40);
        builder.Property(x => x.ReferenceNumber).HasMaxLength(100);
        builder.Property(x => x.Remarks).HasMaxLength(1000);
        InventoryModel.BelongsToShop(builder);
        InventoryModel.InWarehouse(builder, nameof(InventoryTransaction.WarehouseId));
        InventoryModel.OfSku(builder);
        builder.HasOne<InventoryStock>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.ShopId, x.InventoryStockId })
            .HasPrincipalKey(x => new { x.TenantId, x.ShopId, x.InventoryStockId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Order>().WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<OrderItem>().WithMany().HasForeignKey(x => x.OrderItemId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<OrderFulfillment>().WithMany().HasForeignKey(x => x.OrderFulfillmentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<SalesReturn>().WithMany().HasForeignKey(x => x.SalesReturnId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WarehouseTransfer>().WithMany().HasForeignKey(x => x.WarehouseTransferId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<InventoryAdjustment>().WithMany().HasForeignKey(x => x.InventoryAdjustmentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.InventoryStockId, x.StockBucket });
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.ProductSkuId, x.SequenceNumber });
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.TransactionDate });
        builder.HasIndex(x => x.OrderItemId).HasFilter("order_item_id IS NOT NULL");
        builder.HasIndex(x => x.OrderFulfillmentId).HasFilter("order_fulfillment_id IS NOT NULL");
        builder.HasIndex(x => new { x.ReferenceType, x.ReferenceId }).HasFilter("reference_id IS NOT NULL");
    }
}

public sealed class InventoryAdjustmentConfiguration : IEntityTypeConfiguration<InventoryAdjustment>
{
    public void Configure(EntityTypeBuilder<InventoryAdjustment> builder)
    {
        builder.ToTable("inventory_adjustments", t =>
        {
            t.HasCheckConstraint("ck_inventory_adjustments_type",
                "adjustment_type IN ('physical_count','increase','decrease','mark_damaged','mark_defective','supplier_return')");
            t.HasCheckConstraint("ck_inventory_adjustments_bucket", "stock_bucket IN ('on_hand','damaged','defective')");
            t.HasCheckConstraint("ck_inventory_adjustments_status", "status IN ('pending_approval','applied','rejected','cancelled')");
            t.HasCheckConstraint("ck_inventory_adjustments_quantity",
                "(adjustment_type = 'physical_count' AND counted_quantity IS NOT NULL AND counted_quantity >= 0 AND quantity IS NULL) "
                + "OR (adjustment_type <> 'physical_count' AND quantity IS NOT NULL AND quantity > 0 AND counted_quantity IS NULL)");
            t.HasCheckConstraint("ck_inventory_adjustments_applied", "(status = 'applied') = (applied_quantity_change IS NOT NULL)");
            t.HasCheckConstraint("ck_inventory_adjustments_decision",
                "status = 'pending_approval' OR (decided_by_user_id IS NOT NULL AND decided_at IS NOT NULL)");
            t.HasCheckConstraint("ck_inventory_adjustments_cost", "unit_cost IS NULL OR unit_cost >= 0");
        });
        builder.HasKey(x => x.InventoryAdjustmentId);
        builder.Property(x => x.AdjustmentNumber).HasMaxLength(30).IsRequired();
        builder.Property(x => x.AdjustmentType).HasMaxLength(20).IsRequired();
        builder.Property(x => x.StockBucket).HasMaxLength(20).IsRequired();
        builder.Property(x => x.Status).HasMaxLength(20).IsRequired();
        builder.Property(x => x.Reason).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Remarks).HasMaxLength(1000);
        builder.Property(x => x.DecisionRemarks).HasMaxLength(1000);
        InventoryModel.Quantity(builder, nameof(InventoryAdjustment.SystemQuantity));
        builder.Property(x => x.Quantity).HasPrecision(18, 4);
        builder.Property(x => x.CountedQuantity).HasPrecision(18, 4);
        builder.Property(x => x.AppliedQuantityChange).HasPrecision(18, 4);
        builder.Property(x => x.UnitCost).HasPrecision(18, 4);
        InventoryModel.BelongsToShop(builder);
        InventoryModel.InWarehouse(builder, nameof(InventoryAdjustment.WarehouseId));
        InventoryModel.OfSku(builder);
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.AdjustmentNumber }).IsUnique().HasDatabaseName("ux_inventory_adjustments_shop_number");
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.Status });
    }
}

public sealed class WarehouseTransferConfiguration : IEntityTypeConfiguration<WarehouseTransfer>
{
    public void Configure(EntityTypeBuilder<WarehouseTransfer> builder)
    {
        builder.ToTable("warehouse_transfers", t =>
        {
            t.HasCheckConstraint("ck_warehouse_transfers_status", "status IN ('pending','completed','cancelled')");
            t.HasCheckConstraint("ck_warehouse_transfers_distinct", "source_warehouse_id <> destination_warehouse_id");
            t.HasCheckConstraint("ck_warehouse_transfers_completed",
                "(status = 'completed') = (completed_at IS NOT NULL AND completed_by_user_id IS NOT NULL)");
            t.HasCheckConstraint("ck_warehouse_transfers_cancelled",
                "(status = 'cancelled') = (cancelled_at IS NOT NULL AND cancelled_by_user_id IS NOT NULL AND cancellation_reason IS NOT NULL)");
        });
        builder.HasKey(x => x.WarehouseTransferId);
        builder.HasAlternateKey(x => new { x.TenantId, x.ShopId, x.WarehouseTransferId });
        builder.Property(x => x.TransferNumber).HasMaxLength(30).IsRequired();
        builder.Property(x => x.Status).HasMaxLength(20).IsRequired();
        builder.Property(x => x.Notes).HasMaxLength(1000);
        builder.Property(x => x.CancellationReason).HasMaxLength(500);
        InventoryModel.BelongsToShop(builder);
        InventoryModel.InWarehouse(builder, nameof(WarehouseTransfer.SourceWarehouseId));
        InventoryModel.InWarehouse(builder, nameof(WarehouseTransfer.DestinationWarehouseId));
        builder.HasMany(x => x.Items).WithOne()
            .HasForeignKey(x => new { x.TenantId, x.ShopId, x.WarehouseTransferId })
            .HasPrincipalKey(x => new { x.TenantId, x.ShopId, x.WarehouseTransferId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.TenantId, x.ShopId, x.TransferNumber }).IsUnique().HasDatabaseName("ux_warehouse_transfers_shop_number");
    }
}

public sealed class WarehouseTransferItemConfiguration : IEntityTypeConfiguration<WarehouseTransferItem>
{
    public void Configure(EntityTypeBuilder<WarehouseTransferItem> builder)
    {
        builder.ToTable("warehouse_transfer_items", t => t.HasCheckConstraint("ck_warehouse_transfer_items_quantity", "quantity > 0"));
        builder.HasKey(x => x.WarehouseTransferItemId);
        InventoryModel.Quantity(builder, nameof(WarehouseTransferItem.Quantity));
        InventoryModel.BelongsToShop(builder);
        InventoryModel.OfSku(builder);
        builder.HasIndex(x => new { x.WarehouseTransferId, x.ProductSkuId }).IsUnique().HasDatabaseName("ux_warehouse_transfer_items_sku_once");
    }
}

public sealed class OutboxMessageConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> builder)
    {
        builder.ToTable("outbox_messages");
        builder.HasKey(x => x.OutboxMessageId);
        builder.Property(x => x.EventType).HasMaxLength(100).IsRequired();
        builder.Property(x => x.Payload).HasColumnType("jsonb").IsRequired();
        builder.Property(x => x.LastError).HasMaxLength(2000);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => x.OccurredAt).HasFilter("processed_at IS NULL").HasDatabaseName("ix_outbox_messages_pending");
        builder.Property(x => x.Status).HasMaxLength(20).IsRequired().HasDefaultValue(OutboxMessageStatuses.Pending);
        builder.Property(x => x.LockedBy).HasMaxLength(100);
        builder.Property(x => x.IdempotencyKey).HasMaxLength(200);
        builder.HasIndex(x => new { x.TenantId, x.IdempotencyKey }).IsUnique().HasFilter("idempotency_key IS NOT NULL").HasDatabaseName("ux_outbox_messages_idempotency");
        builder.HasIndex(x => new { x.Status, x.NextAttemptAt }).HasFilter("status IN ('pending', 'failed', 'processing')").HasDatabaseName("ix_outbox_messages_claimable");
        builder.HasIndex(x => new { x.TenantId, x.Status, x.OccurredAt }).HasDatabaseName("ix_outbox_messages_tenant_status");
        builder.ToTable(t => t.HasCheckConstraint("ck_outbox_messages_status", "status IN ('pending', 'processing', 'processed', 'failed', 'dead_letter')"));
    }
}
