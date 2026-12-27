using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MpAnalytics.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSprint5Dashboards : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ads_synced",
                table: "sync_runs",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "campaign",
                table: "report_jobs",
                type: "character varying(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "category",
                table: "report_jobs",
                type: "character varying(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "sku",
                table: "report_jobs",
                type: "character varying(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "warehouse",
                table: "report_jobs",
                type: "character varying(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ad_stats_daily",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    marketplace = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    stat_date = table.Column<DateOnly>(type: "date", nullable: false),
                    campaign_external_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    campaign_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    product_id = table.Column<Guid>(type: "uuid", nullable: true),
                    product_external_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    impressions = table.Column<int>(type: "integer", nullable: false),
                    clicks = table.Column<int>(type: "integer", nullable: false),
                    spend = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    attributed_revenue = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    orders = table.Column<int>(type: "integer", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ad_stats_daily", x => x.id);
                    table.ForeignKey(
                        name: "FK_ad_stats_daily_accounts_account_id",
                        column: x => x.account_id,
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ad_stats_daily_products_product_id",
                        column: x => x.product_id,
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "ix_ad_stats_daily_account_date",
                table: "ad_stats_daily",
                columns: new[] { "account_id", "stat_date" });

            migrationBuilder.CreateIndex(
                name: "ix_ad_stats_daily_date_marketplace",
                table: "ad_stats_daily",
                columns: new[] { "stat_date", "marketplace" });

            migrationBuilder.CreateIndex(
                name: "IX_ad_stats_daily_product_id",
                table: "ad_stats_daily",
                column: "product_id");

            migrationBuilder.CreateIndex(
                name: "ux_ad_stats_daily_account_date_campaign_product",
                table: "ad_stats_daily",
                columns: new[] { "account_id", "stat_date", "campaign_external_id", "product_external_id" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ad_stats_daily");

            migrationBuilder.DropColumn(
                name: "ads_synced",
                table: "sync_runs");

            migrationBuilder.DropColumn(
                name: "campaign",
                table: "report_jobs");

            migrationBuilder.DropColumn(
                name: "category",
                table: "report_jobs");

            migrationBuilder.DropColumn(
                name: "sku",
                table: "report_jobs");

            migrationBuilder.DropColumn(
                name: "warehouse",
                table: "report_jobs");
        }
    }
}
