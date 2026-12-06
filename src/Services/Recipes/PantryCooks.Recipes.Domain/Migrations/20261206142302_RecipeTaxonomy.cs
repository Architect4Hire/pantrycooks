using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PantryCooks.Recipes.Domain.Migrations
{
    /// <inheritdoc />
    public partial class RecipeTaxonomy : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "TaxonomyTerms",
                schema: "recipes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Facet = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Key = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    State = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TaxonomyTerms", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "RecipeTaxonomyTerms",
                schema: "recipes",
                columns: table => new
                {
                    RecipeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TermId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Position = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RecipeTaxonomyTerms", x => new { x.RecipeId, x.TermId });
                    table.ForeignKey(
                        name: "FK_RecipeTaxonomyTerms_Recipes_RecipeId",
                        column: x => x.RecipeId,
                        principalSchema: "recipes",
                        principalTable: "Recipes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_RecipeTaxonomyTerms_TaxonomyTerms_TermId",
                        column: x => x.TermId,
                        principalSchema: "recipes",
                        principalTable: "TaxonomyTerms",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "TaxonomyTermNames",
                schema: "recipes",
                columns: table => new
                {
                    TermId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Locale = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TaxonomyTermNames", x => new { x.TermId, x.Locale });
                    table.ForeignKey(
                        name: "FK_TaxonomyTermNames_TaxonomyTerms_TermId",
                        column: x => x.TermId,
                        principalSchema: "recipes",
                        principalTable: "TaxonomyTerms",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_RecipeTaxonomyTerms_Term",
                schema: "recipes",
                table: "RecipeTaxonomyTerms",
                column: "TermId");

            migrationBuilder.CreateIndex(
                name: "UX_TaxonomyTerms_Facet_Key",
                schema: "recipes",
                table: "TaxonomyTerms",
                columns: new[] { "Facet", "Key" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "RecipeTaxonomyTerms",
                schema: "recipes");

            migrationBuilder.DropTable(
                name: "TaxonomyTermNames",
                schema: "recipes");

            migrationBuilder.DropTable(
                name: "TaxonomyTerms",
                schema: "recipes");
        }
    }
}
