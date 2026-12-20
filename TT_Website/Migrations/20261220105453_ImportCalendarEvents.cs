using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TT_Website.Migrations
{
    /// <inheritdoc />
    public partial class ImportCalendarEvents : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CalendarName",
                table: "CalendarEvents",
                type: "TEXT",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ImportId",
                table: "CalendarEvents",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsAllDay",
                table: "CalendarEvents",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateIndex(
                name: "IX_CalendarEvents_CalendarName_ImportId",
                table: "CalendarEvents",
                columns: new[] { "CalendarName", "ImportId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_CalendarEvents_CalendarName_ImportId",
                table: "CalendarEvents");

            migrationBuilder.DropColumn(
                name: "CalendarName",
                table: "CalendarEvents");

            migrationBuilder.DropColumn(
                name: "ImportId",
                table: "CalendarEvents");

            migrationBuilder.DropColumn(
                name: "IsAllDay",
                table: "CalendarEvents");
        }
    }
}
