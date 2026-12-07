#pragma warning disable CA1861 // EF-generated migration arrays
﻿using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Vyapar.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPriceListsAndPriceHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:PostgresExtension:btree_gist", ",,")
                .Annotation("Npgsql:PostgresExtension:pg_trgm", ",,")
                .OldAnnotation("Npgsql:PostgresExtension:pg_trgm", ",,");

            migrationBuilder.AddUniqueConstraint(
                name: "a_k_product_skus_tenant_id_product_sku_id",
                table: "product_skus",
                columns: new[] { "tenant_id", "product_sku_id" });

            migrationBuilder.CreateTable(
                name: "price_lists",
                columns: table => new
                {
                    price_list_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    shop_id = table.Column<Guid>(type: "uuid", nullable: false),
                    price_list_code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    price_list_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    currency_code = table.Column<string>(type: "character(3)", fixedLength: true, maxLength: 3, nullable: false),
                    price_list_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    effective_from = table.Column<DateOnly>(type: "date", nullable: false),
                    effective_to = table.Column<DateOnly>(type: "date", nullable: true),
                    is_default = table.Column<bool>(type: "boolean", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_price_lists", x => x.price_list_id);
                    table.UniqueConstraint("a_k_price_lists_tenant_id_price_list_id", x => new { x.tenant_id, x.price_list_id });
                    table.CheckConstraint("ck_price_lists_currency", "currency_code ~ '^[A-Z]{3}$'");
                    table.CheckConstraint("ck_price_lists_dates", "effective_to IS NULL OR effective_to >= effective_from");
                    table.CheckConstraint("ck_price_lists_type", "price_list_type IN ('retail', 'wholesale', 'distributor', 'special')");
                    table.ForeignKey(
                        name: "fk_price_lists_shop",
                        columns: x => new { x.tenant_id, x.shop_id },
                        principalTable: "shops",
                        principalColumns: new[] { "tenant_id", "shop_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "price_list_items",
                columns: table => new
                {
                    price_list_item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    price_list_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_sku_id = table.Column<Guid>(type: "uuid", nullable: false),
                    selling_price = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    min_selling_quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                    effective_from = table.Column<DateOnly>(type: "date", nullable: false),
                    effective_to = table.Column<DateOnly>(type: "date", nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_price_list_items", x => x.price_list_item_id);
                    table.UniqueConstraint("a_k_price_list_items_tenant_id_price_list_item_id", x => new { x.tenant_id, x.price_list_item_id });
                    table.CheckConstraint("ck_price_list_items_dates", "effective_to IS NULL OR effective_to >= effective_from");
                    table.CheckConstraint("ck_price_list_items_min_quantity", "min_selling_quantity IS NULL OR min_selling_quantity > 0");
                    table.CheckConstraint("ck_price_list_items_price_positive", "selling_price > 0");
                    table.ForeignKey(
                        name: "fk_price_list_items_price_list",
                        columns: x => new { x.tenant_id, x.price_list_id },
                        principalTable: "price_lists",
                        principalColumns: new[] { "tenant_id", "price_list_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_price_list_items_sku",
                        columns: x => new { x.tenant_id, x.product_sku_id },
                        principalTable: "product_skus",
                        principalColumns: new[] { "tenant_id", "product_sku_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "sku_price_history",
                columns: table => new
                {
                    sku_price_history_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    price_list_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_sku_id = table.Column<Guid>(type: "uuid", nullable: false),
                    price_list_item_id = table.Column<Guid>(type: "uuid", nullable: true),
                    change_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    change_source = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    previous_price = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    new_price = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    previous_min_selling_quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                    new_min_selling_quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                    effective_from = table.Column<DateOnly>(type: "date", nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    operation_id = table.Column<Guid>(type: "uuid", nullable: true),
                    changed_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_sku_price_history", x => x.sku_price_history_id);
                    table.CheckConstraint("ck_sku_price_history_change_type", "change_type IN ('set', 'removed')");
                    table.CheckConstraint("ck_sku_price_history_new_price", "(change_type = 'set' AND new_price > 0) OR (change_type = 'removed' AND new_price IS NULL)");
                    table.CheckConstraint("ck_sku_price_history_source", "change_source IN ('manual', 'bulk', 'import', 'copy')");
                    table.ForeignKey(
                        name: "fk_sku_price_history_item",
                        columns: x => new { x.tenant_id, x.price_list_item_id },
                        principalTable: "price_list_items",
                        principalColumns: new[] { "tenant_id", "price_list_item_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_sku_price_history_price_list",
                        columns: x => new { x.tenant_id, x.price_list_id },
                        principalTable: "price_lists",
                        principalColumns: new[] { "tenant_id", "price_list_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_sku_price_history_sku",
                        columns: x => new { x.tenant_id, x.product_sku_id },
                        principalTable: "product_skus",
                        principalColumns: new[] { "tenant_id", "product_sku_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "permissions",
                columns: new[] { "permission_id", "created_at", "permission_code", "permission_name" },
                values: new object[,]
                {
                    { new Guid("00000000-0000-0000-0000-000000000141"), new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "pricing.manage", "pricing manage" },
                    { new Guid("00000000-0000-0000-0000-000000000142"), new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "pricing.history.view", "pricing history view" },
                    { new Guid("00000000-0000-0000-0000-000000000143"), new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "pricing.bulk_update", "pricing bulk_update" },
                    { new Guid("00000000-0000-0000-0000-000000000144"), new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "pricing.import", "pricing import" },
                    { new Guid("00000000-0000-0000-0000-000000000145"), new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "pricing.export", "pricing export" }
                });

            migrationBuilder.InsertData(
                table: "role_permissions",
                columns: new[] { "role_permission_id", "permission_id", "role_id" },
                values: new object[,]
                {
                    { new Guid("00000000-0000-0000-0000-000000001040"), new Guid("00000000-0000-0000-0000-000000000141"), new Guid("00000000-0000-0000-0000-000000000001") },
                    { new Guid("00000000-0000-0000-0000-000000001041"), new Guid("00000000-0000-0000-0000-000000000142"), new Guid("00000000-0000-0000-0000-000000000001") },
                    { new Guid("00000000-0000-0000-0000-000000001042"), new Guid("00000000-0000-0000-0000-000000000143"), new Guid("00000000-0000-0000-0000-000000000001") },
                    { new Guid("00000000-0000-0000-0000-000000001043"), new Guid("00000000-0000-0000-0000-000000000144"), new Guid("00000000-0000-0000-0000-000000000001") },
                    { new Guid("00000000-0000-0000-0000-000000001044"), new Guid("00000000-0000-0000-0000-000000000145"), new Guid("00000000-0000-0000-0000-000000000001") },
                    { new Guid("00000000-0000-0000-0000-000000001140"), new Guid("00000000-0000-0000-0000-000000000141"), new Guid("00000000-0000-0000-0000-000000000002") },
                    { new Guid("00000000-0000-0000-0000-000000001141"), new Guid("00000000-0000-0000-0000-000000000142"), new Guid("00000000-0000-0000-0000-000000000002") },
                    { new Guid("00000000-0000-0000-0000-000000001142"), new Guid("00000000-0000-0000-0000-000000000143"), new Guid("00000000-0000-0000-0000-000000000002") },
                    { new Guid("00000000-0000-0000-0000-000000001143"), new Guid("00000000-0000-0000-0000-000000000144"), new Guid("00000000-0000-0000-0000-000000000002") },
                    { new Guid("00000000-0000-0000-0000-000000001144"), new Guid("00000000-0000-0000-0000-000000000145"), new Guid("00000000-0000-0000-0000-000000000002") },
                    { new Guid("00000000-0000-0000-0000-000000001240"), new Guid("00000000-0000-0000-0000-000000000141"), new Guid("00000000-0000-0000-0000-000000000003") },
                    { new Guid("00000000-0000-0000-0000-000000001241"), new Guid("00000000-0000-0000-0000-000000000142"), new Guid("00000000-0000-0000-0000-000000000003") },
                    { new Guid("00000000-0000-0000-0000-000000001242"), new Guid("00000000-0000-0000-0000-000000000143"), new Guid("00000000-0000-0000-0000-000000000003") },
                    { new Guid("00000000-0000-0000-0000-000000001243"), new Guid("00000000-0000-0000-0000-000000000144"), new Guid("00000000-0000-0000-0000-000000000003") },
                    { new Guid("00000000-0000-0000-0000-000000001244"), new Guid("00000000-0000-0000-0000-000000000145"), new Guid("00000000-0000-0000-0000-000000000003") }
                });

            migrationBuilder.CreateIndex(
                name: "ix_price_list_items_list_sku_from",
                table: "price_list_items",
                columns: new[] { "tenant_id", "price_list_id", "product_sku_id", "effective_from" });

            migrationBuilder.CreateIndex(
                name: "ix_price_list_items_sku",
                table: "price_list_items",
                columns: new[] { "tenant_id", "product_sku_id" });

            migrationBuilder.CreateIndex(
                name: "ix_price_lists_shop_active",
                table: "price_lists",
                columns: new[] { "tenant_id", "shop_id", "is_active" });

            migrationBuilder.CreateIndex(
                name: "ux_price_lists_shop_code",
                table: "price_lists",
                columns: new[] { "tenant_id", "shop_id", "price_list_code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "i_x_sku_price_history_tenant_id_price_list_item_id",
                table: "sku_price_history",
                columns: new[] { "tenant_id", "price_list_item_id" });

            migrationBuilder.CreateIndex(
                name: "ix_sku_price_history_list_changed",
                table: "sku_price_history",
                columns: new[] { "tenant_id", "price_list_id", "changed_at" });

            migrationBuilder.CreateIndex(
                name: "ix_sku_price_history_operation",
                table: "sku_price_history",
                columns: new[] { "tenant_id", "operation_id" },
                filter: "operation_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_sku_price_history_sku_changed",
                table: "sku_price_history",
                columns: new[] { "tenant_id", "product_sku_id", "changed_at" });

            // Overlap rules the model cannot express: one active default list per shop and date, and
            // non-overlapping active prices per list and SKU (open-ended ranges use an unbounded upper end).
            migrationBuilder.Sql("""
                ALTER TABLE price_lists ADD CONSTRAINT ex_price_lists_one_default_per_shop
                    EXCLUDE USING gist (tenant_id WITH =, shop_id WITH =, daterange(effective_from, effective_to, '[]') WITH &&)
                    WHERE (is_default AND is_active) DEFERRABLE INITIALLY IMMEDIATE;
                ALTER TABLE price_list_items ADD CONSTRAINT ex_price_list_items_no_overlap
                    EXCLUDE USING gist (tenant_id WITH =, price_list_id WITH =, product_sku_id WITH =, daterange(effective_from, effective_to, '[]') WITH &&)
                    WHERE (is_active) DEFERRABLE INITIALLY IMMEDIATE;
                """);

            // Price history is append-only for everyone, including privileged roles.
            migrationBuilder.Sql("""
                CREATE FUNCTION prevent_sku_price_history_change() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'sku_price_history is append-only' USING ERRCODE = 'restrict_violation';
                END $$;
                CREATE TRIGGER trg_sku_price_history_append_only BEFORE UPDATE OR DELETE ON sku_price_history
                    FOR EACH ROW EXECUTE FUNCTION prevent_sku_price_history_change();
                CREATE TRIGGER trg_sku_price_history_no_truncate BEFORE TRUNCATE ON sku_price_history
                    FOR EACH STATEMENT EXECUTE FUNCTION prevent_sku_price_history_change();
                """);

            migrationBuilder.Sql("""
                ALTER TABLE price_lists ENABLE ROW LEVEL SECURITY; ALTER TABLE price_lists FORCE ROW LEVEL SECURITY;
                CREATE POLICY price_lists_isolation ON price_lists USING (tenant_id = current_tenant_id()) WITH CHECK (tenant_id = current_tenant_id());
                ALTER TABLE price_list_items ENABLE ROW LEVEL SECURITY; ALTER TABLE price_list_items FORCE ROW LEVEL SECURITY;
                CREATE POLICY price_list_items_isolation ON price_list_items USING (tenant_id = current_tenant_id()) WITH CHECK (tenant_id = current_tenant_id());
                ALTER TABLE sku_price_history ENABLE ROW LEVEL SECURITY; ALTER TABLE sku_price_history FORCE ROW LEVEL SECURITY;
                CREATE POLICY sku_price_history_read ON sku_price_history FOR SELECT USING (tenant_id = current_tenant_id());
                CREATE POLICY sku_price_history_append ON sku_price_history FOR INSERT WITH CHECK (tenant_id = current_tenant_id());
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_sku_price_history_append_only ON sku_price_history; DROP TRIGGER IF EXISTS trg_sku_price_history_no_truncate ON sku_price_history; DROP FUNCTION IF EXISTS prevent_sku_price_history_change();");
            migrationBuilder.DropTable(
                name: "sku_price_history");

            migrationBuilder.DropTable(
                name: "price_list_items");

            migrationBuilder.DropTable(
                name: "price_lists");

            migrationBuilder.DropUniqueConstraint(
                name: "a_k_product_skus_tenant_id_product_sku_id",
                table: "product_skus");

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001040"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001041"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001042"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001043"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001044"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001140"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001141"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001142"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001143"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001144"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001240"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001241"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001242"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001243"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001244"));

            migrationBuilder.DeleteData(
                table: "permissions",
                keyColumn: "permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000000141"));

            migrationBuilder.DeleteData(
                table: "permissions",
                keyColumn: "permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000000142"));

            migrationBuilder.DeleteData(
                table: "permissions",
                keyColumn: "permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000000143"));

            migrationBuilder.DeleteData(
                table: "permissions",
                keyColumn: "permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000000144"));

            migrationBuilder.DeleteData(
                table: "permissions",
                keyColumn: "permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000000145"));

            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:PostgresExtension:pg_trgm", ",,")
                .OldAnnotation("Npgsql:PostgresExtension:btree_gist", ",,")
                .OldAnnotation("Npgsql:PostgresExtension:pg_trgm", ",,");
        }
    }
}
