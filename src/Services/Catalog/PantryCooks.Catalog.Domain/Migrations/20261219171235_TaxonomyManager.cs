using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PantryCooks.Catalog.Domain.Migrations
{
    /// <inheritdoc />
    public partial class TaxonomyManager : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "MergedIntoId",
                schema: "catalog",
                table: "TaxonomyTerms",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Lede",
                schema: "catalog",
                table: "TaxonomyTermNames",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Paragraphs",
                schema: "catalog",
                table: "TaxonomyTermNames",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_TaxonomyTerms_MergedInto",
                schema: "catalog",
                table: "TaxonomyTerms",
                column: "MergedIntoId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_TaxonomyTerms_MergedInto",
                schema: "catalog",
                table: "TaxonomyTerms");

            migrationBuilder.DropColumn(
                name: "MergedIntoId",
                schema: "catalog",
                table: "TaxonomyTerms");

            migrationBuilder.DropColumn(
                name: "Lede",
                schema: "catalog",
                table: "TaxonomyTermNames");

            migrationBuilder.DropColumn(
                name: "Paragraphs",
                schema: "catalog",
                table: "TaxonomyTermNames");
        }
    }
}
