using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PantryCooks.Catalog.Domain.Migrations
{
    /// <inheritdoc />
    public partial class IngredientMeasures : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Measure",
                schema: "catalog",
                table: "Ingredients",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Measure",
                schema: "catalog",
                table: "Ingredients");
        }
    }
}
