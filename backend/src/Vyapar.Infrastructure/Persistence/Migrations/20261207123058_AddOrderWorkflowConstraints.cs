using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1861 // Generated migration reuses constant column arrays

namespace Vyapar.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddOrderWorkflowConstraints : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                table: "role_permissions",
                columns: new[] { "role_permission_id", "permission_id", "role_id" },
                values: new object[] { new Guid("00000000-0000-0000-0000-000000001336"), new Guid("00000000-0000-0000-0000-000000000137"), new Guid("00000000-0000-0000-0000-000000000004") });

            migrationBuilder.AddCheckConstraint(
                name: "ck_order_status_history_new_status",
                table: "order_status_history",
                sql: "new_status IN ('draft','pending_confirmation','confirmed','processing','ready_for_collection','completed','cancelled')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_order_status_history_previous_status",
                table: "order_status_history",
                sql: "previous_status IS NULL OR previous_status IN ('draft','pending_confirmation','confirmed','processing','ready_for_collection','completed','cancelled')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_order_status_history_new_status",
                table: "order_status_history");

            migrationBuilder.DropCheckConstraint(
                name: "ck_order_status_history_previous_status",
                table: "order_status_history");

            migrationBuilder.DeleteData(
                table: "role_permissions",
                keyColumn: "role_permission_id",
                keyValue: new Guid("00000000-0000-0000-0000-000000001336"));
        }
    }
}
