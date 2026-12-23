using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PantryCooks.Household.Domain.Migrations
{
    /// <inheritdoc />
    public partial class NamedLists : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ShoppingLists_HouseholdId",
                schema: "household",
                table: "ShoppingLists");

            migrationBuilder.CreateIndex(
                name: "IX_ShoppingLists_HouseholdId",
                schema: "household",
                table: "ShoppingLists",
                column: "HouseholdId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ShoppingLists_HouseholdId",
                schema: "household",
                table: "ShoppingLists");

            migrationBuilder.CreateIndex(
                name: "IX_ShoppingLists_HouseholdId",
                schema: "household",
                table: "ShoppingLists",
                column: "HouseholdId",
                unique: true);
        }
    }
}
