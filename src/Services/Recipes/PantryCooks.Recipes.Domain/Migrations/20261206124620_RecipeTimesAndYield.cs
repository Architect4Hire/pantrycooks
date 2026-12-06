using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PantryCooks.Recipes.Domain.Migrations
{
    /// <inheritdoc />
    public partial class RecipeTimesAndYield : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "CookMinutes",
                schema: "recipes",
                table: "Recipes",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Difficulty",
                schema: "recipes",
                table: "Recipes",
                type: "nvarchar(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PrepMinutes",
                schema: "recipes",
                table: "Recipes",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "RestMinutes",
                schema: "recipes",
                table: "Recipes",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Servings",
                schema: "recipes",
                table: "Recipes",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "YieldText",
                schema: "recipes",
                table: "Recipes",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CookMinutes",
                schema: "recipes",
                table: "Recipes");

            migrationBuilder.DropColumn(
                name: "Difficulty",
                schema: "recipes",
                table: "Recipes");

            migrationBuilder.DropColumn(
                name: "PrepMinutes",
                schema: "recipes",
                table: "Recipes");

            migrationBuilder.DropColumn(
                name: "RestMinutes",
                schema: "recipes",
                table: "Recipes");

            migrationBuilder.DropColumn(
                name: "Servings",
                schema: "recipes",
                table: "Recipes");

            migrationBuilder.DropColumn(
                name: "YieldText",
                schema: "recipes",
                table: "Recipes");
        }
    }
}
