using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PantryCooks.Recipes.Domain.Migrations
{
    /// <inheritdoc />
    public partial class RecipeTagRefreshes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "RecipeTagRefreshes",
                schema: "recipes",
                columns: table => new
                {
                    IngredientId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    QueuedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ResumeAfterRecipeId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RecipeTagRefreshes", x => x.IngredientId);
                });

            migrationBuilder.CreateIndex(
                name: "IX_RecipeTagRefreshes_Queued",
                schema: "recipes",
                table: "RecipeTagRefreshes",
                column: "QueuedAt");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "RecipeTagRefreshes",
                schema: "recipes");
        }
    }
}
