using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TT_Website.Migrations
{
    /// <inheritdoc />
    public partial class InstagramUnifiedLogin : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "BusinessId",
                table: "InstagramConnections",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ConfigId",
                table: "InstagramConnections",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ExpectedUsername",
                table: "InstagramConnections",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MetaAppId",
                table: "InstagramConnections",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProtectedAppSecret",
                table: "InstagramConnections",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SystemUserId",
                table: "InstagramConnections",
                type: "TEXT",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BusinessId",
                table: "InstagramConnections");

            migrationBuilder.DropColumn(
                name: "ConfigId",
                table: "InstagramConnections");

            migrationBuilder.DropColumn(
                name: "ExpectedUsername",
                table: "InstagramConnections");

            migrationBuilder.DropColumn(
                name: "MetaAppId",
                table: "InstagramConnections");

            migrationBuilder.DropColumn(
                name: "ProtectedAppSecret",
                table: "InstagramConnections");

            migrationBuilder.DropColumn(
                name: "SystemUserId",
                table: "InstagramConnections");
        }
    }
}
