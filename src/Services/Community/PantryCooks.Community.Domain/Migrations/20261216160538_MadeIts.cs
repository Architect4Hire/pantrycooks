using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PantryCooks.Community.Domain.Migrations
{
    /// <inheritdoc />
    public partial class MadeIts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "MadeItCount",
                schema: "community",
                table: "RecipeRatingSummaries",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "MadeItGalleryCount",
                schema: "community",
                table: "RecipeRatingSummaries",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "AccountErasures",
                schema: "community",
                columns: table => new
                {
                    AccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ErasedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AccountErasures", x => x.AccountId);
                });

            migrationBuilder.CreateTable(
                name: "Pictures",
                schema: "community",
                columns: table => new
                {
                    AssetId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AssetVersionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OwnerAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Purpose = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Width = table.Column<int>(type: "int", nullable: false),
                    Height = table.Column<int>(type: "int", nullable: false),
                    AltText = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    RightsHolder = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Attribution = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    ReadyAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ObservedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Pictures", x => x.AssetId);
                });

            migrationBuilder.CreateTable(
                name: "RecipeMadeIts",
                schema: "community",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RecipeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AuthorAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    MadeOn = table.Column<DateOnly>(type: "date", nullable: false),
                    Note = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    ContentVersion = table.Column<int>(type: "int", nullable: false),
                    ContentState = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    ContentReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    PublishedNote = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    PublishedContentVersion = table.Column<int>(type: "int", nullable: true),
                    PublishedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RecipeMadeIts", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PictureRenditions",
                schema: "community",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AssetId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Format = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    MediaType = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Width = table.Column<int>(type: "int", nullable: false),
                    Height = table.Column<int>(type: "int", nullable: false),
                    ByteSize = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PictureRenditions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PictureRenditions_Pictures_AssetId",
                        column: x => x.AssetId,
                        principalSchema: "community",
                        principalTable: "Pictures",
                        principalColumn: "AssetId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "RecipeMadeItPhotos",
                schema: "community",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MadeItId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AssetId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Position = table.Column<int>(type: "int", nullable: false),
                    PublishedContentVersion = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RecipeMadeItPhotos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RecipeMadeItPhotos_RecipeMadeIts_MadeItId",
                        column: x => x.MadeItId,
                        principalSchema: "community",
                        principalTable: "RecipeMadeIts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PictureRenditions_Asset",
                schema: "community",
                table: "PictureRenditions",
                columns: new[] { "AssetId", "Width" });

            migrationBuilder.CreateIndex(
                name: "IX_Pictures_Owner",
                schema: "community",
                table: "Pictures",
                column: "OwnerAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_RecipeMadeItPhotos_Asset",
                schema: "community",
                table: "RecipeMadeItPhotos",
                column: "AssetId");

            migrationBuilder.CreateIndex(
                name: "UX_RecipeMadeItPhotos_MadeItAsset",
                schema: "community",
                table: "RecipeMadeItPhotos",
                columns: new[] { "MadeItId", "AssetId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RecipeMadeIts_Author",
                schema: "community",
                table: "RecipeMadeIts",
                columns: new[] { "AuthorAccountId", "UpdatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_RecipeMadeIts_Recipe",
                schema: "community",
                table: "RecipeMadeIts",
                columns: new[] { "RecipeId", "PublishedAt", "Id" });

            migrationBuilder.CreateIndex(
                name: "UX_RecipeMadeIts_RecipeAccountDay",
                schema: "community",
                table: "RecipeMadeIts",
                columns: new[] { "RecipeId", "AuthorAccountId", "MadeOn" },
                unique: true,
                filter: "[AuthorAccountId] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AccountErasures",
                schema: "community");

            migrationBuilder.DropTable(
                name: "PictureRenditions",
                schema: "community");

            migrationBuilder.DropTable(
                name: "RecipeMadeItPhotos",
                schema: "community");

            migrationBuilder.DropTable(
                name: "Pictures",
                schema: "community");

            migrationBuilder.DropTable(
                name: "RecipeMadeIts",
                schema: "community");

            migrationBuilder.DropColumn(
                name: "MadeItCount",
                schema: "community",
                table: "RecipeRatingSummaries");

            migrationBuilder.DropColumn(
                name: "MadeItGalleryCount",
                schema: "community",
                table: "RecipeRatingSummaries");
        }
    }
}
