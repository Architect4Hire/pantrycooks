using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PantryCooks.Household.Domain.Migrations
{
    /// <inheritdoc />
    public partial class ShoppingLists : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ShoppingLists",
                schema: "household",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    HouseholdId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ShoppingLists", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ShoppingLists_Households_HouseholdId",
                        column: x => x.HouseholdId,
                        principalSchema: "household",
                        principalTable: "Households",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ShoppingListLines",
                schema: "household",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    HouseholdId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ListId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Label = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Amount = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: true),
                    QuantityKind = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: true),
                    Numerator = table.Column<long>(type: "bigint", nullable: true),
                    Denominator = table.Column<long>(type: "bigint", nullable: true),
                    HighNumerator = table.Column<long>(type: "bigint", nullable: true),
                    HighDenominator = table.Column<long>(type: "bigint", nullable: true),
                    Unit = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: true),
                    IngredientKey = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    RecipeId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RecipeLineId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RecipeTitle = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    RecipeSlug = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    AddedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    AddedByAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CheckedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    CheckedByAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ShoppingListLines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ShoppingListLines_Households_HouseholdId",
                        column: x => x.HouseholdId,
                        principalSchema: "household",
                        principalTable: "Households",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ShoppingListLines_ShoppingLists_ListId",
                        column: x => x.ListId,
                        principalSchema: "household",
                        principalTable: "ShoppingLists",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_ShoppingListLines_AddedByAccountId",
                schema: "household",
                table: "ShoppingListLines",
                column: "AddedByAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_ShoppingListLines_CheckedByAccountId",
                schema: "household",
                table: "ShoppingListLines",
                column: "CheckedByAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_ShoppingListLines_HouseholdId_ListId_AddedAt",
                schema: "household",
                table: "ShoppingListLines",
                columns: new[] { "HouseholdId", "ListId", "AddedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ShoppingListLines_ListId",
                schema: "household",
                table: "ShoppingListLines",
                column: "ListId");

            migrationBuilder.CreateIndex(
                name: "IX_ShoppingLists_HouseholdId",
                schema: "household",
                table: "ShoppingLists",
                column: "HouseholdId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ShoppingListLines",
                schema: "household");

            migrationBuilder.DropTable(
                name: "ShoppingLists",
                schema: "household");
        }
    }
}
