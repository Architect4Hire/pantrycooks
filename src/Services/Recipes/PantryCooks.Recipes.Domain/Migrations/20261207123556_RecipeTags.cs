using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PantryCooks.Recipes.Domain.Migrations
{
    /// <inheritdoc />
    public partial class RecipeTags : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "HasFacts",
                schema: "recipes",
                table: "Ingredients",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "IngredientAllergens",
                schema: "recipes",
                columns: table => new
                {
                    IngredientId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Allergen = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IngredientAllergens", x => new { x.IngredientId, x.Allergen });
                    table.ForeignKey(
                        name: "FK_IngredientAllergens_Ingredients_IngredientId",
                        column: x => x.IngredientId,
                        principalSchema: "recipes",
                        principalTable: "Ingredients",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "IngredientDiets",
                schema: "recipes",
                columns: table => new
                {
                    IngredientId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Diet = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IngredientDiets", x => new { x.IngredientId, x.Diet });
                    table.ForeignKey(
                        name: "FK_IngredientDiets_Ingredients_IngredientId",
                        column: x => x.IngredientId,
                        principalSchema: "recipes",
                        principalTable: "Ingredients",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "RecipeTagAuditEntries",
                schema: "recipes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RecipeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Tag = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Action = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    FromState = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    ToState = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    ActorAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RecipeTagAuditEntries", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "RecipeTagOverrides",
                schema: "recipes",
                columns: table => new
                {
                    RecipeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Tag = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    State = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    LinesFingerprint = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    ModeratorAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    SetAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RecipeTagOverrides", x => new { x.RecipeId, x.Tag });
                    table.ForeignKey(
                        name: "FK_RecipeTagOverrides_Recipes_RecipeId",
                        column: x => x.RecipeId,
                        principalSchema: "recipes",
                        principalTable: "Recipes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_RecipeTagAuditEntries_Actor",
                schema: "recipes",
                table: "RecipeTagAuditEntries",
                column: "ActorAccountId",
                filter: "[ActorAccountId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_RecipeTagAuditEntries_Recipe",
                schema: "recipes",
                table: "RecipeTagAuditEntries",
                columns: new[] { "RecipeId", "At" });

            migrationBuilder.CreateIndex(
                name: "IX_RecipeTagOverrides_Moderator",
                schema: "recipes",
                table: "RecipeTagOverrides",
                column: "ModeratorAccountId",
                filter: "[ModeratorAccountId] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "IngredientAllergens",
                schema: "recipes");

            migrationBuilder.DropTable(
                name: "IngredientDiets",
                schema: "recipes");

            migrationBuilder.DropTable(
                name: "RecipeTagAuditEntries",
                schema: "recipes");

            migrationBuilder.DropTable(
                name: "RecipeTagOverrides",
                schema: "recipes");

            migrationBuilder.DropColumn(
                name: "HasFacts",
                schema: "recipes",
                table: "Ingredients");
        }
    }
}
