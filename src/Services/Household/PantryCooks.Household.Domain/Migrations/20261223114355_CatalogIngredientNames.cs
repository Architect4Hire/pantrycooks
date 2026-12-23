using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PantryCooks.Household.Domain.Migrations
{
    /// <inheritdoc />
    public partial class CatalogIngredientNames : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Name",
                schema: "household",
                table: "CatalogIngredients",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Name",
                schema: "household",
                table: "CatalogIngredients");
        }
    }
}
