#pragma warning disable CA1861 // EF-generated migration arrays
﻿using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Vyapar.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddProductVariantsSkusUnitsPackaging : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_product_attribute_assignments_product_attribute",
                table: "product_attribute_assignments");

            migrationBuilder.AddColumn<Guid>(
                name: "base_unit_id",
                table: "products",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddUniqueConstraint(
                name: "ux_product_attribute_assignments_product_attribute",
                table: "product_attribute_assignments",
                columns: new[] { "tenant_id", "product_id", "product_attribute_id" });

            migrationBuilder.CreateTable(
                name: "measurement_units",
                columns: table => new
                {
                    measurement_unit_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: true),
                    unit_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    unit_name = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    symbol = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    unit_category = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    allows_decimal = table.Column<bool>(type: "boolean", nullable: false),
                    display_order = table.Column<int>(type: "integer", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_measurement_units", x => x.measurement_unit_id);
                    table.UniqueConstraint("a_k_measurement_units_measurement_unit_id_unit_category", x => new { x.measurement_unit_id, x.unit_category });
                    table.CheckConstraint("ck_measurement_units_category", "unit_category IN ('weight', 'volume', 'count', 'length')");
                    table.ForeignKey(
                        name: "f_k_measurement_units_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "tenant_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "product_variants",
                columns: table => new
                {
                    product_variant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    variant_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    variant_name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    normalized_name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    display_order = table.Column<int>(type: "integer", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_product_variants", x => x.product_variant_id);
                    table.UniqueConstraint("a_k_product_variants_tenant_id_product_id_product_variant_id", x => new { x.tenant_id, x.product_id, x.product_variant_id });
                    table.ForeignKey(
                        name: "fk_product_variants_product",
                        columns: x => new { x.tenant_id, x.product_id },
                        principalTable: "products",
                        principalColumns: new[] { "tenant_id", "product_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "unit_conversions",
                columns: table => new
                {
                    unit_conversion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: true),
                    from_unit_id = table.Column<Guid>(type: "uuid", nullable: false),
                    to_unit_id = table.Column<Guid>(type: "uuid", nullable: false),
                    unit_category = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    factor = table.Column<decimal>(type: "numeric(24,10)", precision: 24, scale: 10, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_unit_conversions", x => x.unit_conversion_id);
                    table.CheckConstraint("ck_unit_conversions_distinct_units", "from_unit_id <> to_unit_id");
                    table.CheckConstraint("ck_unit_conversions_factor_positive", "factor > 0");
                    table.ForeignKey(
                        name: "f_k_unit_conversions_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "tenant_id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_unit_conversions_from_unit_same_category",
                        columns: x => new { x.from_unit_id, x.unit_category },
                        principalTable: "measurement_units",
                        principalColumns: new[] { "measurement_unit_id", "unit_category" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_unit_conversions_to_unit_same_category",
                        columns: x => new { x.to_unit_id, x.unit_category },
                        principalTable: "measurement_units",
                        principalColumns: new[] { "measurement_unit_id", "unit_category" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "product_packaging_options",
                columns: table => new
                {
                    product_packaging_option_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_variant_id = table.Column<Guid>(type: "uuid", nullable: true),
                    packaging_type = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    packaging_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    selling_unit_id = table.Column<Guid>(type: "uuid", nullable: false),
                    pack_quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                    pack_unit_id = table.Column<Guid>(type: "uuid", nullable: true),
                    inner_packaging_option_id = table.Column<Guid>(type: "uuid", nullable: true),
                    quantity_step = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                    base_quantity = table.Column<decimal>(type: "numeric(24,10)", precision: 24, scale: 10, nullable: false),
                    display_order = table.Column<int>(type: "integer", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_product_packaging_options", x => x.product_packaging_option_id);
                    table.UniqueConstraint("a_k_product_packaging_options_tenant_id_product_id_product_pack~", x => new { x.tenant_id, x.product_id, x.product_packaging_option_id });
                    table.CheckConstraint("ck_product_packaging_options_base_quantity", "base_quantity > 0");
                    table.CheckConstraint("ck_product_packaging_options_not_own_inner", "inner_packaging_option_id IS NULL OR inner_packaging_option_id <> product_packaging_option_id");
                    table.CheckConstraint("ck_product_packaging_options_shape", "(packaging_type = 'loose' AND pack_quantity IS NULL AND pack_unit_id IS NULL AND inner_packaging_option_id IS NULL AND quantity_step > 0) OR (packaging_type = 'fixed' AND pack_quantity > 0 AND quantity_step IS NULL AND ((pack_unit_id IS NULL) <> (inner_packaging_option_id IS NULL)))");
                    table.ForeignKey(
                        name: "f_k_product_packaging_options_measurement_units_pack_unit_id",
                        column: x => x.pack_unit_id,
                        principalTable: "measurement_units",
                        principalColumn: "measurement_unit_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "f_k_product_packaging_options_measurement_units_selling_unit_id",
                        column: x => x.selling_unit_id,
                        principalTable: "measurement_units",
                        principalColumn: "measurement_unit_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_product_packaging_options_inner",
                        columns: x => new { x.tenant_id, x.product_id, x.inner_packaging_option_id },
                        principalTable: "product_packaging_options",
                        principalColumns: new[] { "tenant_id", "product_id", "product_packaging_option_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_product_packaging_options_product",
                        columns: x => new { x.tenant_id, x.product_id },
                        principalTable: "products",
                        principalColumns: new[] { "tenant_id", "product_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_product_packaging_options_variant",
                        columns: x => new { x.tenant_id, x.product_id, x.product_variant_id },
                        principalTable: "product_variants",
                        principalColumns: new[] { "tenant_id", "product_id", "product_variant_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "product_variant_attribute_values",
                columns: table => new
                {
                    product_variant_attribute_value_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_variant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_attribute_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_attribute_value_id = table.Column<Guid>(type: "uuid", nullable: true),
                    text_value = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_product_variant_attribute_values", x => x.product_variant_attribute_value_id);
                    table.CheckConstraint("ck_product_variant_attribute_values_one_value", "(product_attribute_value_id IS NULL) <> (text_value IS NULL)");
                    table.ForeignKey(
                        name: "fk_product_variant_attribute_values_assignment",
                        columns: x => new { x.tenant_id, x.product_id, x.product_attribute_id },
                        principalTable: "product_attribute_assignments",
                        principalColumns: new[] { "tenant_id", "product_id", "product_attribute_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_product_variant_attribute_values_attribute",
                        columns: x => new { x.tenant_id, x.product_attribute_id },
                        principalTable: "product_attributes",
                        principalColumns: new[] { "tenant_id", "product_attribute_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_product_variant_attribute_values_value",
                        columns: x => new { x.tenant_id, x.product_attribute_id, x.product_attribute_value_id },
                        principalTable: "product_attribute_values",
                        principalColumns: new[] { "tenant_id", "product_attribute_id", "product_attribute_value_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_product_variant_attribute_values_variant",
                        columns: x => new { x.tenant_id, x.product_id, x.product_variant_id },
                        principalTable: "product_variants",
                        principalColumns: new[] { "tenant_id", "product_id", "product_variant_id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "product_skus",
                columns: table => new
                {
                    product_sku_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_variant_id = table.Column<Guid>(type: "uuid", nullable: true),
                    product_packaging_option_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sku_code = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    barcode = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: true),
                    min_order_quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    max_order_quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_product_skus", x => x.product_sku_id);
                    table.CheckConstraint("ck_product_skus_max_order_quantity", "max_order_quantity IS NULL OR max_order_quantity >= min_order_quantity");
                    table.CheckConstraint("ck_product_skus_min_order_quantity", "min_order_quantity > 0");
                    table.ForeignKey(
                        name: "fk_product_skus_packaging",
                        columns: x => new { x.tenant_id, x.product_id, x.product_packaging_option_id },
                        principalTable: "product_packaging_options",
                        principalColumns: new[] { "tenant_id", "product_id", "product_packaging_option_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_product_skus_product",
                        columns: x => new { x.tenant_id, x.product_id },
                        principalTable: "products",
                        principalColumns: new[] { "tenant_id", "product_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_product_skus_variant",
                        columns: x => new { x.tenant_id, x.product_id, x.product_variant_id },
                        principalTable: "product_variants",
                        principalColumns: new[] { "tenant_id", "product_id", "product_variant_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "measurement_units",
                columns: new[] { "measurement_unit_id", "allows_decimal", "created_at", "display_order", "is_active", "symbol", "tenant_id", "unit_category", "unit_code", "unit_name", "updated_at" },
                values: new object[,]
                {
                    { new Guid("00000000-0000-0000-0000-000000003001"), true, new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), 10, true, "kg", null, "weight", "kg", "Kilogram", new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)) },
                    { new Guid("00000000-0000-0000-0000-000000003002"), false, new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), 20, true, "g", null, "weight", "g", "Gram", new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)) },
                    { new Guid("00000000-0000-0000-0000-000000003003"), true, new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), 30, true, "q", null, "weight", "q", "Quintal", new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)) },
                    { new Guid("00000000-0000-0000-0000-000000003004"), true, new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), 40, true, "ton", null, "weight", "ton", "Tonne", new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)) },
                    { new Guid("00000000-0000-0000-0000-000000003005"), true, new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), 50, true, "L", null, "volume", "l", "Litre", new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)) },
                    { new Guid("00000000-0000-0000-0000-000000003006"), false, new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), 60, true, "ml", null, "volume", "ml", "Millilitre", new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)) },
                    { new Guid("00000000-0000-0000-0000-000000003007"), false, new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), 70, true, "pcs", null, "count", "pcs", "Piece", new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)) },
                    { new Guid("00000000-0000-0000-0000-000000003008"), false, new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), 80, true, "pkt", null, "count", "packet", "Packet", new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)) },
                    { new Guid("00000000-0000-0000-0000-000000003009"), false, new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), 90, true, "box", null, "count", "box", "Box", new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)) },
                    { new Guid("00000000-0000-0000-0000-000000003010"), false, new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), 100, true, "bag", null, "count", "bag", "Bag", new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)) },
                    { new Guid("00000000-0000-0000-0000-000000003011"), false, new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), 110, true, "btl", null, "count", "bottle", "Bottle", new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)) },
                    { new Guid("00000000-0000-0000-0000-000000003012"), false, new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), 120, true, "doz", null, "count", "dozen", "Dozen", new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)) }
                });

            migrationBuilder.InsertData(
                table: "permissions",
                columns: new[] { "permission_id", "created_at", "permission_code", "permission_name" },
                values: new object[,]
                {
                    { new Guid("00000000-0000-0000-0000-000000000135"), new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "products.variants.view", "products variants view" },
                    { new Guid("00000000-0000-0000-0000-000000000136"), new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "products.variants.manage", "products variants manage" },
                    { new Guid("00000000-0000-0000-0000-000000000137"), new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "products.skus.view", "products skus view" },
                    { new Guid("00000000-0000-0000-0000-000000000138"), new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "products.skus.manage", "products skus manage" },
                    { new Guid("00000000-0000-0000-0000-000000000139"), new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "products.units.manage", "products units manage" },
                    { new Guid("00000000-0000-0000-0000-000000000140"), new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "products.packaging.manage", "products packaging manage" }
                });

            migrationBuilder.InsertData(
                table: "role_permissions",
                columns: new[] { "role_permission_id", "permission_id", "role_id" },
                values: new object[,]
                {
                    { new Guid("00000000-0000-0000-0000-000000001034"), new Guid("00000000-0000-0000-0000-000000000135"), new Guid("00000000-0000-0000-0000-000000000001") },
                    { new Guid("00000000-0000-0000-0000-000000001035"), new Guid("00000000-0000-0000-0000-000000000136"), new Guid("00000000-0000-0000-0000-000000000001") },
                    { new Guid("00000000-0000-0000-0000-000000001036"), new Guid("00000000-0000-0000-0000-000000000137"), new Guid("00000000-0000-0000-0000-000000000001") },
                    { new Guid("00000000-0000-0000-0000-000000001037"), new Guid("00000000-0000-0000-0000-000000000138"), new Guid("00000000-0000-0000-0000-000000000001") },
                    { new Guid("00000000-0000-0000-0000-000000001038"), new Guid("00000000-0000-0000-0000-000000000139"), new Guid("00000000-0000-0000-0000-000000000001") },
                    { new Guid("00000000-0000-0000-0000-000000001039"), new Guid("00000000-0000-0000-0000-000000000140"), new Guid("00000000-0000-0000-0000-000000000001") },
                    { new Guid("00000000-0000-0000-0000-000000001134"), new Guid("00000000-0000-0000-0000-000000000135"), new Guid("00000000-0000-0000-0000-000000000002") },
                    { new Guid("00000000-0000-0000-0000-000000001135"), new Guid("00000000-0000-0000-0000-000000000136"), new Guid("00000000-0000-0000-0000-000000000002") },
                    { new Guid("00000000-0000-0000-0000-000000001136"), new Guid("00000000-0000-0000-0000-000000000137"), new Guid("00000000-0000-0000-0000-000000000002") },
                    { new Guid("00000000-0000-0000-0000-000000001137"), new Guid("00000000-0000-0000-0000-000000000138"), new Guid("00000000-0000-0000-0000-000000000002") },
                    { new Guid("00000000-0000-0000-0000-000000001138"), new Guid("00000000-0000-0000-0000-000000000139"), new Guid("00000000-0000-0000-0000-000000000002") },
                    { new Guid("00000000-0000-0000-0000-000000001139"), new Guid("00000000-0000-0000-0000-000000000140"), new Guid("00000000-0000-0000-0000-000000000002") },
                    { new Guid("00000000-0000-0000-0000-000000001234"), new Guid("00000000-0000-0000-0000-000000000135"), new Guid("00000000-0000-0000-0000-000000000003") },
                    { new Guid("00000000-0000-0000-0000-000000001235"), new Guid("00000000-0000-0000-0000-000000000136"), new Guid("00000000-0000-0000-0000-000000000003") },
                    { new Guid("00000000-0000-0000-0000-000000001236"), new Guid("00000000-0000-0000-0000-000000000137"), new Guid("00000000-0000-0000-0000-000000000003") },
                    { new Guid("00000000-0000-0000-0000-000000001237"), new Guid("00000000-0000-0000-0000-000000000138"), new Guid("00000000-0000-0000-0000-000000000003") },
                    { new Guid("00000000-0000-0000-0000-000000001238"), new Guid("00000000-0000-0000-0000-000000000139"), new Guid("00000000-0000-0000-0000-000000000003") },
                    { new Guid("00000000-0000-0000-0000-000000001239"), new Guid("00000000-0000-0000-0000-000000000140"), new Guid("00000000-0000-0000-0000-000000000003") },
                    { new Guid("00000000-0000-0000-0000-000000001434"), new Guid("00000000-0000-0000-0000-000000000135"), new Guid("00000000-0000-0000-0000-000000000005") },
                    { new Guid("00000000-0000-0000-0000-000000001436"), new Guid("00000000-0000-0000-0000-000000000137"), new Guid("00000000-0000-0000-0000-000000000005") },
                    { new Guid("00000000-0000-0000-0000-000000001534"), new Guid("00000000-0000-0000-0000-000000000135"), new Guid("00000000-0000-0000-0000-000000000006") },
                    { new Guid("00000000-0000-0000-0000-000000001536"), new Guid("00000000-0000-0000-0000-000000000137"), new Guid("00000000-0000-0000-0000-000000000006") }
                });

            migrationBuilder.InsertData(
                table: "unit_conversions",
                columns: new[] { "unit_conversion_id", "created_at", "factor", "from_unit_id", "tenant_id", "to_unit_id", "unit_category" },
                values: new object[,]
                {
                    { new Guid("00000000-0000-0000-0000-000000003101"), new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), 1000m, new Guid("00000000-0000-0000-0000-000000003001"), null, new Guid("00000000-0000-0000-0000-000000003002"), "weight" },
                    { new Guid("00000000-0000-0000-0000-000000003102"), new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), 100m, new Guid("00000000-0000-0000-0000-000000003003"), null, new Guid("00000000-0000-0000-0000-000000003001"), "weight" },
                    { new Guid("00000000-0000-0000-0000-000000003103"), new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), 1000m, new Guid("00000000-0000-0000-0000-000000003004"), null, new Guid("00000000-0000-0000-0000-000000003001"), "weight" },
                    { new Guid("00000000-0000-0000-0000-000000003104"), new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), 1000m, new Guid("00000000-0000-0000-0000-000000003005"), null, new Guid("00000000-0000-0000-0000-000000003006"), "volume" },
                    { new Guid("00000000-0000-0000-0000-000000003105"), new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), 12m, new Guid("00000000-0000-0000-0000-000000003012"), null, new Guid("00000000-0000-0000-0000-000000003007"), "count" }
                });

            migrationBuilder.CreateIndex(
                name: "i_x_products_base_unit_id",
                table: "products",
                column: "base_unit_id");

            migrationBuilder.CreateIndex(
                name: "ux_measurement_units_tenant_id_unit_code",
                table: "measurement_units",
                columns: new[] { "tenant_id", "unit_code" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "i_x_product_packaging_options_pack_unit_id",
                table: "product_packaging_options",
                column: "pack_unit_id");

            migrationBuilder.CreateIndex(
                name: "i_x_product_packaging_options_selling_unit_id",
                table: "product_packaging_options",
                column: "selling_unit_id");

            migrationBuilder.CreateIndex(
                name: "i_x_product_packaging_options_tenant_id_product_id_inner_packag~",
                table: "product_packaging_options",
                columns: new[] { "tenant_id", "product_id", "inner_packaging_option_id" });

            migrationBuilder.CreateIndex(
                name: "ux_product_packaging_options_name",
                table: "product_packaging_options",
                columns: new[] { "tenant_id", "product_id", "product_variant_id", "packaging_name" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "i_x_product_skus_tenant_id_product_id_product_packaging_option_~",
                table: "product_skus",
                columns: new[] { "tenant_id", "product_id", "product_packaging_option_id" });

            migrationBuilder.CreateIndex(
                name: "ix_product_skus_sku_code_trgm",
                table: "product_skus",
                column: "sku_code")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "ux_product_skus_combination",
                table: "product_skus",
                columns: new[] { "tenant_id", "product_id", "product_variant_id", "product_packaging_option_id" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "ux_product_skus_tenant_id_barcode",
                table: "product_skus",
                columns: new[] { "tenant_id", "barcode" },
                unique: true,
                filter: "barcode IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_product_skus_tenant_id_sku_code",
                table: "product_skus",
                columns: new[] { "tenant_id", "sku_code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "i_x_product_variant_attribute_values_tenant_id_product_id_produ~",
                table: "product_variant_attribute_values",
                columns: new[] { "tenant_id", "product_id", "product_variant_id" });

            migrationBuilder.CreateIndex(
                name: "ix_product_variant_attribute_values_attribute_value",
                table: "product_variant_attribute_values",
                columns: new[] { "tenant_id", "product_attribute_id", "product_attribute_value_id" });

            migrationBuilder.CreateIndex(
                name: "ix_product_variant_attribute_values_product_attribute",
                table: "product_variant_attribute_values",
                columns: new[] { "tenant_id", "product_id", "product_attribute_id" });

            migrationBuilder.CreateIndex(
                name: "ux_product_variant_attribute_values_variant_attribute",
                table: "product_variant_attribute_values",
                columns: new[] { "tenant_id", "product_variant_id", "product_attribute_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_product_variants_normalized_name_trgm",
                table: "product_variants",
                column: "normalized_name")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "ux_product_variants_product_code",
                table: "product_variants",
                columns: new[] { "tenant_id", "product_id", "variant_code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_product_variants_product_name",
                table: "product_variants",
                columns: new[] { "tenant_id", "product_id", "normalized_name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "i_x_unit_conversions_from_unit_id_unit_category",
                table: "unit_conversions",
                columns: new[] { "from_unit_id", "unit_category" });

            migrationBuilder.CreateIndex(
                name: "i_x_unit_conversions_to_unit_id_unit_category",
                table: "unit_conversions",
                columns: new[] { "to_unit_id", "unit_category" });

            migrationBuilder.CreateIndex(
                name: "ux_unit_conversions_pair",
                table: "unit_conversions",
                columns: new[] { "tenant_id", "from_unit_id", "to_unit_id" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.AddForeignKey(
                name: "f_k_products_measurement_units_base_unit_id",
                table: "products",
                column: "base_unit_id",
                principalTable: "measurement_units",
                principalColumn: "measurement_unit_id",
                onDelete: ReferentialAction.Restrict);

            // System units and conversions (tenant_id NULL) are readable by every business but writable by none.
            migrationBuilder.Sql("""
                ALTER TABLE measurement_units ENABLE ROW LEVEL SECURITY; ALTER TABLE measurement_units FORCE ROW LEVEL SECURITY;
                CREATE POLICY measurement_units_isolation ON measurement_units USING (tenant_id IS NULL OR tenant_id = current_tenant_id()) WITH CHECK (tenant_id = current_tenant_id());
                ALTER TABLE unit_conversions ENABLE ROW LEVEL SECURITY; ALTER TABLE unit_conversions FORCE ROW LEVEL SECURITY;
                CREATE POLICY unit_conversions_isolation ON unit_conversions USING (tenant_id IS NULL OR tenant_id = current_tenant_id()) WITH CHECK (tenant_id = current_tenant_id());
                ALTER TABLE product_variants ENABLE ROW LEVEL SECURITY; ALTER TABLE product_variants FORCE ROW LEVEL SECURITY;
                CREATE POLICY product_variants_isolation ON product_variants USING (tenant_id = current_tenant_id()) WITH CHECK (tenant_id = current_tenant_id());
                ALTER TABLE product_variant_attribute_values ENABLE ROW LEVEL SECURITY; ALTER TABLE product_variant_attribute_values FORCE ROW LEVEL SECURITY;
                CREATE POLICY product_variant_attribute_values_isolation ON product_variant_attribute_values USING (tenant_id = current_tenant_id()) WITH CHECK (tenant_id = current_tenant_id());
                ALTER TABLE product_packaging_options ENABLE ROW LEVEL SECURITY; ALTER TABLE product_packaging_options FORCE ROW LEVEL SECURITY;
                CREATE POLICY product_packaging_options_isolation ON product_packaging_options USING (tenant_id = current_tenant_id()) WITH CHECK (tenant_id = current_tenant_id());
                ALTER TABLE product_skus ENABLE ROW LEVEL SECURITY; ALTER TABLE product_skus FORCE ROW LEVEL SECURITY;
                CREATE POLICY product_skus_isolation ON product_skus USING (tenant_id = current_tenant_id()) WITH CHECK (tenant_id = current_tenant_id());
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "f_k_products_measurement_units_base_unit_id",
                table: "products");

            migrationBuilder.DropTable(
                name: "product_skus");

            migrationBuilder.DropTable(
                name: "product_variant_attribute_values");

            migrationBuilder.DropTable(
                name: "unit_conversions");

            migrationBuilder.DropTable(
                name: "product_packaging_options");

            migrationBuilder.DropTable(
                name: "measurement_units");

            migrationBuilder.DropTable(
                name: "product_variants");

            migrationBuilder.DropIndex(
                name: "i_x_products_base_unit_id",
                table: "products");

            migrationBuilder.DropUniqueConstraint(
                name: "ux_product_attribute_assignments_product_attribute",
                table: "product_attribute_assignments");

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001034"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001035"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001036"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001037"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001038"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001039"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001134"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001135"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001136"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001137"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001138"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001139"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001234"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001235"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001236"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001237"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001238"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001239"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001434"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001436"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001534"));

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001536"));

            migrationBuilder.DeleteData(
                table: "permissions",
                keyColumn: "permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000000135"));

            migrationBuilder.DeleteData(
                table: "permissions",
                keyColumn: "permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000000136"));

            migrationBuilder.DeleteData(
                table: "permissions",
                keyColumn: "permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000000137"));

            migrationBuilder.DeleteData(
                table: "permissions",
                keyColumn: "permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000000138"));

            migrationBuilder.DeleteData(
                table: "permissions",
                keyColumn: "permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000000139"));

            migrationBuilder.DeleteData(
                table: "permissions",
                keyColumn: "permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000000140"));

            migrationBuilder.DropColumn(
                name: "base_unit_id",
                table: "products");

            migrationBuilder.CreateIndex(
                name: "ux_product_attribute_assignments_product_attribute",
                table: "product_attribute_assignments",
                columns: new[] { "tenant_id", "product_id", "product_attribute_id" },
                unique: true);
        }
    }
}
