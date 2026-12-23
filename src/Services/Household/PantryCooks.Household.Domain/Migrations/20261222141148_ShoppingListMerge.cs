using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PantryCooks.Household.Domain.Migrations
{
    /// <inheritdoc />
    public partial class ShoppingListMerge : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CountWord",
                schema: "household",
                table: "ShoppingListLines",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IngredientName",
                schema: "household",
                table: "ShoppingListLines",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "PlainCount",
                schema: "household",
                table: "ShoppingListLines",
                type: "bit",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CountWord",
                schema: "household",
                table: "ShoppingListLines");

            migrationBuilder.DropColumn(
                name: "IngredientName",
                schema: "household",
                table: "ShoppingListLines");

            migrationBuilder.DropColumn(
                name: "PlainCount",
                schema: "household",
                table: "ShoppingListLines");
        }
    }
}
