using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PantryCooks.Community.Domain.Migrations
{
    /// <inheritdoc />
    public partial class RatingsAndReviews : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Backfills",
                schema: "community",
                columns: table => new
                {
                    Name = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    ResumeAfter = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CompletedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Backfills", x => x.Name);
                });

            migrationBuilder.CreateTable(
                name: "RecipeRatingSummaries",
                schema: "community",
                columns: table => new
                {
                    RecipeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RatingCount = table.Column<int>(type: "int", nullable: false),
                    RatingSum = table.Column<long>(type: "bigint", nullable: false),
                    ReviewCount = table.Column<int>(type: "int", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ReconciledAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RecipeRatingSummaries", x => x.RecipeId);
                });

            migrationBuilder.CreateTable(
                name: "RecipeReviews",
                schema: "community",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RecipeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AuthorAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Stars = table.Column<int>(type: "int", nullable: false),
                    Body = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                    BodyVersion = table.Column<int>(type: "int", nullable: false),
                    BodyState = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    BodyReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    PublishedBody = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                    PublishedBodyVersion = table.Column<int>(type: "int", nullable: true),
                    PublishedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RecipeReviews", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Recipes",
                schema: "community",
                columns: table => new
                {
                    RecipeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    Title = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Slug = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Hidden = table.Column<bool>(type: "bit", nullable: false),
                    PublishedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ReceivedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Recipes", x => x.RecipeId);
                });

            migrationBuilder.CreateIndex(
                name: "IX_RecipeRatingSummaries_Reconciled",
                schema: "community",
                table: "RecipeRatingSummaries",
                column: "ReconciledAt");

            migrationBuilder.CreateIndex(
                name: "IX_RecipeReviews_Author",
                schema: "community",
                table: "RecipeReviews",
                columns: new[] { "AuthorAccountId", "UpdatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_RecipeReviews_Recipe",
                schema: "community",
                table: "RecipeReviews",
                columns: new[] { "RecipeId", "UpdatedAt", "Id" });

            migrationBuilder.CreateIndex(
                name: "UX_RecipeReviews_RecipeAccount",
                schema: "community",
                table: "RecipeReviews",
                columns: new[] { "RecipeId", "AuthorAccountId" },
                unique: true,
                filter: "[AuthorAccountId] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Backfills",
                schema: "community");

            migrationBuilder.DropTable(
                name: "RecipeRatingSummaries",
                schema: "community");

            migrationBuilder.DropTable(
                name: "RecipeReviews",
                schema: "community");

            migrationBuilder.DropTable(
                name: "Recipes",
                schema: "community");
        }
    }
}
