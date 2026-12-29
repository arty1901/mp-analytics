using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MpAnalytics.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAccountCredentials : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "account_credentials",
                columns: table => new
                {
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    key_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false, defaultValue: ""),
                    wrapped_dek = table.Column<byte[]>(type: "bytea", nullable: false, defaultValue: Array.Empty<byte>()),
                    ciphertext = table.Column<byte[]>(type: "bytea", nullable: false),
                    cipher_version = table.Column<short>(type: "smallint", nullable: false, defaultValue: (short)1),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_account_credentials", x => x.account_id);
                    table.ForeignKey(
                        name: "FK_account_credentials_accounts_account_id",
                        column: x => x.account_id,
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.Sql(
                """
                INSERT INTO account_credentials (
                    account_id, key_id, wrapped_dek, ciphertext, cipher_version, updated_at, updated_by)
                SELECT
                    id,
                    '',
                    ''::bytea,
                    convert_to(encrypted_credentials, 'UTF8'),
                    1,
                    COALESCE(credentials_updated_at, updated_at),
                    NULL
                FROM accounts
                WHERE encrypted_credentials IS NOT NULL AND encrypted_credentials <> '';
                """);

            migrationBuilder.DropColumn(
                name: "credentials_updated_at",
                table: "accounts");

            migrationBuilder.DropColumn(
                name: "encrypted_credentials",
                table: "accounts");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "account_credentials");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "credentials_updated_at",
                table: "accounts",
                type: "timestamptz",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "encrypted_credentials",
                table: "accounts",
                type: "text",
                nullable: true);
        }
    }
}
