using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PantryCooks.Household.Domain.Migrations
{
    /// <inheritdoc />
    public partial class StoresAndAisles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "StoreId",
                schema: "household",
                table: "ShoppingLists",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "CatalogAisles",
                schema: "household",
                columns: table => new
                {
                    Key = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    Position = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CatalogAisles", x => x.Key);
                });

            migrationBuilder.CreateTable(
                name: "CatalogIngredients",
                schema: "household",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Key = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    State = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    MergedIntoId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Version = table.Column<int>(type: "int", nullable: false),
                    AisleKey = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CatalogIngredients", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Stores",
                schema: "household",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    HouseholdId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Stores", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Stores_Households_HouseholdId",
                        column: x => x.HouseholdId,
                        principalSchema: "household",
                        principalTable: "Households",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "StoreAisles",
                schema: "household",
                columns: table => new
                {
                    StoreId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AisleKey = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    HouseholdId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Position = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StoreAisles", x => new { x.StoreId, x.AisleKey });
                    table.ForeignKey(
                        name: "FK_StoreAisles_Households_HouseholdId",
                        column: x => x.HouseholdId,
                        principalSchema: "household",
                        principalTable: "Households",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_StoreAisles_Stores_StoreId",
                        column: x => x.StoreId,
                        principalSchema: "household",
                        principalTable: "Stores",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_ShoppingLists_StoreId",
                schema: "household",
                table: "ShoppingLists",
                column: "StoreId");

            migrationBuilder.CreateIndex(
                name: "IX_CatalogIngredients_Key",
                schema: "household",
                table: "CatalogIngredients",
                column: "Key");

            migrationBuilder.CreateIndex(
                name: "IX_StoreAisles_HouseholdId",
                schema: "household",
                table: "StoreAisles",
                column: "HouseholdId");

            migrationBuilder.CreateIndex(
                name: "IX_Stores_HouseholdId",
                schema: "household",
                table: "Stores",
                column: "HouseholdId");

            migrationBuilder.AddForeignKey(
                name: "FK_ShoppingLists_Stores_StoreId",
                schema: "household",
                table: "ShoppingLists",
                column: "StoreId",
                principalSchema: "household",
                principalTable: "Stores",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ShoppingLists_Stores_StoreId",
                schema: "household",
                table: "ShoppingLists");

            migrationBuilder.DropTable(
                name: "CatalogAisles",
                schema: "household");

            migrationBuilder.DropTable(
                name: "CatalogIngredients",
                schema: "household");

            migrationBuilder.DropTable(
                name: "StoreAisles",
                schema: "household");

            migrationBuilder.DropTable(
                name: "Stores",
                schema: "household");

            migrationBuilder.DropIndex(
                name: "IX_ShoppingLists_StoreId",
                schema: "household",
                table: "ShoppingLists");

            migrationBuilder.DropColumn(
                name: "StoreId",
                schema: "household",
                table: "ShoppingLists");
        }
    }
}
