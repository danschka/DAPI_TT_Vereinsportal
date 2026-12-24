using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TT_Website.Migrations
{
    /// <inheritdoc />
    public partial class PortalWorkflows : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "GalleryJson",
                table: "NewsPosts",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "Imported",
                table: "NewsPosts",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "Source",
                table: "NewsPosts",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "VideoSource",
                table: "NewsPosts",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "CompletedAt",
                table: "MemberApplications",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CompletedBy",
                table: "MemberApplications",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "InstagramConnections",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false),
                    Account = table.Column<string>(type: "TEXT", nullable: false),
                    Username = table.Column<string>(type: "TEXT", nullable: false),
                    Avatar = table.Column<string>(type: "TEXT", nullable: true),
                    Token = table.Column<string>(type: "TEXT", nullable: false),
                    Activated = table.Column<DateTime>(type: "TEXT", nullable: true),
                    Connected = table.Column<DateTime>(type: "TEXT", nullable: true),
                    Expires = table.Column<DateTime>(type: "TEXT", nullable: true),
                    Refresh = table.Column<DateTime>(type: "TEXT", nullable: true),
                    LastAttempt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    LastSuccess = table.Column<DateTime>(type: "TEXT", nullable: true),
                    Next = table.Column<DateTime>(type: "TEXT", nullable: true),
                    Error = table.Column<string>(type: "TEXT", nullable: true),
                    Failures = table.Column<int>(type: "INTEGER", nullable: false),
                    Automatic = table.Column<bool>(type: "INTEGER", nullable: false),
                    Minutes = table.Column<int>(type: "INTEGER", nullable: false),
                    Images = table.Column<bool>(type: "INTEGER", nullable: false),
                    Albums = table.Column<bool>(type: "INTEGER", nullable: false),
                    Reels = table.Column<bool>(type: "INTEGER", nullable: false),
                    Hashtags = table.Column<bool>(type: "INTEGER", nullable: false),
                    Link = table.Column<bool>(type: "INTEGER", nullable: false),
                    RetentionDays = table.Column<int>(type: "INTEGER", nullable: false),
                    InviteHash = table.Column<string>(type: "TEXT", nullable: true),
                    StateHash = table.Column<string>(type: "TEXT", nullable: true),
                    LinkExpiry = table.Column<DateTime>(type: "TEXT", nullable: true),
                    LeaseUntil = table.Column<DateTime>(type: "TEXT", nullable: true),
                    Revision = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InstagramConnections", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "InstagramImports",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Account = table.Column<string>(type: "TEXT", nullable: false),
                    MediaId = table.Column<string>(type: "TEXT", nullable: false),
                    Permalink = table.Column<string>(type: "TEXT", nullable: false),
                    Posted = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Status = table.Column<int>(type: "INTEGER", nullable: false),
                    Created = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Changed = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Decided = table.Column<DateTime>(type: "TEXT", nullable: true),
                    Editor = table.Column<string>(type: "TEXT", nullable: true),
                    Reviewer = table.Column<string>(type: "TEXT", nullable: true),
                    Reason = table.Column<string>(type: "TEXT", nullable: true),
                    NewsId = table.Column<int>(type: "INTEGER", nullable: true),
                    Snapshot = table.Column<string>(type: "TEXT", nullable: false),
                    Attempts = table.Column<int>(type: "INTEGER", nullable: false),
                    Round = table.Column<int>(type: "INTEGER", nullable: false),
                    Revision = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InstagramImports", x => x.Id);
                    table.ForeignKey(
                        name: "FK_InstagramImports_NewsPosts_NewsId",
                        column: x => x.NewsId,
                        principalTable: "NewsPosts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "MemberMessages",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Received = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Payload = table.Column<string>(type: "TEXT", nullable: false),
                    ToClub = table.Column<bool>(type: "INTEGER", nullable: false),
                    ToMember = table.Column<bool>(type: "INTEGER", nullable: false),
                    Attempts = table.Column<int>(type: "INTEGER", nullable: false),
                    Next = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Completed = table.Column<DateTime>(type: "TEXT", nullable: true),
                    Problem = table.Column<string>(type: "TEXT", nullable: true),
                    Fingerprint = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MemberMessages", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "NewsAssets",
                columns: table => new
                {
                    Id = table.Column<string>(type: "TEXT", nullable: false),
                    Full = table.Column<byte[]>(type: "BLOB", nullable: false),
                    Small = table.Column<byte[]>(type: "BLOB", nullable: false),
                    Added = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NewsAssets", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "NoticeReads",
                columns: table => new
                {
                    Admin = table.Column<string>(type: "TEXT", nullable: false),
                    Notice = table.Column<string>(type: "TEXT", nullable: false),
                    ReadAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NoticeReads", x => new { x.Admin, x.Notice });
                });

            migrationBuilder.CreateIndex(
                name: "IX_InstagramImports_Account_MediaId",
                table: "InstagramImports",
                columns: new[] { "Account", "MediaId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_InstagramImports_NewsId",
                table: "InstagramImports",
                column: "NewsId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_InstagramImports_Status_Created",
                table: "InstagramImports",
                columns: new[] { "Status", "Created" });

            migrationBuilder.CreateIndex(
                name: "IX_MemberMessages_Completed_Next",
                table: "MemberMessages",
                columns: new[] { "Completed", "Next" });

            migrationBuilder.CreateIndex(
                name: "IX_MemberMessages_Fingerprint_Received",
                table: "MemberMessages",
                columns: new[] { "Fingerprint", "Received" });

            migrationBuilder.CreateIndex(
                name: "IX_NewsAssets_Added",
                table: "NewsAssets",
                column: "Added");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "InstagramConnections");

            migrationBuilder.DropTable(
                name: "InstagramImports");

            migrationBuilder.DropTable(
                name: "MemberMessages");

            migrationBuilder.DropTable(
                name: "NewsAssets");

            migrationBuilder.DropTable(
                name: "NoticeReads");

            migrationBuilder.DropColumn(
                name: "GalleryJson",
                table: "NewsPosts");

            migrationBuilder.DropColumn(
                name: "Imported",
                table: "NewsPosts");

            migrationBuilder.DropColumn(
                name: "Source",
                table: "NewsPosts");

            migrationBuilder.DropColumn(
                name: "VideoSource",
                table: "NewsPosts");

            migrationBuilder.DropColumn(
                name: "CompletedAt",
                table: "MemberApplications");

            migrationBuilder.DropColumn(
                name: "CompletedBy",
                table: "MemberApplications");
        }
    }
}
