using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PantryCooks.Search.Domain.Migrations
{
    /// <inheritdoc />
    public partial class IngredientFilters : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "MergedIntoId",
                schema: "search",
                table: "Ingredients",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "IngredientWords",
                schema: "search",
                columns: table => new
                {
                    Word = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    IngredientId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IngredientWords", x => new { x.Word, x.IngredientId });
                    table.ForeignKey(
                        name: "FK_IngredientWords_Ingredients_IngredientId",
                        column: x => x.IngredientId,
                        principalSchema: "search",
                        principalTable: "Ingredients",
                        principalColumn: "IngredientId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Ingredients_MergedIntoId",
                schema: "search",
                table: "Ingredients",
                column: "MergedIntoId");

            migrationBuilder.CreateIndex(
                name: "IX_IngredientWords_IngredientId",
                schema: "search",
                table: "IngredientWords",
                column: "IngredientId");

            // The word rows of every ingredient already copied, from its words column (RP.1.15): the copy applies a
            // message only when it is newer, so nothing Catalog sends again would write them.
            migrationBuilder.Sql("""
                INSERT INTO [search].[IngredientWords] ([Word], [IngredientId])
                SELECT DISTINCT CAST([value] AS nvarchar(200)), [IngredientId]
                FROM [search].[Ingredients]
                CROSS APPLY OPENJSON([Words])
                WHERE LEN([value]) BETWEEN 1 AND 200;
                """);

            // A merged ingredient's survivor was never copied. Its version back to 0 has Catalog's read, which Search
            // makes every time it starts, write it again with the survivor; a merged one has no words, so nothing else moves.
            migrationBuilder.Sql("""
                UPDATE [search].[Ingredients] SET [Version] = 0 WHERE [State] = N'merged';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "IngredientWords",
                schema: "search");

            migrationBuilder.DropIndex(
                name: "IX_Ingredients_MergedIntoId",
                schema: "search",
                table: "Ingredients");

            migrationBuilder.DropColumn(
                name: "MergedIntoId",
                schema: "search",
                table: "Ingredients");
        }
    }
}
