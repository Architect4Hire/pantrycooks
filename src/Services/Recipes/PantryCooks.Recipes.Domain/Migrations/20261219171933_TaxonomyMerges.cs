using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PantryCooks.Recipes.Domain.Migrations
{
    /// <inheritdoc />
    public partial class TaxonomyMerges : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "MergedIntoId",
                schema: "recipes",
                table: "TaxonomyTerms",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_TaxonomyTerms_MergedInto",
                schema: "recipes",
                table: "TaxonomyTerms",
                column: "MergedIntoId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_TaxonomyTerms_MergedInto",
                schema: "recipes",
                table: "TaxonomyTerms");

            migrationBuilder.DropColumn(
                name: "MergedIntoId",
                schema: "recipes",
                table: "TaxonomyTerms");
        }
    }
}
