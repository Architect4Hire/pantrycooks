using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PantryCooks.Household.Domain.Migrations
{
    /// <inheritdoc />
    public partial class MealMarkers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MealPlanMarkers",
                schema: "household",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    HouseholdId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Meal = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Marker = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    MarkedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    MarkedByAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MealPlanMarkers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MealPlanMarkers_Households_HouseholdId",
                        column: x => x.HouseholdId,
                        principalSchema: "household",
                        principalTable: "Households",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MealPlanMarkers_HouseholdId_Date_Meal",
                schema: "household",
                table: "MealPlanMarkers",
                columns: new[] { "HouseholdId", "Date", "Meal" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MealPlanMarkers_MarkedByAccountId",
                schema: "household",
                table: "MealPlanMarkers",
                column: "MarkedByAccountId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MealPlanMarkers",
                schema: "household");
        }
    }
}
