using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MpAnalytics.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSprint7DashboardsAlerts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "competitor_prices_synced",
                table: "sync_runs",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "finance_operations_synced",
                table: "sync_runs",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "funnel_synced",
                table: "sync_runs",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "questions_synced",
                table: "sync_runs",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "reviews_synced",
                table: "sync_runs",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "search_queries_synced",
                table: "sync_runs",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "supplies_synced",
                table: "sync_runs",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "alert_rules",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    marketplace = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    is_enabled = table.Column<bool>(type: "boolean", nullable: false),
                    threshold = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    window_days = table.Column<int>(type: "integer", nullable: false),
                    cooldown_minutes = table.Column<int>(type: "integer", nullable: false),
                    chat_id = table.Column<long>(type: "bigint", nullable: true),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    last_triggered_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_alert_rules", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "competitor_prices",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    marketplace = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    observed_date = table.Column<DateOnly>(type: "date", nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: true),
                    product_external_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    vendor_code = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    title = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    category = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    competitor_name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    own_price = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    competitor_price = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_competitor_prices", x => x.id);
                    table.ForeignKey(
                        name: "FK_competitor_prices_accounts_account_id",
                        column: x => x.account_id,
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_competitor_prices_products_product_id",
                        column: x => x.product_id,
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "cost_imports",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    file_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    format = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    imported_by = table.Column<Guid>(type: "uuid", nullable: true),
                    total_rows = table.Column<int>(type: "integer", nullable: false),
                    created_count = table.Column<int>(type: "integer", nullable: false),
                    updated_count = table.Column<int>(type: "integer", nullable: false),
                    failed_count = table.Column<int>(type: "integer", nullable: false),
                    errors_json = table.Column<string>(type: "jsonb", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cost_imports", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "finance_operations",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    marketplace = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    external_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    operation_date = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    operation_type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    order_number = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    product_id = table.Column<Guid>(type: "uuid", nullable: true),
                    product_external_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    vendor_code = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    title = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    category = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    amount = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    description = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_finance_operations", x => x.id);
                    table.ForeignKey(
                        name: "FK_finance_operations_accounts_account_id",
                        column: x => x.account_id,
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_finance_operations_products_product_id",
                        column: x => x.product_id,
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "funnel_daily",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    marketplace = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    stat_date = table.Column<DateOnly>(type: "date", nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: true),
                    product_external_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    vendor_code = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    title = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    category = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    views = table.Column<int>(type: "integer", nullable: false),
                    add_to_cart = table.Column<int>(type: "integer", nullable: false),
                    orders = table.Column<int>(type: "integer", nullable: false),
                    buyouts = table.Column<int>(type: "integer", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_funnel_daily", x => x.id);
                    table.ForeignKey(
                        name: "FK_funnel_daily_accounts_account_id",
                        column: x => x.account_id,
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_funnel_daily_products_product_id",
                        column: x => x.product_id,
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "questions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    marketplace = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    external_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: true),
                    product_external_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    vendor_code = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    title = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    category = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    text = table.Column<string>(type: "text", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    answered_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_questions", x => x.id);
                    table.ForeignKey(
                        name: "FK_questions_accounts_account_id",
                        column: x => x.account_id,
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_questions_products_product_id",
                        column: x => x.product_id,
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "reviews",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    marketplace = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    external_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: true),
                    product_external_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    vendor_code = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    title = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    category = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    rating = table.Column<int>(type: "integer", nullable: false),
                    text = table.Column<string>(type: "text", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    responded_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_reviews", x => x.id);
                    table.ForeignKey(
                        name: "FK_reviews_accounts_account_id",
                        column: x => x.account_id,
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_reviews_products_product_id",
                        column: x => x.product_id,
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "search_query_daily",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    marketplace = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    stat_date = table.Column<DateOnly>(type: "date", nullable: false),
                    query_text = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: true),
                    product_external_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    vendor_code = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    title = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    category = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    position = table.Column<int>(type: "integer", nullable: true),
                    impressions = table.Column<int>(type: "integer", nullable: false),
                    clicks = table.Column<int>(type: "integer", nullable: false),
                    orders = table.Column<int>(type: "integer", nullable: false),
                    revenue = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_search_query_daily", x => x.id);
                    table.ForeignKey(
                        name: "FK_search_query_daily_accounts_account_id",
                        column: x => x.account_id,
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_search_query_daily_products_product_id",
                        column: x => x.product_id,
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "supplies",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    marketplace = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    external_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    number = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    warehouse_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    planned_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    shipped_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    accepted_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    planned_units = table.Column<int>(type: "integer", nullable: false),
                    accepted_units = table.Column<int>(type: "integer", nullable: false),
                    rejected_units = table.Column<int>(type: "integer", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_supplies", x => x.id);
                    table.ForeignKey(
                        name: "FK_supplies_accounts_account_id",
                        column: x => x.account_id,
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "alerts",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    rule_id = table.Column<Guid>(type: "uuid", nullable: true),
                    type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    severity = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    marketplace = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    title = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    message = table.Column<string>(type: "text", nullable: false),
                    trigger_value = table.Column<decimal>(type: "numeric(18,2)", nullable: true),
                    threshold_value = table.Column<decimal>(type: "numeric(18,2)", nullable: true),
                    entity_key = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    triggered_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    delivered_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    delivery_error = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_alerts", x => x.id);
                    table.ForeignKey(
                        name: "FK_alerts_alert_rules_rule_id",
                        column: x => x.rule_id,
                        principalTable: "alert_rules",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "ix_alert_rules_enabled_type",
                table: "alert_rules",
                columns: new[] { "is_enabled", "type" });

            migrationBuilder.CreateIndex(
                name: "ix_alerts_rule_triggered",
                table: "alerts",
                columns: new[] { "rule_id", "triggered_at" });

            migrationBuilder.CreateIndex(
                name: "ix_alerts_triggered_at",
                table: "alerts",
                column: "triggered_at");

            migrationBuilder.CreateIndex(
                name: "ix_alerts_type_triggered",
                table: "alerts",
                columns: new[] { "type", "triggered_at" });

            migrationBuilder.CreateIndex(
                name: "ix_competitor_prices_account_date",
                table: "competitor_prices",
                columns: new[] { "account_id", "observed_date" });

            migrationBuilder.CreateIndex(
                name: "ix_competitor_prices_account_product",
                table: "competitor_prices",
                columns: new[] { "account_id", "product_id" });

            migrationBuilder.CreateIndex(
                name: "ix_competitor_prices_date_marketplace",
                table: "competitor_prices",
                columns: new[] { "observed_date", "marketplace" });

            migrationBuilder.CreateIndex(
                name: "IX_competitor_prices_product_id",
                table: "competitor_prices",
                column: "product_id");

            migrationBuilder.CreateIndex(
                name: "ux_competitor_prices_account_date_product_competitor",
                table: "competitor_prices",
                columns: new[] { "account_id", "observed_date", "product_external_id", "competitor_name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_cost_imports_created_at",
                table: "cost_imports",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "ix_finance_operations_account_date",
                table: "finance_operations",
                columns: new[] { "account_id", "operation_date" });

            migrationBuilder.CreateIndex(
                name: "ix_finance_operations_account_product",
                table: "finance_operations",
                columns: new[] { "account_id", "product_id" });

            migrationBuilder.CreateIndex(
                name: "ix_finance_operations_account_type",
                table: "finance_operations",
                columns: new[] { "account_id", "operation_type" });

            migrationBuilder.CreateIndex(
                name: "ix_finance_operations_date_marketplace",
                table: "finance_operations",
                columns: new[] { "operation_date", "marketplace" });

            migrationBuilder.CreateIndex(
                name: "IX_finance_operations_product_id",
                table: "finance_operations",
                column: "product_id");

            migrationBuilder.CreateIndex(
                name: "ux_finance_operations_account_external",
                table: "finance_operations",
                columns: new[] { "account_id", "external_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_funnel_daily_account_date",
                table: "funnel_daily",
                columns: new[] { "account_id", "stat_date" });

            migrationBuilder.CreateIndex(
                name: "ix_funnel_daily_date_marketplace",
                table: "funnel_daily",
                columns: new[] { "stat_date", "marketplace" });

            migrationBuilder.CreateIndex(
                name: "IX_funnel_daily_product_id",
                table: "funnel_daily",
                column: "product_id");

            migrationBuilder.CreateIndex(
                name: "ux_funnel_daily_account_date_product",
                table: "funnel_daily",
                columns: new[] { "account_id", "stat_date", "product_external_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_questions_account_created",
                table: "questions",
                columns: new[] { "account_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_questions_marketplace_created",
                table: "questions",
                columns: new[] { "marketplace", "created_at" });

            migrationBuilder.CreateIndex(
                name: "IX_questions_product_id",
                table: "questions",
                column: "product_id");

            migrationBuilder.CreateIndex(
                name: "ux_questions_account_marketplace_external",
                table: "questions",
                columns: new[] { "account_id", "marketplace", "external_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_reviews_account_created",
                table: "reviews",
                columns: new[] { "account_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_reviews_account_product",
                table: "reviews",
                columns: new[] { "account_id", "product_id" });

            migrationBuilder.CreateIndex(
                name: "ix_reviews_marketplace_created",
                table: "reviews",
                columns: new[] { "marketplace", "created_at" });

            migrationBuilder.CreateIndex(
                name: "IX_reviews_product_id",
                table: "reviews",
                column: "product_id");

            migrationBuilder.CreateIndex(
                name: "ux_reviews_account_marketplace_external",
                table: "reviews",
                columns: new[] { "account_id", "marketplace", "external_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_search_query_daily_account_date",
                table: "search_query_daily",
                columns: new[] { "account_id", "stat_date" });

            migrationBuilder.CreateIndex(
                name: "ix_search_query_daily_account_product",
                table: "search_query_daily",
                columns: new[] { "account_id", "product_id" });

            migrationBuilder.CreateIndex(
                name: "ix_search_query_daily_date_marketplace",
                table: "search_query_daily",
                columns: new[] { "stat_date", "marketplace" });

            migrationBuilder.CreateIndex(
                name: "IX_search_query_daily_product_id",
                table: "search_query_daily",
                column: "product_id");

            migrationBuilder.CreateIndex(
                name: "ux_search_query_daily_account_date_query_product",
                table: "search_query_daily",
                columns: new[] { "account_id", "stat_date", "query_text", "product_external_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_supplies_account_planned",
                table: "supplies",
                columns: new[] { "account_id", "planned_at" });

            migrationBuilder.CreateIndex(
                name: "ix_supplies_account_status",
                table: "supplies",
                columns: new[] { "account_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_supplies_planned_marketplace",
                table: "supplies",
                columns: new[] { "planned_at", "marketplace" });

            migrationBuilder.CreateIndex(
                name: "ux_supplies_account_external",
                table: "supplies",
                columns: new[] { "account_id", "external_id" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "alerts");

            migrationBuilder.DropTable(
                name: "competitor_prices");

            migrationBuilder.DropTable(
                name: "cost_imports");

            migrationBuilder.DropTable(
                name: "finance_operations");

            migrationBuilder.DropTable(
                name: "funnel_daily");

            migrationBuilder.DropTable(
                name: "questions");

            migrationBuilder.DropTable(
                name: "reviews");

            migrationBuilder.DropTable(
                name: "search_query_daily");

            migrationBuilder.DropTable(
                name: "supplies");

            migrationBuilder.DropTable(
                name: "alert_rules");

            migrationBuilder.DropColumn(
                name: "competitor_prices_synced",
                table: "sync_runs");

            migrationBuilder.DropColumn(
                name: "finance_operations_synced",
                table: "sync_runs");

            migrationBuilder.DropColumn(
                name: "funnel_synced",
                table: "sync_runs");

            migrationBuilder.DropColumn(
                name: "questions_synced",
                table: "sync_runs");

            migrationBuilder.DropColumn(
                name: "reviews_synced",
                table: "sync_runs");

            migrationBuilder.DropColumn(
                name: "search_queries_synced",
                table: "sync_runs");

            migrationBuilder.DropColumn(
                name: "supplies_synced",
                table: "sync_runs");
        }
    }
}
