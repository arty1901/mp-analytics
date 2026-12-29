using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MpAnalytics.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddWorkspaces : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_report_jobs_created_at",
                table: "report_jobs");

            migrationBuilder.DropIndex(
                name: "ix_report_jobs_status_expires_at",
                table: "report_jobs");

            migrationBuilder.DropIndex(
                name: "ix_product_links_status",
                table: "product_links");

            migrationBuilder.DropIndex(
                name: "ux_product_links_active_ozon",
                table: "product_links");

            migrationBuilder.DropIndex(
                name: "ux_product_links_active_wb",
                table: "product_links");

            migrationBuilder.DropIndex(
                name: "ix_product_link_history_link_created",
                table: "product_link_history");

            migrationBuilder.DropIndex(
                name: "ix_cost_imports_created_at",
                table: "cost_imports");

            migrationBuilder.DropIndex(
                name: "ux_cost_history_sku_effective",
                table: "cost_history");

            migrationBuilder.DropIndex(
                name: "ix_alerts_rule_triggered",
                table: "alerts");

            migrationBuilder.DropIndex(
                name: "ix_alerts_triggered_at",
                table: "alerts");

            migrationBuilder.DropIndex(
                name: "ix_alerts_type_triggered",
                table: "alerts");

            migrationBuilder.DropIndex(
                name: "ix_alert_rules_enabled_type",
                table: "alert_rules");

            migrationBuilder.DropIndex(
                name: "ux_ai_usage_user_date",
                table: "ai_usage");

            migrationBuilder.DropIndex(
                name: "ix_ai_messages_created_at",
                table: "ai_messages");

            migrationBuilder.DropIndex(
                name: "ix_ai_messages_user_created_at",
                table: "ai_messages");

            migrationBuilder.DropIndex(
                name: "ux_accounts_marketplace_name",
                table: "accounts");

            migrationBuilder.AddColumn<Guid>(
                name: "workspace_id",
                table: "report_jobs",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "workspace_id",
                table: "product_links",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "workspace_id",
                table: "product_link_history",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "workspace_id",
                table: "cost_imports",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "workspace_id",
                table: "cost_history",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "workspace_id",
                table: "audit_log",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "workspace_name",
                table: "audit_log",
                type: "character varying(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "workspace_id",
                table: "alerts",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "workspace_id",
                table: "alert_rules",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "workspace_id",
                table: "ai_usage",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "workspace_id",
                table: "ai_messages",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "workspace_id",
                table: "accounts",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "workspaces",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_workspaces", x => x.id);
                    table.ForeignKey(
                        name: "FK_workspaces_allowed_users_created_by",
                        column: x => x.created_by,
                        principalTable: "allowed_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "workspace_members",
                columns: table => new
                {
                    workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    role = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_workspace_members", x => new { x.workspace_id, x.user_id });
                    table.CheckConstraint("ck_workspace_members_role", "role IN ('viewer', 'editor', 'admin', 'owner')");
                    table.ForeignKey(
                        name: "FK_workspace_members_allowed_users_created_by",
                        column: x => x.created_by,
                        principalTable: "allowed_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_workspace_members_allowed_users_user_id",
                        column: x => x.user_id,
                        principalTable: "allowed_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_workspace_members_workspaces_workspace_id",
                        column: x => x.workspace_id,
                        principalTable: "workspaces",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.Sql("""
                DO $$
                DECLARE legacy_id uuid;
                BEGIN
                    IF EXISTS (SELECT 1 FROM accounts)
                        OR EXISTS (SELECT 1 FROM cost_history)
                        OR EXISTS (SELECT 1 FROM cost_imports)
                        OR EXISTS (SELECT 1 FROM product_links)
                        OR EXISTS (SELECT 1 FROM product_link_history)
                        OR EXISTS (SELECT 1 FROM alert_rules)
                        OR EXISTS (SELECT 1 FROM alerts)
                        OR EXISTS (SELECT 1 FROM report_jobs)
                        OR EXISTS (SELECT 1 FROM ai_messages)
                        OR EXISTS (SELECT 1 FROM ai_usage)
                    THEN
                        IF NOT EXISTS (SELECT 1 FROM workspaces) THEN
                            legacy_id := gen_random_uuid();
                            INSERT INTO workspaces (id, name, created_by, created_at, updated_at, deleted_at)
                            VALUES (legacy_id, 'Основное', NULL, now(), now(), NULL);
                        ELSE
                            SELECT id INTO legacy_id FROM workspaces ORDER BY created_at, id LIMIT 1;
                        END IF;
                        UPDATE accounts SET workspace_id = legacy_id WHERE workspace_id IS NULL;
                        UPDATE cost_history SET workspace_id = legacy_id WHERE workspace_id IS NULL;
                        UPDATE cost_imports SET workspace_id = legacy_id WHERE workspace_id IS NULL;
                        UPDATE product_links SET workspace_id = legacy_id WHERE workspace_id IS NULL;
                        UPDATE product_link_history SET workspace_id = legacy_id WHERE workspace_id IS NULL;
                        UPDATE alert_rules SET workspace_id = legacy_id WHERE workspace_id IS NULL;
                        UPDATE alerts SET workspace_id = legacy_id WHERE workspace_id IS NULL;
                        UPDATE report_jobs SET workspace_id = legacy_id WHERE workspace_id IS NULL;
                        UPDATE ai_messages SET workspace_id = legacy_id WHERE workspace_id IS NULL;
                        UPDATE ai_usage SET workspace_id = legacy_id WHERE workspace_id IS NULL;
                        UPDATE audit_log
                        SET workspace_id = legacy_id, workspace_name = 'Основное'
                        WHERE workspace_id IS NULL
                            AND action NOT LIKE 'auth.%'
                            AND action NOT LIKE 'admin.%';
                    END IF;
                END $$;
                """);

            migrationBuilder.AlterColumn<Guid>(
                name: "workspace_id",
                table: "report_jobs",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "workspace_id",
                table: "product_links",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "workspace_id",
                table: "product_link_history",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "workspace_id",
                table: "cost_imports",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "workspace_id",
                table: "cost_history",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "workspace_id",
                table: "alerts",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "workspace_id",
                table: "alert_rules",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "workspace_id",
                table: "ai_usage",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "workspace_id",
                table: "ai_messages",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "workspace_id",
                table: "accounts",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_report_jobs_workspace_created_at",
                table: "report_jobs",
                columns: new[] { "workspace_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_report_jobs_workspace_status_expires_at",
                table: "report_jobs",
                columns: new[] { "workspace_id", "status", "expires_at" });

            migrationBuilder.CreateIndex(
                name: "IX_product_links_ozon_product_id",
                table: "product_links",
                column: "ozon_product_id");

            migrationBuilder.CreateIndex(
                name: "ix_product_links_status",
                table: "product_links",
                columns: new[] { "workspace_id", "status" });

            migrationBuilder.CreateIndex(
                name: "IX_product_links_wb_product_id",
                table: "product_links",
                column: "wb_product_id");

            migrationBuilder.CreateIndex(
                name: "ux_product_links_active_ozon",
                table: "product_links",
                columns: new[] { "workspace_id", "ozon_product_id" },
                unique: true,
                filter: "status <> 'unlinked'");

            migrationBuilder.CreateIndex(
                name: "ux_product_links_active_wb",
                table: "product_links",
                columns: new[] { "workspace_id", "wb_product_id" },
                unique: true,
                filter: "status <> 'unlinked'");

            migrationBuilder.CreateIndex(
                name: "IX_product_link_history_link_id",
                table: "product_link_history",
                column: "link_id");

            migrationBuilder.CreateIndex(
                name: "ix_product_link_history_workspace_link_created",
                table: "product_link_history",
                columns: new[] { "workspace_id", "link_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_cost_imports_workspace_created_at",
                table: "cost_imports",
                columns: new[] { "workspace_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ux_cost_history_workspace_sku_effective",
                table: "cost_history",
                columns: new[] { "workspace_id", "sku", "effective_from" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_audit_log_workspace_occurred_at",
                table: "audit_log",
                columns: new[] { "workspace_id", "occurred_at" });

            migrationBuilder.CreateIndex(
                name: "IX_alerts_rule_id",
                table: "alerts",
                column: "rule_id");

            migrationBuilder.CreateIndex(
                name: "ix_alerts_workspace_rule_triggered",
                table: "alerts",
                columns: new[] { "workspace_id", "rule_id", "triggered_at" });

            migrationBuilder.CreateIndex(
                name: "ix_alerts_workspace_triggered_at",
                table: "alerts",
                columns: new[] { "workspace_id", "triggered_at" });

            migrationBuilder.CreateIndex(
                name: "ix_alerts_workspace_type_triggered",
                table: "alerts",
                columns: new[] { "workspace_id", "type", "triggered_at" });

            migrationBuilder.CreateIndex(
                name: "ix_alert_rules_workspace_enabled_type",
                table: "alert_rules",
                columns: new[] { "workspace_id", "is_enabled", "type" });

            migrationBuilder.CreateIndex(
                name: "ux_ai_usage_workspace_user_date",
                table: "ai_usage",
                columns: new[] { "workspace_id", "user_id", "usage_date" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_ai_messages_workspace_created_at",
                table: "ai_messages",
                columns: new[] { "workspace_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_ai_messages_workspace_user_created_at",
                table: "ai_messages",
                columns: new[] { "workspace_id", "user_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ux_accounts_workspace_marketplace_name",
                table: "accounts",
                columns: new[] { "workspace_id", "marketplace", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_workspace_members_created_by",
                table: "workspace_members",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "ix_workspace_members_user_id",
                table: "workspace_members",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "IX_workspaces_created_by",
                table: "workspaces",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "ix_workspaces_deleted_at",
                table: "workspaces",
                column: "deleted_at");

            migrationBuilder.AddForeignKey(
                name: "FK_accounts_workspaces_workspace_id",
                table: "accounts",
                column: "workspace_id",
                principalTable: "workspaces",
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
                name: "FK_product_link_history_workspaces_workspace_id",
                table: "product_link_history",
                column: "workspace_id",
                principalTable: "workspaces",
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
                name: "FK_report_jobs_workspaces_workspace_id",
                table: "report_jobs",
                column: "workspace_id",
                principalTable: "workspaces",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_accounts_workspaces_workspace_id",
                table: "accounts");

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
                name: "FK_cost_history_workspaces_workspace_id",
                table: "cost_history");

            migrationBuilder.DropForeignKey(
                name: "FK_cost_imports_workspaces_workspace_id",
                table: "cost_imports");

            migrationBuilder.DropForeignKey(
                name: "FK_product_link_history_workspaces_workspace_id",
                table: "product_link_history");

            migrationBuilder.DropForeignKey(
                name: "FK_product_links_workspaces_workspace_id",
                table: "product_links");

            migrationBuilder.DropForeignKey(
                name: "FK_report_jobs_workspaces_workspace_id",
                table: "report_jobs");

            migrationBuilder.DropTable(
                name: "workspace_members");

            migrationBuilder.DropTable(
                name: "workspaces");

            migrationBuilder.DropIndex(
                name: "ix_report_jobs_workspace_created_at",
                table: "report_jobs");

            migrationBuilder.DropIndex(
                name: "ix_report_jobs_workspace_status_expires_at",
                table: "report_jobs");

            migrationBuilder.DropIndex(
                name: "IX_product_links_ozon_product_id",
                table: "product_links");

            migrationBuilder.DropIndex(
                name: "ix_product_links_status",
                table: "product_links");

            migrationBuilder.DropIndex(
                name: "IX_product_links_wb_product_id",
                table: "product_links");

            migrationBuilder.DropIndex(
                name: "ux_product_links_active_ozon",
                table: "product_links");

            migrationBuilder.DropIndex(
                name: "ux_product_links_active_wb",
                table: "product_links");

            migrationBuilder.DropIndex(
                name: "IX_product_link_history_link_id",
                table: "product_link_history");

            migrationBuilder.DropIndex(
                name: "ix_product_link_history_workspace_link_created",
                table: "product_link_history");

            migrationBuilder.DropIndex(
                name: "ix_cost_imports_workspace_created_at",
                table: "cost_imports");

            migrationBuilder.DropIndex(
                name: "ux_cost_history_workspace_sku_effective",
                table: "cost_history");

            migrationBuilder.DropIndex(
                name: "ix_audit_log_workspace_occurred_at",
                table: "audit_log");

            migrationBuilder.DropIndex(
                name: "IX_alerts_rule_id",
                table: "alerts");

            migrationBuilder.DropIndex(
                name: "ix_alerts_workspace_rule_triggered",
                table: "alerts");

            migrationBuilder.DropIndex(
                name: "ix_alerts_workspace_triggered_at",
                table: "alerts");

            migrationBuilder.DropIndex(
                name: "ix_alerts_workspace_type_triggered",
                table: "alerts");

            migrationBuilder.DropIndex(
                name: "ix_alert_rules_workspace_enabled_type",
                table: "alert_rules");

            migrationBuilder.DropIndex(
                name: "ux_ai_usage_workspace_user_date",
                table: "ai_usage");

            migrationBuilder.DropIndex(
                name: "ix_ai_messages_workspace_created_at",
                table: "ai_messages");

            migrationBuilder.DropIndex(
                name: "ix_ai_messages_workspace_user_created_at",
                table: "ai_messages");

            migrationBuilder.DropIndex(
                name: "ux_accounts_workspace_marketplace_name",
                table: "accounts");

            migrationBuilder.DropColumn(
                name: "workspace_id",
                table: "report_jobs");

            migrationBuilder.DropColumn(
                name: "workspace_id",
                table: "product_links");

            migrationBuilder.DropColumn(
                name: "workspace_id",
                table: "product_link_history");

            migrationBuilder.DropColumn(
                name: "workspace_id",
                table: "cost_imports");

            migrationBuilder.DropColumn(
                name: "workspace_id",
                table: "cost_history");

            migrationBuilder.DropColumn(
                name: "workspace_id",
                table: "audit_log");

            migrationBuilder.DropColumn(
                name: "workspace_name",
                table: "audit_log");

            migrationBuilder.DropColumn(
                name: "workspace_id",
                table: "alerts");

            migrationBuilder.DropColumn(
                name: "workspace_id",
                table: "alert_rules");

            migrationBuilder.DropColumn(
                name: "workspace_id",
                table: "ai_usage");

            migrationBuilder.DropColumn(
                name: "workspace_id",
                table: "ai_messages");

            migrationBuilder.DropColumn(
                name: "workspace_id",
                table: "accounts");

            migrationBuilder.CreateIndex(
                name: "ix_report_jobs_created_at",
                table: "report_jobs",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "ix_report_jobs_status_expires_at",
                table: "report_jobs",
                columns: new[] { "status", "expires_at" });

            migrationBuilder.CreateIndex(
                name: "ix_product_links_status",
                table: "product_links",
                column: "status");

            migrationBuilder.CreateIndex(
                name: "ux_product_links_active_ozon",
                table: "product_links",
                column: "ozon_product_id",
                unique: true,
                filter: "status <> 'unlinked'");

            migrationBuilder.CreateIndex(
                name: "ux_product_links_active_wb",
                table: "product_links",
                column: "wb_product_id",
                unique: true,
                filter: "status <> 'unlinked'");

            migrationBuilder.CreateIndex(
                name: "ix_product_link_history_link_created",
                table: "product_link_history",
                columns: new[] { "link_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_cost_imports_created_at",
                table: "cost_imports",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "ux_cost_history_sku_effective",
                table: "cost_history",
                columns: new[] { "sku", "effective_from" },
                unique: true);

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
                name: "ix_alert_rules_enabled_type",
                table: "alert_rules",
                columns: new[] { "is_enabled", "type" });

            migrationBuilder.CreateIndex(
                name: "ux_ai_usage_user_date",
                table: "ai_usage",
                columns: new[] { "user_id", "usage_date" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_ai_messages_created_at",
                table: "ai_messages",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "ix_ai_messages_user_created_at",
                table: "ai_messages",
                columns: new[] { "user_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ux_accounts_marketplace_name",
                table: "accounts",
                columns: new[] { "marketplace", "name" },
                unique: true);
        }
    }
}
