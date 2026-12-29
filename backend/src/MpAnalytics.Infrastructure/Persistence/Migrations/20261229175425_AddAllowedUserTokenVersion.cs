using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MpAnalytics.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAllowedUserTokenVersion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "token_version",
                table: "allowed_users",
                type: "integer",
                nullable: false,
                defaultValue: 1);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "token_version",
                table: "allowed_users");
        }
    }
}
