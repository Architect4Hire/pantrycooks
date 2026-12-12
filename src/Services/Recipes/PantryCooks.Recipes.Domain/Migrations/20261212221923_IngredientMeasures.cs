using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PantryCooks.Recipes.Domain.Migrations
{
    /// <inheritdoc />
    public partial class IngredientMeasures : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "DensityAmount",
                schema: "recipes",
                table: "Ingredients",
                type: "decimal(12,4)",
                precision: 12,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "DensityGrams",
                schema: "recipes",
                table: "Ingredients",
                type: "decimal(12,4)",
                precision: 12,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DensityUnit",
                schema: "recipes",
                table: "Ingredients",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "HasMeasures",
                schema: "recipes",
                table: "Ingredients",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "Measure",
                schema: "recipes",
                table: "Ingredients",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DensityAmount",
                schema: "recipes",
                table: "Ingredients");

            migrationBuilder.DropColumn(
                name: "DensityGrams",
                schema: "recipes",
                table: "Ingredients");

            migrationBuilder.DropColumn(
                name: "DensityUnit",
                schema: "recipes",
                table: "Ingredients");

            migrationBuilder.DropColumn(
                name: "HasMeasures",
                schema: "recipes",
                table: "Ingredients");

            migrationBuilder.DropColumn(
                name: "Measure",
                schema: "recipes",
                table: "Ingredients");
        }
    }
}
