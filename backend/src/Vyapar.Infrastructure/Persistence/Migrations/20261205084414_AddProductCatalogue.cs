#pragma warning disable CA1861 // EF-generated migration arrays
﻿using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Vyapar.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddProductCatalogue : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "product_attributes",
                columns: table => new
                {
                    product_attribute_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    attribute_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    attribute_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    data_type = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    is_variant_dimension = table.Column<bool>(type: "boolean", nullable: false),
                    display_order = table.Column<int>(type: "integer", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_product_attributes", x => x.product_attribute_id);
                    table.UniqueConstraint("a_k_product_attributes_tenant_id_product_attribute_id", x => new { x.tenant_id, x.product_attribute_id });
                    table.CheckConstraint("ck_product_attributes_data_type", "data_type IN ('text', 'list')");
                    table.ForeignKey(
                        name: "f_k_product_attributes_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "tenant_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "product_categories",
                columns: table => new
                {
                    product_category_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    parent_category_id = table.Column<Guid>(type: "uuid", nullable: true),
                    category_code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    category_name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    normalized_name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    image_storage_key = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    display_order = table.Column<int>(type: "integer", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_product_categories", x => x.product_category_id);
                    table.UniqueConstraint("a_k_product_categories_tenant_id_product_category_id", x => new { x.tenant_id, x.product_category_id });
                    table.CheckConstraint("ck_product_categories_not_own_parent", "parent_category_id IS NULL OR parent_category_id <> product_category_id");
                    table.ForeignKey(
                        name: "f_k_product_categories_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "tenant_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_product_categories_parent",
                        columns: x => new { x.tenant_id, x.parent_category_id },
                        principalTable: "product_categories",
                        principalColumns: new[] { "tenant_id", "product_category_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "product_code_sequences",
                columns: table => new
                {
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    last_value = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_product_code_sequences", x => x.tenant_id);
                    table.ForeignKey(
                        name: "f_k_product_code_sequences_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "tenant_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "product_attribute_values",
                columns: table => new
                {
                    product_attribute_value_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_attribute_id = table.Column<Guid>(type: "uuid", nullable: false),
                    value = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    normalized_value = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    display_order = table.Column<int>(type: "integer", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_product_attribute_values", x => x.product_attribute_value_id);
                    table.UniqueConstraint("a_k_product_attribute_values_tenant_id_product_attribute_id_pro~", x => new { x.tenant_id, x.product_attribute_id, x.product_attribute_value_id });
                    table.ForeignKey(
                        name: "fk_product_attribute_values_attribute",
                        columns: x => new { x.tenant_id, x.product_attribute_id },
                        principalTable: "product_attributes",
                        principalColumns: new[] { "tenant_id", "product_attribute_id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "products",
                columns: table => new
                {
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    product_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    normalized_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    product_category_id = table.Column<Guid>(type: "uuid", nullable: false),
                    brand = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    description = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    image_storage_key = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    barcode = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_products", x => x.product_id);
                    table.UniqueConstraint("a_k_products_tenant_id_product_id", x => new { x.tenant_id, x.product_id });
                    table.ForeignKey(
                        name: "f_k_products_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "tenant_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_products_category",
                        columns: x => new { x.tenant_id, x.product_category_id },
                        principalTable: "product_categories",
                        principalColumns: new[] { "tenant_id", "product_category_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "product_attribute_assignments",
                columns: table => new
                {
                    product_attribute_assignment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_attribute_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_attribute_value_id = table.Column<Guid>(type: "uuid", nullable: true),
                    text_value = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_product_attribute_assignments", x => x.product_attribute_assignment_id);
                    table.CheckConstraint("ck_product_attribute_assignments_single_value", "product_attribute_value_id IS NULL OR text_value IS NULL");
                    table.ForeignKey(
                        name: "fk_product_attribute_assignments_attribute",
                        columns: x => new { x.tenant_id, x.product_attribute_id },
                        principalTable: "product_attributes",
                        principalColumns: new[] { "tenant_id", "product_attribute_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_product_attribute_assignments_product",
                        columns: x => new { x.tenant_id, x.product_id },
                        principalTable: "products",
                        principalColumns: new[] { "tenant_id", "product_id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_product_attribute_assignments_value",
                        columns: x => new { x.tenant_id, x.product_attribute_id, x.product_attribute_value_id },
                        principalTable: "product_attribute_values",
                        principalColumns: new[] { "tenant_id", "product_attribute_id", "product_attribute_value_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "permissions",
                columns: new[] { "permission_id", "created_at", "permission_code", "permission_name" },
                values: new object[,]
                {
                    { new Guid("00000000-0000-0000-0000-000000000132"), new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "products.categories.manage", "products categories manage" },
                    { new Guid("00000000-0000-0000-0000-000000000133"), new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "products.attributes.manage", "products attributes manage" },
                    { new Guid("00000000-0000-0000-0000-000000000134"), new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "products.images.manage", "products images manage" }
                });

            migrationBuilder.InsertData(
                table: "role_permissions",
                columns: new[] { "role_permission_id", "permission_id", "role_id" },
                values: new object[,]
                {
                    { new Guid("00000000-0000-0000-0000-000000001031"), new Guid("00000000-0000-0000-0000-000000000132"), new Guid("00000000-0000-0000-0000-000000000001") },
                    { new Guid("00000000-0000-0000-0000-000000001032"), new Guid("00000000-0000-0000-0000-000000000133"), new Guid("00000000-0000-0000-0000-000000000001") },
                    { new Guid("00000000-0000-0000-0000-000000001033"), new Guid("00000000-0000-0000-0000-000000000134"), new Guid("00000000-0000-0000-0000-000000000001") },
                    { new Guid("00000000-0000-0000-0000-000000001131"), new Guid("00000000-0000-0000-0000-000000000132"), new Guid("00000000-0000-0000-0000-000000000002") },
                    { new Guid("00000000-0000-0000-0000-000000001132"), new Guid("00000000-0000-0000-0000-000000000133"), new Guid("00000000-0000-0000-0000-000000000002") },
                    { new Guid("00000000-0000-0000-0000-000000001133"), new Guid("00000000-0000-0000-0000-000000000134"), new Guid("00000000-0000-0000-0000-000000000002") },
                    { new Guid("00000000-0000-0000-0000-000000001231"), new Guid("00000000-0000-0000-0000-000000000132"), new Guid("00000000-0000-0000-0000-000000000003") },
                    { new Guid("00000000-0000-0000-0000-000000001232"), new Guid("00000000-0000-0000-0000-000000000133"), new Guid("00000000-0000-0000-0000-000000000003") },
                    { new Guid("00000000-0000-0000-0000-000000001233"), new Guid("00000000-0000-0000-0000-000000000134"), new Guid("00000000-0000-0000-0000-000000000003") }
                });

            migrationBuilder.CreateIndex(
                name: "ix_product_attribute_assignments_attribute_value",
                table: "product_attribute_assignments",
                columns: new[] { "tenant_id", "product_attribute_id", "product_attribute_value_id" });

            migrationBuilder.CreateIndex(
                name: "ux_product_attribute_assignments_product_attribute",
                table: "product_attribute_assignments",
                columns: new[] { "tenant_id", "product_id", "product_attribute_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_product_attribute_values_attribute_value",
                table: "product_attribute_values",
                columns: new[] { "tenant_id", "product_attribute_id", "normalized_value" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_product_attributes_tenant_id_attribute_code",
                table: "product_attributes",
                columns: new[] { "tenant_id", "attribute_code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_product_categories_tenant_id_parent_order",
                table: "product_categories",
                columns: new[] { "tenant_id", "parent_category_id", "display_order" });

            migrationBuilder.CreateIndex(
                name: "ux_product_categories_sibling_name",
                table: "product_categories",
                columns: new[] { "tenant_id", "parent_category_id", "normalized_name" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "ux_product_categories_tenant_id_category_code",
                table: "product_categories",
                columns: new[] { "tenant_id", "category_code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_products_normalized_name_trgm",
                table: "products",
                column: "normalized_name")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "ix_products_product_code_trgm",
                table: "products",
                column: "product_code")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "ix_products_tenant_id_category_active",
                table: "products",
                columns: new[] { "tenant_id", "product_category_id", "is_active" });

            migrationBuilder.CreateIndex(
                name: "ix_products_tenant_id_created_at",
                table: "products",
                columns: new[] { "tenant_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_products_tenant_id_normalized_name",
                table: "products",
                columns: new[] { "tenant_id", "normalized_name" });

            migrationBuilder.CreateIndex(
                name: "ux_products_tenant_id_barcode",
                table: "products",
                columns: new[] { "tenant_id", "barcode" },
                unique: true,
                filter: "barcode IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_products_tenant_id_product_code",
                table: "products",
                columns: new[] { "tenant_id", "product_code" },
                unique: true);

            // Tenant isolation at the database level, matching the other tenant-owned tables.
            migrationBuilder.Sql("""
                ALTER TABLE product_categories ENABLE ROW LEVEL SECURITY; ALTER TABLE product_categories FORCE ROW LEVEL SECURITY;
                CREATE POLICY product_categories_isolation ON product_categories USING (tenant_id = current_tenant_id()) WITH CHECK (tenant_id = current_tenant_id());
                ALTER TABLE products ENABLE ROW LEVEL SECURITY; ALTER TABLE products FORCE ROW LEVEL SECURITY;
                CREATE POLICY products_isolation ON products USING (tenant_id = current_tenant_id()) WITH CHECK (tenant_id = current_tenant_id());
                ALTER TABLE product_code_sequences ENABLE ROW LEVEL SECURITY; ALTER TABLE product_code_sequences FORCE ROW LEVEL SECURITY;
                CREATE POLICY product_code_sequences_isolation ON product_code_sequences USING (tenant_id = current_tenant_id()) WITH CHECK (tenant_id = current_tenant_id());
                ALTER TABLE product_attributes ENABLE ROW LEVEL SECURITY; ALTER TABLE product_attributes FORCE ROW LEVEL SECURITY;
                CREATE POLICY product_attributes_isolation ON product_attributes USING (tenant_id = current_tenant_id()) WITH CHECK (tenant_id = current_tenant_id());
                ALTER TABLE product_attribute_values ENABLE ROW LEVEL SECURITY; ALTER TABLE product_attribute_values FORCE ROW LEVEL SECURITY;
                CREATE POLICY product_attribute_values_isolation ON product_attribute_values USING (tenant_id = current_tenant_id()) WITH CHECK (tenant_id = current_tenant_id());
                ALTER TABLE product_attribute_assignments ENABLE ROW LEVEL SECURITY; ALTER TABLE product_attribute_assignments FORCE ROW LEVEL SECURITY;
                CREATE POLICY product_attribute_assignments_isolation ON product_attribute_assignments USING (tenant_id = current_tenant_id()) WITH CHECK (tenant_id = current_tenant_id());
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "product_attribute_assignments");

            migrationBuilder.DropTable(
                name: "product_code_sequences");

            migrationBuilder.DropTable(
                name: "products");

            migrationBuilder.DropTable(
                name: "product_attribute_values");

            migrationBuilder.DropTable(
                name: "product_categories");

            migrationBuilder.DropTable(
                name: "product_attributes");

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001031"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001032"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001033"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001131"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001132"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001133"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001231"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001232"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001233"));

            migrationBuilder.DeleteData(
                table: "permissions",
                keyColumn: "permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000000132"));

            migrationBuilder.DeleteData(
                table: "permissions",
                keyColumn: "permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000000133"));

            migrationBuilder.DeleteData(
                table: "permissions",
                keyColumn: "permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000000134"));
        }
    }
}
