using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PantryCooks.Catalog.Domain.Migrations
{
    /// <inheritdoc />
    public partial class IngredientDiets : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "IngredientDiets",
                schema: "catalog",
                columns: table => new
                {
                    IngredientId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DietKey = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Source = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Citation = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IngredientDiets", x => new { x.IngredientId, x.DietKey });
                    table.ForeignKey(
                        name: "FK_IngredientDiets_Diets_DietKey",
                        column: x => x.DietKey,
                        principalSchema: "catalog",
                        principalTable: "Diets",
                        principalColumn: "Key",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_IngredientDiets_Ingredients_IngredientId",
                        column: x => x.IngredientId,
                        principalSchema: "catalog",
                        principalTable: "Ingredients",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_IngredientDiets_DietKey",
                schema: "catalog",
                table: "IngredientDiets",
                column: "DietKey");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "IngredientDiets",
                schema: "catalog");
        }
    }
}
