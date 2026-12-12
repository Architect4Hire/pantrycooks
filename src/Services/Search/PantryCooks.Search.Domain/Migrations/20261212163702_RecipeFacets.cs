using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PantryCooks.Search.Domain.Migrations
{
    /// <inheritdoc />
    public partial class RecipeFacets : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AllergenTags",
                schema: "search",
                table: "RecipeDocuments",
                type: "nvarchar(max)",
                nullable: false,
                // An empty JSON array, not an empty string: a row written before the tags reads as nothing known —
                // no diet suited and no allergen confirmed absent — which is the safe answer. The recipe fill for
                // copy version 2 then writes the real tags (RP.1.16, PC-198).
                defaultValue: "[]");

            migrationBuilder.AddColumn<int>(
                name: "CopyVersion",
                schema: "search",
                table: "RecipeDocuments",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "DietTags",
                schema: "search",
                table: "RecipeDocuments",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "[]");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AllergenTags",
                schema: "search",
                table: "RecipeDocuments");

            migrationBuilder.DropColumn(
                name: "CopyVersion",
                schema: "search",
                table: "RecipeDocuments");

            migrationBuilder.DropColumn(
                name: "DietTags",
                schema: "search",
                table: "RecipeDocuments");
        }
    }
}
