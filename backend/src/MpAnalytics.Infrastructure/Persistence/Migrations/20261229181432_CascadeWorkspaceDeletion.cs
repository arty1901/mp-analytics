using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MpAnalytics.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CascadeWorkspaceDeletion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_accounts_workspaces_workspace_id",
                table: "accounts");

            migrationBuilder.DropForeignKey(
                name: "FK_ad_stats_daily_accounts_account_id",
                table: "ad_stats_daily");

            migrationBuilder.DropForeignKey(
                name: "FK_ai_messages_workspaces_workspace_id",
                table: "ai_messages");

            migrationBuilder.DropForeignKey(
                name: "FK_ai_usage_workspaces_workspace_id",
                table: "ai_usage");

            migrationBuilder.DropForeignKey(
                name: "FK_alert_rules_workspaces_workspace_id",
                table: "alert_rules");

            migrationBuilder.DropForeignKey(
                name: "FK_alerts_workspaces_workspace_id",
                table: "alerts");

            migrationBuilder.DropForeignKey(
                name: "FK_competitor_prices_accounts_account_id",
                table: "competitor_prices");

            migrationBuilder.DropForeignKey(
                name: "FK_cost_history_workspaces_workspace_id",
                table: "cost_history");

            migrationBuilder.DropForeignKey(
                name: "FK_cost_imports_workspaces_workspace_id",
                table: "cost_imports");

            migrationBuilder.DropForeignKey(
                name: "FK_finance_operations_accounts_account_id",
                table: "finance_operations");

            migrationBuilder.DropForeignKey(
                name: "FK_funnel_daily_accounts_account_id",
                table: "funnel_daily");

            migrationBuilder.DropForeignKey(
                name: "FK_order_items_accounts_account_id",
                table: "order_items");

            migrationBuilder.DropForeignKey(
                name: "FK_order_items_products_product_id",
                table: "order_items");

            migrationBuilder.DropForeignKey(
                name: "FK_orders_accounts_account_id",
                table: "orders");

            migrationBuilder.DropForeignKey(
                name: "FK_prices_snapshot_accounts_account_id",
                table: "prices_snapshot");

            migrationBuilder.DropForeignKey(
                name: "FK_prices_snapshot_products_product_id",
                table: "prices_snapshot");

            migrationBuilder.DropForeignKey(
                name: "FK_product_link_history_product_links_link_id",
                table: "product_link_history");

            migrationBuilder.DropForeignKey(
                name: "FK_product_link_history_workspaces_workspace_id",
                table: "product_link_history");

            migrationBuilder.DropForeignKey(
                name: "FK_product_links_products_ozon_product_id",
                table: "product_links");

            migrationBuilder.DropForeignKey(
                name: "FK_product_links_products_wb_product_id",
                table: "product_links");

            migrationBuilder.DropForeignKey(
                name: "FK_product_links_workspaces_workspace_id",
                table: "product_links");

            migrationBuilder.DropForeignKey(
                name: "FK_products_accounts_account_id",
                table: "products");

            migrationBuilder.DropForeignKey(
                name: "FK_questions_accounts_account_id",
                table: "questions");

            migrationBuilder.DropForeignKey(
                name: "FK_raw_payloads_accounts_account_id",
                table: "raw_payloads");

            migrationBuilder.DropForeignKey(
                name: "FK_report_jobs_workspaces_workspace_id",
                table: "report_jobs");

            migrationBuilder.DropForeignKey(
                name: "FK_reviews_accounts_account_id",
                table: "reviews");

            migrationBuilder.DropForeignKey(
                name: "FK_sales_accounts_account_id",
                table: "sales");

            migrationBuilder.DropForeignKey(
                name: "FK_sales_products_product_id",
                table: "sales");

            migrationBuilder.DropForeignKey(
                name: "FK_search_query_daily_accounts_account_id",
                table: "search_query_daily");

            migrationBuilder.DropForeignKey(
                name: "FK_stocks_snapshot_accounts_account_id",
                table: "stocks_snapshot");

            migrationBuilder.DropForeignKey(
                name: "FK_stocks_snapshot_products_product_id",
                table: "stocks_snapshot");

            migrationBuilder.DropForeignKey(
                name: "FK_supplies_accounts_account_id",
                table: "supplies");

            migrationBuilder.DropForeignKey(
                name: "FK_sync_runs_accounts_account_id",
                table: "sync_runs");

            migrationBuilder.AddForeignKey(
                name: "FK_accounts_workspaces_workspace_id",
                table: "accounts",
                column: "workspace_id",
                principalTable: "workspaces",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_ad_stats_daily_accounts_account_id",
                table: "ad_stats_daily",
                column: "account_id",
                principalTable: "accounts",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_ai_messages_workspaces_workspace_id",
                table: "ai_messages",
                column: "workspace_id",
                principalTable: "workspaces",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_ai_usage_workspaces_workspace_id",
                table: "ai_usage",
                column: "workspace_id",
                principalTable: "workspaces",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_alert_rules_workspaces_workspace_id",
                table: "alert_rules",
                column: "workspace_id",
                principalTable: "workspaces",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_alerts_workspaces_workspace_id",
                table: "alerts",
                column: "workspace_id",
                principalTable: "workspaces",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_competitor_prices_accounts_account_id",
                table: "competitor_prices",
                column: "account_id",
                principalTable: "accounts",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_cost_history_workspaces_workspace_id",
                table: "cost_history",
                column: "workspace_id",
                principalTable: "workspaces",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_cost_imports_workspaces_workspace_id",
                table: "cost_imports",
                column: "workspace_id",
                principalTable: "workspaces",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_finance_operations_accounts_account_id",
                table: "finance_operations",
                column: "account_id",
                principalTable: "accounts",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_funnel_daily_accounts_account_id",
                table: "funnel_daily",
                column: "account_id",
                principalTable: "accounts",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_order_items_accounts_account_id",
                table: "order_items",
                column: "account_id",
                principalTable: "accounts",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_order_items_products_product_id",
                table: "order_items",
                column: "product_id",
                principalTable: "products",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_orders_accounts_account_id",
                table: "orders",
                column: "account_id",
                principalTable: "accounts",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_prices_snapshot_accounts_account_id",
                table: "prices_snapshot",
                column: "account_id",
                principalTable: "accounts",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_prices_snapshot_products_product_id",
                table: "prices_snapshot",
                column: "product_id",
                principalTable: "products",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_product_link_history_product_links_link_id",
                table: "product_link_history",
                column: "link_id",
                principalTable: "product_links",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_product_link_history_workspaces_workspace_id",
                table: "product_link_history",
                column: "workspace_id",
                principalTable: "workspaces",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_product_links_products_ozon_product_id",
                table: "product_links",
                column: "ozon_product_id",
                principalTable: "products",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_product_links_products_wb_product_id",
                table: "product_links",
                column: "wb_product_id",
                principalTable: "products",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_product_links_workspaces_workspace_id",
                table: "product_links",
                column: "workspace_id",
                principalTable: "workspaces",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_products_accounts_account_id",
                table: "products",
                column: "account_id",
                principalTable: "accounts",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_questions_accounts_account_id",
                table: "questions",
                column: "account_id",
                principalTable: "accounts",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_raw_payloads_accounts_account_id",
                table: "raw_payloads",
                column: "account_id",
                principalTable: "accounts",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_report_jobs_workspaces_workspace_id",
                table: "report_jobs",
                column: "workspace_id",
                principalTable: "workspaces",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_reviews_accounts_account_id",
                table: "reviews",
                column: "account_id",
                principalTable: "accounts",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_sales_accounts_account_id",
                table: "sales",
                column: "account_id",
                principalTable: "accounts",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_sales_products_product_id",
                table: "sales",
                column: "product_id",
                principalTable: "products",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_search_query_daily_accounts_account_id",
                table: "search_query_daily",
                column: "account_id",
                principalTable: "accounts",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_stocks_snapshot_accounts_account_id",
                table: "stocks_snapshot",
                column: "account_id",
                principalTable: "accounts",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_stocks_snapshot_products_product_id",
                table: "stocks_snapshot",
                column: "product_id",
                principalTable: "products",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_supplies_accounts_account_id",
                table: "supplies",
                column: "account_id",
                principalTable: "accounts",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_sync_runs_accounts_account_id",
                table: "sync_runs",
                column: "account_id",
                principalTable: "accounts",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_accounts_workspaces_workspace_id",
                table: "accounts");

            migrationBuilder.DropForeignKey(
                name: "FK_ad_stats_daily_accounts_account_id",
                table: "ad_stats_daily");

            migrationBuilder.DropForeignKey(
                name: "FK_ai_messages_workspaces_workspace_id",
                table: "ai_messages");

            migrationBuilder.DropForeignKey(
                name: "FK_ai_usage_workspaces_workspace_id",
                table: "ai_usage");

            migrationBuilder.DropForeignKey(
                name: "FK_alert_rules_workspaces_workspace_id",
                table: "alert_rules");

            migrationBuilder.DropForeignKey(
                name: "FK_alerts_workspaces_workspace_id",
                table: "alerts");

            migrationBuilder.DropForeignKey(
                name: "FK_competitor_prices_accounts_account_id",
                table: "competitor_prices");

            migrationBuilder.DropForeignKey(
                name: "FK_cost_history_workspaces_workspace_id",
                table: "cost_history");

            migrationBuilder.DropForeignKey(
                name: "FK_cost_imports_workspaces_workspace_id",
                table: "cost_imports");

            migrationBuilder.DropForeignKey(
                name: "FK_finance_operations_accounts_account_id",
                table: "finance_operations");

            migrationBuilder.DropForeignKey(
                name: "FK_funnel_daily_accounts_account_id",
                table: "funnel_daily");

            migrationBuilder.DropForeignKey(
                name: "FK_order_items_accounts_account_id",
                table: "order_items");

            migrationBuilder.DropForeignKey(
                name: "FK_order_items_products_product_id",
                table: "order_items");

            migrationBuilder.DropForeignKey(
                name: "FK_orders_accounts_account_id",
                table: "orders");

            migrationBuilder.DropForeignKey(
                name: "FK_prices_snapshot_accounts_account_id",
                table: "prices_snapshot");

            migrationBuilder.DropForeignKey(
                name: "FK_prices_snapshot_products_product_id",
                table: "prices_snapshot");

            migrationBuilder.DropForeignKey(
                name: "FK_product_link_history_product_links_link_id",
                table: "product_link_history");

            migrationBuilder.DropForeignKey(
                name: "FK_product_link_history_workspaces_workspace_id",
                table: "product_link_history");

            migrationBuilder.DropForeignKey(
                name: "FK_product_links_products_ozon_product_id",
                table: "product_links");

            migrationBuilder.DropForeignKey(
                name: "FK_product_links_products_wb_product_id",
                table: "product_links");

            migrationBuilder.DropForeignKey(
                name: "FK_product_links_workspaces_workspace_id",
                table: "product_links");

            migrationBuilder.DropForeignKey(
                name: "FK_products_accounts_account_id",
                table: "products");

            migrationBuilder.DropForeignKey(
                name: "FK_questions_accounts_account_id",
                table: "questions");

            migrationBuilder.DropForeignKey(
                name: "FK_raw_payloads_accounts_account_id",
                table: "raw_payloads");

            migrationBuilder.DropForeignKey(
                name: "FK_report_jobs_workspaces_workspace_id",
                table: "report_jobs");

            migrationBuilder.DropForeignKey(
                name: "FK_reviews_accounts_account_id",
                table: "reviews");

            migrationBuilder.DropForeignKey(
                name: "FK_sales_accounts_account_id",
                table: "sales");

            migrationBuilder.DropForeignKey(
                name: "FK_sales_products_product_id",
                table: "sales");

            migrationBuilder.DropForeignKey(
                name: "FK_search_query_daily_accounts_account_id",
                table: "search_query_daily");

            migrationBuilder.DropForeignKey(
                name: "FK_stocks_snapshot_accounts_account_id",
                table: "stocks_snapshot");

            migrationBuilder.DropForeignKey(
                name: "FK_stocks_snapshot_products_product_id",
                table: "stocks_snapshot");

            migrationBuilder.DropForeignKey(
                name: "FK_supplies_accounts_account_id",
                table: "supplies");

            migrationBuilder.DropForeignKey(
                name: "FK_sync_runs_accounts_account_id",
                table: "sync_runs");

            migrationBuilder.AddForeignKey(
                name: "FK_accounts_workspaces_workspace_id",
                table: "accounts",
                column: "workspace_id",
                principalTable: "workspaces",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ad_stats_daily_accounts_account_id",
                table: "ad_stats_daily",
                column: "account_id",
                principalTable: "accounts",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ai_messages_workspaces_workspace_id",
                table: "ai_messages",
                column: "workspace_id",
                principalTable: "workspaces",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ai_usage_workspaces_workspace_id",
                table: "ai_usage",
                column: "workspace_id",
                principalTable: "workspaces",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_alert_rules_workspaces_workspace_id",
                table: "alert_rules",
                column: "workspace_id",
                principalTable: "workspaces",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_alerts_workspaces_workspace_id",
                table: "alerts",
                column: "workspace_id",
                principalTable: "workspaces",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_competitor_prices_accounts_account_id",
                table: "competitor_prices",
                column: "account_id",
                principalTable: "accounts",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_cost_history_workspaces_workspace_id",
                table: "cost_history",
                column: "workspace_id",
                principalTable: "workspaces",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_cost_imports_workspaces_workspace_id",
                table: "cost_imports",
                column: "workspace_id",
                principalTable: "workspaces",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_finance_operations_accounts_account_id",
                table: "finance_operations",
                column: "account_id",
                principalTable: "accounts",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_funnel_daily_accounts_account_id",
                table: "funnel_daily",
                column: "account_id",
                principalTable: "accounts",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_order_items_accounts_account_id",
                table: "order_items",
                column: "account_id",
                principalTable: "accounts",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_order_items_products_product_id",
                table: "order_items",
                column: "product_id",
                principalTable: "products",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_orders_accounts_account_id",
                table: "orders",
                column: "account_id",
                principalTable: "accounts",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_prices_snapshot_accounts_account_id",
                table: "prices_snapshot",
                column: "account_id",
                principalTable: "accounts",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_prices_snapshot_products_product_id",
                table: "prices_snapshot",
                column: "product_id",
                principalTable: "products",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_product_link_history_product_links_link_id",
                table: "product_link_history",
                column: "link_id",
                principalTable: "product_links",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_product_link_history_workspaces_workspace_id",
                table: "product_link_history",
                column: "workspace_id",
                principalTable: "workspaces",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_product_links_products_ozon_product_id",
                table: "product_links",
                column: "ozon_product_id",
                principalTable: "products",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_product_links_products_wb_product_id",
                table: "product_links",
                column: "wb_product_id",
                principalTable: "products",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_product_links_workspaces_workspace_id",
                table: "product_links",
                column: "workspace_id",
                principalTable: "workspaces",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_products_accounts_account_id",
                table: "products",
                column: "account_id",
                principalTable: "accounts",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_questions_accounts_account_id",
                table: "questions",
                column: "account_id",
                principalTable: "accounts",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_raw_payloads_accounts_account_id",
                table: "raw_payloads",
                column: "account_id",
                principalTable: "accounts",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_report_jobs_workspaces_workspace_id",
                table: "report_jobs",
                column: "workspace_id",
                principalTable: "workspaces",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_reviews_accounts_account_id",
                table: "reviews",
                column: "account_id",
                principalTable: "accounts",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_sales_accounts_account_id",
                table: "sales",
                column: "account_id",
                principalTable: "accounts",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_sales_products_product_id",
                table: "sales",
                column: "product_id",
                principalTable: "products",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_search_query_daily_accounts_account_id",
                table: "search_query_daily",
                column: "account_id",
                principalTable: "accounts",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_stocks_snapshot_accounts_account_id",
                table: "stocks_snapshot",
                column: "account_id",
                principalTable: "accounts",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_stocks_snapshot_products_product_id",
                table: "stocks_snapshot",
                column: "product_id",
                principalTable: "products",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_supplies_accounts_account_id",
                table: "supplies",
                column: "account_id",
                principalTable: "accounts",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_sync_runs_accounts_account_id",
                table: "sync_runs",
                column: "account_id",
                principalTable: "accounts",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
