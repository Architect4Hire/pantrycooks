using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PantryCooks.Household.Domain.Migrations
{
    /// <inheritdoc />
    public partial class PlanBuiltLines : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "PlanSlotId",
                schema: "household",
                table: "ShoppingListLines",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ShoppingListLines_HouseholdId_ListId_PlanSlotId_RecipeLineId",
                schema: "household",
                table: "ShoppingListLines",
                columns: new[] { "HouseholdId", "ListId", "PlanSlotId", "RecipeLineId" },
                unique: true,
                filter: "[PlanSlotId] IS NOT NULL AND [RecipeLineId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ShoppingListLines_PlanSlotId",
                schema: "household",
                table: "ShoppingListLines",
                column: "PlanSlotId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ShoppingListLines_HouseholdId_ListId_PlanSlotId_RecipeLineId",
                schema: "household",
                table: "ShoppingListLines");

            migrationBuilder.DropIndex(
                name: "IX_ShoppingListLines_PlanSlotId",
                schema: "household",
                table: "ShoppingListLines");

            migrationBuilder.DropColumn(
                name: "PlanSlotId",
                schema: "household",
                table: "ShoppingListLines");
        }
    }
}
