using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MpAnalytics.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddWbIntegration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "accounts",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    marketplace = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    encrypted_credentials = table.Column<string>(type: "text", nullable: true),
                    credentials_updated_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_accounts", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "orders",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    external_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ordered_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    last_change_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    total_price = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_orders", x => x.id);
                    table.ForeignKey(
                        name: "FK_orders_accounts_account_id",
                        column: x => x.account_id,
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "products",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    marketplace = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    external_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    vendor_code = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    barcodes = table.Column<string[]>(type: "text[]", nullable: false),
                    title = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    brand = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    category = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_products", x => x.id);
                    table.ForeignKey(
                        name: "FK_products_accounts_account_id",
                        column: x => x.account_id,
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "sync_runs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    trigger = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    finished_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    error_message = table.Column<string>(type: "text", nullable: true),
                    products_synced = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    prices_synced = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    stocks_synced = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    orders_synced = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    sales_synced = table.Column<int>(type: "integer", nullable: false, defaultValue: 0)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_sync_runs", x => x.id);
                    table.ForeignKey(
                        name: "FK_sync_runs_accounts_account_id",
                        column: x => x.account_id,
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "order_items",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    external_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    vendor_code = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    barcode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    ordered_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    last_change_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    is_canceled = table.Column<bool>(type: "boolean", nullable: false),
                    canceled_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true),
                    total_price = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    discount_percent = table.Column<decimal>(type: "numeric(8,2)", nullable: false),
                    spp = table.Column<decimal>(type: "numeric(8,2)", nullable: false),
                    finished_price = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    price_with_discount = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    order_type = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    sticker = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    warehouse_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_order_items", x => x.id);
                    table.ForeignKey(
                        name: "FK_order_items_accounts_account_id",
                        column: x => x.account_id,
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_order_items_orders_order_id",
                        column: x => x.order_id,
                        principalTable: "orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_order_items_products_product_id",
                        column: x => x.product_id,
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "prices_snapshot",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    price = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    discount_percent = table.Column<decimal>(type: "numeric(8,2)", nullable: false),
                    final_price = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    captured_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_prices_snapshot", x => x.id);
                    table.ForeignKey(
                        name: "FK_prices_snapshot_accounts_account_id",
                        column: x => x.account_id,
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_prices_snapshot_products_product_id",
                        column: x => x.product_id,
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "sales",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    external_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    order_number = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    order_item_external_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    vendor_code = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    barcode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    sold_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    last_change_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    total_price = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    discount_percent = table.Column<decimal>(type: "numeric(8,2)", nullable: false),
                    spp = table.Column<decimal>(type: "numeric(8,2)", nullable: false),
                    finished_price = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    price_with_discount = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    for_pay = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    is_storno = table.Column<bool>(type: "boolean", nullable: false),
                    order_type = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    sticker = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    warehouse_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_sales", x => x.id);
                    table.ForeignKey(
                        name: "FK_sales_accounts_account_id",
                        column: x => x.account_id,
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_sales_products_product_id",
                        column: x => x.product_id,
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "stocks_snapshot",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    warehouse_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    quantity = table.Column<int>(type: "integer", nullable: false),
                    captured_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stocks_snapshot", x => x.id);
                    table.ForeignKey(
                        name: "FK_stocks_snapshot_accounts_account_id",
                        column: x => x.account_id,
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stocks_snapshot_products_product_id",
                        column: x => x.product_id,
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "raw_payloads",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sync_run_id = table.Column<Guid>(type: "uuid", nullable: true),
                    endpoint = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    request_key = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    payload = table.Column<string>(type: "jsonb", nullable: false),
                    fetched_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_raw_payloads", x => x.id);
                    table.ForeignKey(
                        name: "FK_raw_payloads_accounts_account_id",
                        column: x => x.account_id,
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_raw_payloads_sync_runs_sync_run_id",
                        column: x => x.sync_run_id,
                        principalTable: "sync_runs",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "ux_accounts_marketplace_name",
                table: "accounts",
                columns: new[] { "marketplace", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_order_items_product_id",
                table: "order_items",
                column: "product_id");

            migrationBuilder.CreateIndex(
                name: "ux_order_items_account_external",
                table: "order_items",
                columns: new[] { "account_id", "external_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_order_items_order_external",
                table: "order_items",
                columns: new[] { "order_id", "external_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_orders_account_ordered_at",
                table: "orders",
                columns: new[] { "account_id", "ordered_at" });

            migrationBuilder.CreateIndex(
                name: "ux_orders_account_external",
                table: "orders",
                columns: new[] { "account_id", "external_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_prices_snapshot_account_captured",
                table: "prices_snapshot",
                columns: new[] { "account_id", "captured_at" });

            migrationBuilder.CreateIndex(
                name: "ux_prices_snapshot_product_captured",
                table: "prices_snapshot",
                columns: new[] { "product_id", "captured_at" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_products_account_vendor_code",
                table: "products",
                columns: new[] { "account_id", "vendor_code" });

            migrationBuilder.CreateIndex(
                name: "ux_products_account_marketplace_external",
                table: "products",
                columns: new[] { "account_id", "marketplace", "external_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_raw_payloads_account_endpoint_fetched",
                table: "raw_payloads",
                columns: new[] { "account_id", "endpoint", "fetched_at" });

            migrationBuilder.CreateIndex(
                name: "ix_raw_payloads_expires_at",
                table: "raw_payloads",
                column: "expires_at");

            migrationBuilder.CreateIndex(
                name: "IX_raw_payloads_sync_run_id",
                table: "raw_payloads",
                column: "sync_run_id");

            migrationBuilder.CreateIndex(
                name: "ix_sales_account_sold_at",
                table: "sales",
                columns: new[] { "account_id", "sold_at" });

            migrationBuilder.CreateIndex(
                name: "IX_sales_product_id",
                table: "sales",
                column: "product_id");

            migrationBuilder.CreateIndex(
                name: "ux_sales_account_external",
                table: "sales",
                columns: new[] { "account_id", "external_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_stocks_snapshot_account_captured",
                table: "stocks_snapshot",
                columns: new[] { "account_id", "captured_at" });

            migrationBuilder.CreateIndex(
                name: "ux_stocks_snapshot_product_warehouse_captured",
                table: "stocks_snapshot",
                columns: new[] { "product_id", "warehouse_name", "captured_at" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_sync_runs_account_started_at",
                table: "sync_runs",
                columns: new[] { "account_id", "started_at" });

            migrationBuilder.CreateIndex(
                name: "ux_sync_runs_running_account",
                table: "sync_runs",
                column: "account_id",
                unique: true,
                filter: "status = 'running'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "order_items");

            migrationBuilder.DropTable(
                name: "prices_snapshot");

            migrationBuilder.DropTable(
                name: "raw_payloads");

            migrationBuilder.DropTable(
                name: "sales");

            migrationBuilder.DropTable(
                name: "stocks_snapshot");

            migrationBuilder.DropTable(
                name: "orders");

            migrationBuilder.DropTable(
                name: "sync_runs");

            migrationBuilder.DropTable(
                name: "products");

            migrationBuilder.DropTable(
                name: "accounts");
        }
    }
}
