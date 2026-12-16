using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PantryCooks.Community.Domain.Migrations
{
    /// <inheritdoc />
    public partial class Profiles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "AuthorAccountId",
                schema: "community",
                table: "Recipes",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ProfileEdits",
                schema: "community",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProfileId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SentAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProfileEdits", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Profiles",
                schema: "community",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Handle = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    DisplayName = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Bio = table.Column<string>(type: "nvarchar(280)", maxLength: 280, nullable: true),
                    PictureAssetId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ContentVersion = table.Column<int>(type: "int", nullable: false),
                    ContentState = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    ContentReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    PublishedDisplayName = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    PublishedBio = table.Column<string>(type: "nvarchar(280)", maxLength: 280, nullable: true),
                    PublishedPictureAssetId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    PublishedContentVersion = table.Column<int>(type: "int", nullable: true),
                    PublishedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Profiles", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Recipes_Author",
                schema: "community",
                table: "Recipes",
                columns: new[] { "AuthorAccountId", "PublishedAt", "RecipeId" });

            migrationBuilder.CreateIndex(
                name: "IX_ProfileEdits_Account",
                schema: "community",
                table: "ProfileEdits",
                columns: new[] { "AccountId", "SentAt" });

            migrationBuilder.CreateIndex(
                name: "UX_Profiles_Account",
                schema: "community",
                table: "Profiles",
                column: "AccountId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_Profiles_Handle",
                schema: "community",
                table: "Profiles",
                column: "Handle",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ProfileEdits",
                schema: "community");

            migrationBuilder.DropTable(
                name: "Profiles",
                schema: "community");

            migrationBuilder.DropIndex(
                name: "IX_Recipes_Author",
                schema: "community",
                table: "Recipes");

            migrationBuilder.DropColumn(
                name: "AuthorAccountId",
                schema: "community",
                table: "Recipes");
        }
    }
}
