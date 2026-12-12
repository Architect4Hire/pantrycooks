using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PantryCooks.Search.Domain.Migrations
{
    /// <inheritdoc />
    public partial class HomeFeed : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "RecipeViewCounts",
                schema: "search",
                columns: table => new
                {
                    RecipeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Views = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RecipeViewCounts", x => x.RecipeId);
                    table.ForeignKey(
                        name: "FK_RecipeViewCounts_RecipeDocuments_RecipeId",
                        column: x => x.RecipeId,
                        principalSchema: "search",
                        principalTable: "RecipeDocuments",
                        principalColumn: "RecipeId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "TrendingRecipes",
                schema: "search",
                columns: table => new
                {
                    RecipeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Rank = table.Column<int>(type: "int", nullable: false),
                    Score = table.Column<double>(type: "float", nullable: false),
                    ComputedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TrendingRecipes", x => x.RecipeId);
                    table.ForeignKey(
                        name: "FK_TrendingRecipes_RecipeDocuments_RecipeId",
                        column: x => x.RecipeId,
                        principalSchema: "search",
                        principalTable: "RecipeDocuments",
                        principalColumn: "RecipeId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ViewRankingState",
                schema: "search",
                columns: table => new
                {
                    Name = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    WindowStart = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    WindowEnd = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ComputedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Partial = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ViewRankingState", x => x.Name);
                });

            migrationBuilder.CreateIndex(
                name: "IX_RecipeViewCounts_Views",
                schema: "search",
                table: "RecipeViewCounts",
                column: "Views");

            migrationBuilder.CreateIndex(
                name: "IX_TrendingRecipes_Rank",
                schema: "search",
                table: "TrendingRecipes",
                column: "Rank");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "RecipeViewCounts",
                schema: "search");

            migrationBuilder.DropTable(
                name: "TrendingRecipes",
                schema: "search");

            migrationBuilder.DropTable(
                name: "ViewRankingState",
                schema: "search");
        }
    }
}
