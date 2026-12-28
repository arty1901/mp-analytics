using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MpAnalytics.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSyncFreshnessAndCleanupIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_raw_payloads_account_endpoint_fetched",
                table: "raw_payloads");

            migrationBuilder.CreateIndex(
                name: "ix_supplies_account_updated_at",
                table: "supplies",
                columns: new[] { "account_id", "updated_at" });

            migrationBuilder.CreateIndex(
                name: "ix_stocks_snapshot_captured_at",
                table: "stocks_snapshot",
                column: "captured_at");

            migrationBuilder.CreateIndex(
                name: "ix_search_query_daily_account_updated_at",
                table: "search_query_daily",
                columns: new[] { "account_id", "updated_at" });

            migrationBuilder.CreateIndex(
                name: "ix_reviews_account_updated_at",
                table: "reviews",
                columns: new[] { "account_id", "updated_at" });

            migrationBuilder.CreateIndex(
                name: "IX_raw_payloads_account_id",
                table: "raw_payloads",
                column: "account_id");

            migrationBuilder.CreateIndex(
                name: "ix_questions_account_updated_at",
                table: "questions",
                columns: new[] { "account_id", "updated_at" });

            migrationBuilder.CreateIndex(
                name: "ix_prices_snapshot_captured_at",
                table: "prices_snapshot",
                column: "captured_at");

            migrationBuilder.CreateIndex(
                name: "ix_funnel_daily_account_updated_at",
                table: "funnel_daily",
                columns: new[] { "account_id", "updated_at" });

            migrationBuilder.CreateIndex(
                name: "ix_finance_operations_account_updated_at",
                table: "finance_operations",
                columns: new[] { "account_id", "updated_at" });

            migrationBuilder.CreateIndex(
                name: "ix_competitor_prices_account_updated_at",
                table: "competitor_prices",
                columns: new[] { "account_id", "updated_at" });

            migrationBuilder.CreateIndex(
                name: "ix_ad_stats_daily_account_updated_at",
                table: "ad_stats_daily",
                columns: new[] { "account_id", "updated_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_supplies_account_updated_at",
                table: "supplies");

            migrationBuilder.DropIndex(
                name: "ix_stocks_snapshot_captured_at",
                table: "stocks_snapshot");

            migrationBuilder.DropIndex(
                name: "ix_search_query_daily_account_updated_at",
                table: "search_query_daily");

            migrationBuilder.DropIndex(
                name: "ix_reviews_account_updated_at",
                table: "reviews");

            migrationBuilder.DropIndex(
                name: "IX_raw_payloads_account_id",
                table: "raw_payloads");

            migrationBuilder.DropIndex(
                name: "ix_questions_account_updated_at",
                table: "questions");

            migrationBuilder.DropIndex(
                name: "ix_prices_snapshot_captured_at",
                table: "prices_snapshot");

            migrationBuilder.DropIndex(
                name: "ix_funnel_daily_account_updated_at",
                table: "funnel_daily");

            migrationBuilder.DropIndex(
                name: "ix_finance_operations_account_updated_at",
                table: "finance_operations");

            migrationBuilder.DropIndex(
                name: "ix_competitor_prices_account_updated_at",
                table: "competitor_prices");

            migrationBuilder.DropIndex(
                name: "ix_ad_stats_daily_account_updated_at",
                table: "ad_stats_daily");

            migrationBuilder.CreateIndex(
                name: "ix_raw_payloads_account_endpoint_fetched",
                table: "raw_payloads",
                columns: new[] { "account_id", "endpoint", "fetched_at" });
        }
    }
}
