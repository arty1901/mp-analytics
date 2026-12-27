using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MpAnalytics.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddMetricsAndSyncIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_orders_account_ordered_at",
                table: "orders");

            migrationBuilder.CreateIndex(
                name: "ix_sync_runs_account_status_type_finished_at",
                table: "sync_runs",
                columns: new[] { "account_id", "status", "type", "finished_at" });

            migrationBuilder.CreateIndex(
                name: "ix_sales_account_updated_at",
                table: "sales",
                columns: new[] { "account_id", "updated_at" });

            migrationBuilder.CreateIndex(
                name: "ix_sales_sold_at",
                table: "sales",
                column: "sold_at");

            migrationBuilder.CreateIndex(
                name: "ix_products_account_updated_at",
                table: "products",
                columns: new[] { "account_id", "updated_at" });

            migrationBuilder.CreateIndex(
                name: "ix_orders_account_updated_at",
                table: "orders",
                columns: new[] { "account_id", "updated_at" });

            migrationBuilder.CreateIndex(
                name: "ix_order_items_ordered_at",
                table: "order_items",
                column: "ordered_at");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_sync_runs_account_status_type_finished_at",
                table: "sync_runs");

            migrationBuilder.DropIndex(
                name: "ix_sales_account_updated_at",
                table: "sales");

            migrationBuilder.DropIndex(
                name: "ix_sales_sold_at",
                table: "sales");

            migrationBuilder.DropIndex(
                name: "ix_products_account_updated_at",
                table: "products");

            migrationBuilder.DropIndex(
                name: "ix_orders_account_updated_at",
                table: "orders");

            migrationBuilder.DropIndex(
                name: "ix_order_items_ordered_at",
                table: "order_items");

            migrationBuilder.CreateIndex(
                name: "ix_orders_account_ordered_at",
                table: "orders",
                columns: new[] { "account_id", "ordered_at" });
        }
    }
}
