using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PantryCooks.Recipes.Domain.Migrations
{
    /// <inheritdoc />
    public partial class IngredientLineParse : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "YieldBatchHighDenominator",
                schema: "recipes",
                table: "Recipes",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "YieldBatchHighNumerator",
                schema: "recipes",
                table: "Recipes",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "YieldBatchKind",
                schema: "recipes",
                table: "Recipes",
                type: "nvarchar(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "YieldBatchLowDenominator",
                schema: "recipes",
                table: "Recipes",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "YieldBatchLowNumerator",
                schema: "recipes",
                table: "Recipes",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "YieldBatchUnitKey",
                schema: "recipes",
                table: "Recipes",
                type: "nvarchar(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "YieldBatchUnitText",
                schema: "recipes",
                table: "Recipes",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "IngredientId",
                schema: "recipes",
                table: "RecipeIngredientLines",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsOptional",
                schema: "recipes",
                table: "RecipeIngredientLines",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "Item",
                schema: "recipes",
                table: "RecipeIngredientLines",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ParseConfidence",
                schema: "recipes",
                table: "RecipeIngredientLines",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ParseReasons",
                schema: "recipes",
                table: "RecipeIngredientLines",
                type: "nvarchar(400)",
                maxLength: 400,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ParseStatus",
                schema: "recipes",
                table: "RecipeIngredientLines",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ParsedAt",
                schema: "recipes",
                table: "RecipeIngredientLines",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ParserVersion",
                schema: "recipes",
                table: "RecipeIngredientLines",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Preparation",
                schema: "recipes",
                table: "RecipeIngredientLines",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "QuantityHighDenominator",
                schema: "recipes",
                table: "RecipeIngredientLines",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "QuantityHighNumerator",
                schema: "recipes",
                table: "RecipeIngredientLines",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "QuantityKind",
                schema: "recipes",
                table: "RecipeIngredientLines",
                type: "nvarchar(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "QuantityLowDenominator",
                schema: "recipes",
                table: "RecipeIngredientLines",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "QuantityLowNumerator",
                schema: "recipes",
                table: "RecipeIngredientLines",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UnitKey",
                schema: "recipes",
                table: "RecipeIngredientLines",
                type: "nvarchar(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UnitText",
                schema: "recipes",
                table: "RecipeIngredientLines",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Ingredients",
                schema: "recipes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Key = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    State = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    MergedIntoId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Version = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Ingredients", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "IngredientNames",
                schema: "recipes",
                columns: table => new
                {
                    IngredientId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Locale = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Singular = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    Plural = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IngredientNames", x => new { x.IngredientId, x.Locale });
                    table.ForeignKey(
                        name: "FK_IngredientNames_Ingredients_IngredientId",
                        column: x => x.IngredientId,
                        principalSchema: "recipes",
                        principalTable: "Ingredients",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "IngredientWords",
                schema: "recipes",
                columns: table => new
                {
                    IngredientId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Locale = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Form = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IngredientWords", x => new { x.IngredientId, x.Locale, x.Form });
                    table.ForeignKey(
                        name: "FK_IngredientWords_Ingredients_IngredientId",
                        column: x => x.IngredientId,
                        principalSchema: "recipes",
                        principalTable: "Ingredients",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_RecipeIngredientLines_Ingredient",
                schema: "recipes",
                table: "RecipeIngredientLines",
                column: "IngredientId",
                filter: "[IngredientId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_RecipeIngredientLines_ParseStatus",
                schema: "recipes",
                table: "RecipeIngredientLines",
                columns: new[] { "ParseStatus", "Id" });

            migrationBuilder.CreateIndex(
                name: "UX_Ingredients_Key",
                schema: "recipes",
                table: "Ingredients",
                column: "Key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_IngredientWords_Locale_Form",
                schema: "recipes",
                table: "IngredientWords",
                columns: new[] { "Locale", "Form" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "IngredientNames",
                schema: "recipes");

            migrationBuilder.DropTable(
                name: "IngredientWords",
                schema: "recipes");

            migrationBuilder.DropTable(
                name: "Ingredients",
                schema: "recipes");

            migrationBuilder.DropIndex(
                name: "IX_RecipeIngredientLines_Ingredient",
                schema: "recipes",
                table: "RecipeIngredientLines");

            migrationBuilder.DropIndex(
                name: "IX_RecipeIngredientLines_ParseStatus",
                schema: "recipes",
                table: "RecipeIngredientLines");

            migrationBuilder.DropColumn(
                name: "YieldBatchHighDenominator",
                schema: "recipes",
                table: "Recipes");

            migrationBuilder.DropColumn(
                name: "YieldBatchHighNumerator",
                schema: "recipes",
                table: "Recipes");

            migrationBuilder.DropColumn(
                name: "YieldBatchKind",
                schema: "recipes",
                table: "Recipes");

            migrationBuilder.DropColumn(
                name: "YieldBatchLowDenominator",
                schema: "recipes",
                table: "Recipes");

            migrationBuilder.DropColumn(
                name: "YieldBatchLowNumerator",
                schema: "recipes",
                table: "Recipes");

            migrationBuilder.DropColumn(
                name: "YieldBatchUnitKey",
                schema: "recipes",
                table: "Recipes");

            migrationBuilder.DropColumn(
                name: "YieldBatchUnitText",
                schema: "recipes",
                table: "Recipes");

            migrationBuilder.DropColumn(
                name: "IngredientId",
                schema: "recipes",
                table: "RecipeIngredientLines");

            migrationBuilder.DropColumn(
                name: "IsOptional",
                schema: "recipes",
                table: "RecipeIngredientLines");

            migrationBuilder.DropColumn(
                name: "Item",
                schema: "recipes",
                table: "RecipeIngredientLines");

            migrationBuilder.DropColumn(
                name: "ParseConfidence",
                schema: "recipes",
                table: "RecipeIngredientLines");

            migrationBuilder.DropColumn(
                name: "ParseReasons",
                schema: "recipes",
                table: "RecipeIngredientLines");

            migrationBuilder.DropColumn(
                name: "ParseStatus",
                schema: "recipes",
                table: "RecipeIngredientLines");

            migrationBuilder.DropColumn(
                name: "ParsedAt",
                schema: "recipes",
                table: "RecipeIngredientLines");

            migrationBuilder.DropColumn(
                name: "ParserVersion",
                schema: "recipes",
                table: "RecipeIngredientLines");

            migrationBuilder.DropColumn(
                name: "Preparation",
                schema: "recipes",
                table: "RecipeIngredientLines");

            migrationBuilder.DropColumn(
                name: "QuantityHighDenominator",
                schema: "recipes",
                table: "RecipeIngredientLines");

            migrationBuilder.DropColumn(
                name: "QuantityHighNumerator",
                schema: "recipes",
                table: "RecipeIngredientLines");

            migrationBuilder.DropColumn(
                name: "QuantityKind",
                schema: "recipes",
                table: "RecipeIngredientLines");

            migrationBuilder.DropColumn(
                name: "QuantityLowDenominator",
                schema: "recipes",
                table: "RecipeIngredientLines");

            migrationBuilder.DropColumn(
                name: "QuantityLowNumerator",
                schema: "recipes",
                table: "RecipeIngredientLines");

            migrationBuilder.DropColumn(
                name: "UnitKey",
                schema: "recipes",
                table: "RecipeIngredientLines");

            migrationBuilder.DropColumn(
                name: "UnitText",
                schema: "recipes",
                table: "RecipeIngredientLines");
        }
    }
}
