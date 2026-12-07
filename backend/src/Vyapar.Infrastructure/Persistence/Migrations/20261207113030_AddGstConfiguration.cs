#pragma warning disable CA1861 // EF-generated migration arrays
﻿using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Vyapar.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddGstConfiguration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddUniqueConstraint(
                name: "a_k_product_skus_tenant_id_product_id_product_sku_id",
                table: "product_skus",
                columns: new[] { "tenant_id", "product_id", "product_sku_id" });

            migrationBuilder.CreateTable(
                name: "gst_tax_rates",
                columns: table => new
                {
                    gst_tax_rate_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    shop_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rate_code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    rate_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    rate_percentage = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    effective_from = table.Column<DateOnly>(type: "date", nullable: false),
                    effective_to = table.Column<DateOnly>(type: "date", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_gst_tax_rates", x => x.gst_tax_rate_id);
                    table.UniqueConstraint("a_k_gst_tax_rates_tenant_id_shop_id_gst_tax_rate_id", x => new { x.tenant_id, x.shop_id, x.gst_tax_rate_id });
                    table.CheckConstraint("ck_gst_tax_rates_code", "rate_code ~ '^[A-Z0-9_-]{1,30}$'");
                    table.CheckConstraint("ck_gst_tax_rates_dates", "effective_to IS NULL OR effective_to >= effective_from");
                    table.CheckConstraint("ck_gst_tax_rates_percentage", "rate_percentage BETWEEN 0 AND 100");
                    table.ForeignKey(
                        name: "fk_gst_tax_rates_shop",
                        columns: x => new { x.tenant_id, x.shop_id },
                        principalTable: "shops",
                        principalColumns: new[] { "tenant_id", "shop_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "product_tax_configurations",
                columns: table => new
                {
                    product_tax_configuration_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    shop_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_sku_id = table.Column<Guid>(type: "uuid", nullable: true),
                    gst_tax_rate_id = table.Column<Guid>(type: "uuid", nullable: true),
                    is_tax_exempt = table.Column<bool>(type: "boolean", nullable: false),
                    hsn_sac_code = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("p_k_product_tax_configurations", x => x.product_tax_configuration_id);
                    table.CheckConstraint("ck_product_tax_configurations_hsn_sac", "hsn_sac_code IS NULL OR hsn_sac_code ~ '^[0-9]{4,8}$'");
                    table.CheckConstraint("ck_product_tax_configurations_rate_or_exempt", "(is_tax_exempt AND gst_tax_rate_id IS NULL) OR (NOT is_tax_exempt AND gst_tax_rate_id IS NOT NULL)");
                    table.ForeignKey(
                        name: "fk_product_tax_configurations_product",
                        columns: x => new { x.tenant_id, x.product_id },
                        principalTable: "products",
                        principalColumns: new[] { "tenant_id", "product_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_product_tax_configurations_rate",
                        columns: x => new { x.tenant_id, x.shop_id, x.gst_tax_rate_id },
                        principalTable: "gst_tax_rates",
                        principalColumns: new[] { "tenant_id", "shop_id", "gst_tax_rate_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_product_tax_configurations_shop",
                        columns: x => new { x.tenant_id, x.shop_id },
                        principalTable: "shops",
                        principalColumns: new[] { "tenant_id", "shop_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_product_tax_configurations_sku",
                        columns: x => new { x.tenant_id, x.product_id, x.product_sku_id },
                        principalTable: "product_skus",
                        principalColumns: new[] { "tenant_id", "product_id", "product_sku_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_gst_tax_rates_shop_effective",
                table: "gst_tax_rates",
                columns: new[] { "tenant_id", "shop_id", "effective_from", "effective_to" });

            migrationBuilder.CreateIndex(
                name: "ux_gst_tax_rates_shop_code_from",
                table: "gst_tax_rates",
                columns: new[] { "tenant_id", "shop_id", "rate_code", "effective_from" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "i_x_product_tax_configurations_tenant_id_product_id_product_sku~",
                table: "product_tax_configurations",
                columns: new[] { "tenant_id", "product_id", "product_sku_id" });

            migrationBuilder.CreateIndex(
                name: "i_x_product_tax_configurations_tenant_id_shop_id_gst_tax_rate_id",
                table: "product_tax_configurations",
                columns: new[] { "tenant_id", "shop_id", "gst_tax_rate_id" });

            migrationBuilder.CreateIndex(
                name: "ix_product_tax_configurations_product",
                table: "product_tax_configurations",
                columns: new[] { "tenant_id", "shop_id", "product_id" });

            migrationBuilder.CreateIndex(
                name: "ux_product_tax_configurations_target",
                table: "product_tax_configurations",
                columns: new[] { "tenant_id", "shop_id", "product_id", "product_sku_id" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.Sql("""
                ALTER TABLE gst_tax_rates ENABLE ROW LEVEL SECURITY;
                ALTER TABLE gst_tax_rates FORCE ROW LEVEL SECURITY;
                CREATE POLICY gst_tax_rates_isolation ON gst_tax_rates
                    USING (tenant_id = current_tenant_id())
                    WITH CHECK (tenant_id = current_tenant_id());

                ALTER TABLE product_tax_configurations ENABLE ROW LEVEL SECURITY;
                ALTER TABLE product_tax_configurations FORCE ROW LEVEL SECURITY;
                CREATE POLICY product_tax_configurations_isolation ON product_tax_configurations
                    USING (tenant_id = current_tenant_id())
                    WITH CHECK (tenant_id = current_tenant_id());

                ALTER TABLE gst_tax_rates
                    ADD CONSTRAINT ex_gst_tax_rates_shop_code_dates
                    EXCLUDE USING gist (
                        tenant_id WITH =,
                        shop_id WITH =,
                        rate_code WITH =,
                        daterange(effective_from, effective_to + 1, '[)') WITH &&
                    );

                CREATE FUNCTION protect_gst_tax_rate_history() RETURNS trigger
                LANGUAGE plpgsql AS $$
                BEGIN
                    IF TG_OP = 'DELETE' THEN
                        RAISE EXCEPTION 'GST tax rate versions cannot be deleted';
                    END IF;

                    IF OLD.effective_from <= CURRENT_DATE AND (
                        NEW.rate_code IS DISTINCT FROM OLD.rate_code
                        OR NEW.rate_percentage IS DISTINCT FROM OLD.rate_percentage
                        OR NEW.effective_from IS DISTINCT FROM OLD.effective_from
                    ) THEN
                        RAISE EXCEPTION 'Started GST tax rate terms cannot be changed';
                    END IF;

                    IF OLD.effective_from > CURRENT_DATE
                        AND NEW.effective_from <= CURRENT_DATE
                        AND (NEW.rate_percentage IS DISTINCT FROM OLD.rate_percentage
                            OR NEW.effective_from IS DISTINCT FROM OLD.effective_from
                            OR NEW.effective_to IS DISTINCT FROM OLD.effective_to) THEN
                        RAISE EXCEPTION 'Scheduled GST tax rates cannot be moved into the past';
                    END IF;

                    IF OLD.effective_from <= CURRENT_DATE
                        AND NEW.effective_to IS DISTINCT FROM OLD.effective_to
                        AND ((OLD.effective_to IS NOT NULL AND OLD.effective_to < CURRENT_DATE)
                            OR (NEW.effective_to IS NOT NULL AND NEW.effective_to < CURRENT_DATE)) THEN
                        RAISE EXCEPTION 'Expired GST rate periods cannot be changed';
                    END IF;

                    RETURN NEW;
                END;
                $$;

                CREATE TRIGGER gst_tax_rates_history_guard
                    BEFORE UPDATE OR DELETE ON gst_tax_rates
                    FOR EACH ROW EXECUTE FUNCTION protect_gst_tax_rate_history();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER gst_tax_rates_history_guard ON gst_tax_rates;
                DROP FUNCTION protect_gst_tax_rate_history();
                ALTER TABLE gst_tax_rates DROP CONSTRAINT ex_gst_tax_rates_shop_code_dates;
                DROP POLICY product_tax_configurations_isolation ON product_tax_configurations;
                DROP POLICY gst_tax_rates_isolation ON gst_tax_rates;
                """);

            migrationBuilder.DropTable(
                name: "product_tax_configurations");

            migrationBuilder.DropTable(
                name: "gst_tax_rates");

            migrationBuilder.DropUniqueConstraint(
                name: "a_k_product_skus_tenant_id_product_id_product_sku_id",
                table: "product_skus");
        }
    }
}
