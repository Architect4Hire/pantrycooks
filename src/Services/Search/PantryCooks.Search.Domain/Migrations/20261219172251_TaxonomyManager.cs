using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PantryCooks.Search.Domain.Migrations
{
    /// <inheritdoc />
    public partial class TaxonomyManager : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Lede",
                schema: "search",
                table: "TaxonomyTerms",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "MergedIntoId",
                schema: "search",
                table: "TaxonomyTerms",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Paragraphs",
                schema: "search",
                table: "TaxonomyTerms",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_TaxonomyTerms_MergedIntoId",
                schema: "search",
                table: "TaxonomyTerms",
                column: "MergedIntoId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_TaxonomyTerms_MergedIntoId",
                schema: "search",
                table: "TaxonomyTerms");

            migrationBuilder.DropColumn(
                name: "Lede",
                schema: "search",
                table: "TaxonomyTerms");

            migrationBuilder.DropColumn(
                name: "MergedIntoId",
                schema: "search",
                table: "TaxonomyTerms");

            migrationBuilder.DropColumn(
                name: "Paragraphs",
                schema: "search",
                table: "TaxonomyTerms");
        }
    }
}
