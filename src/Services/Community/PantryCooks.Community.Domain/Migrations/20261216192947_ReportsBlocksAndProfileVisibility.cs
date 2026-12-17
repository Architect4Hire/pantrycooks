using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PantryCooks.Community.Domain.Migrations
{
    /// <inheritdoc />
    public partial class ReportsBlocksAndProfileVisibility : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // 'public' rather than '', which is what every profile written before RP.3.10 was: each one has a page
            // that anybody may read, and a column left empty would match neither value and leave every existing
            // cook's page unreadable (CM-13, RP.3.10).
            migrationBuilder.AddColumn<string>(
                name: "Visibility",
                schema: "community",
                table: "Profiles",
                type: "nvarchar(40)",
                maxLength: 40,
                nullable: false,
                defaultValue: "public");

            migrationBuilder.AddColumn<int>(
                name: "ReportCount",
                schema: "community",
                table: "ModerationItems",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "AccountBlocks",
                schema: "community",
                columns: table => new
                {
                    BlockerAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BlockedAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BlockedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AccountBlocks", x => new { x.BlockerAccountId, x.BlockedAccountId });
                });

            migrationBuilder.CreateTable(
                name: "ContentReports",
                schema: "community",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReporterAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SubjectKind = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    SubjectId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Category = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    ReportedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ContentReports", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AccountBlocks_Blocked",
                schema: "community",
                table: "AccountBlocks",
                column: "BlockedAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_AccountBlocks_Blocker",
                schema: "community",
                table: "AccountBlocks",
                columns: new[] { "BlockerAccountId", "BlockedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ContentReports_Reporter",
                schema: "community",
                table: "ContentReports",
                columns: new[] { "ReporterAccountId", "ReportedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ContentReports_Subject",
                schema: "community",
                table: "ContentReports",
                columns: new[] { "SubjectKind", "SubjectId", "ReportedAt" });

            migrationBuilder.CreateIndex(
                name: "UX_ContentReports_Reporter_Subject",
                schema: "community",
                table: "ContentReports",
                columns: new[] { "ReporterAccountId", "SubjectKind", "SubjectId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AccountBlocks",
                schema: "community");

            migrationBuilder.DropTable(
                name: "ContentReports",
                schema: "community");

            migrationBuilder.DropColumn(
                name: "Visibility",
                schema: "community",
                table: "Profiles");

            migrationBuilder.DropColumn(
                name: "ReportCount",
                schema: "community",
                table: "ModerationItems");
        }
    }
}
