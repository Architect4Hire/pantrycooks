using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PantryCooks.Household.Domain.Migrations
{
    /// <inheritdoc />
    public partial class MealPlans : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MealPlanSlots",
                schema: "household",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    HouseholdId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Meal = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    RecipeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RecipeTitle = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    RecipeSlug = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Servings = table.Column<int>(type: "int", nullable: true),
                    Units = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: true),
                    Position = table.Column<int>(type: "int", nullable: false),
                    AddedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    AddedByAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MealPlanSlots", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MealPlanSlots_Households_HouseholdId",
                        column: x => x.HouseholdId,
                        principalSchema: "household",
                        principalTable: "Households",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MealPlanSlots_AddedByAccountId",
                schema: "household",
                table: "MealPlanSlots",
                column: "AddedByAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_MealPlanSlots_HouseholdId_Date_Meal_Position",
                schema: "household",
                table: "MealPlanSlots",
                columns: new[] { "HouseholdId", "Date", "Meal", "Position" });

            migrationBuilder.CreateIndex(
                name: "IX_MealPlanSlots_HouseholdId_Date_Meal_RecipeId",
                schema: "household",
                table: "MealPlanSlots",
                columns: new[] { "HouseholdId", "Date", "Meal", "RecipeId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MealPlanSlots",
                schema: "household");
        }
    }
}
