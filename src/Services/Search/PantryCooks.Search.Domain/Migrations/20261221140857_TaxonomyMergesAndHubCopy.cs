using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PantryCooks.Search.Domain.Migrations
{
    /// <inheritdoc />
    public partial class TaxonomyMergesAndHubCopy : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "LandingLede",
                schema: "search",
                table: "TaxonomyTerms",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LandingParagraphs",
                schema: "search",
                table: "TaxonomyTerms",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "MergedIntoId",
                schema: "search",
                table: "TaxonomyTerms",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_TaxonomyTerms_Facet_Key",
                schema: "search",
                table: "TaxonomyTerms",
                columns: new[] { "Facet", "Key" });

            // Whatever Catalog published before this column existed was kept without a merge or a hub's copy, and would never be
            // read again: a copy takes only a newer version. Every version is therefore forgotten, so the backfill this
            // service runs when it starts reads each term afresh. The terms themselves stay as they are meanwhile.
            migrationBuilder.Sql("UPDATE [search].[TaxonomyTerms] SET [Version] = 0;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_TaxonomyTerms_Facet_Key",
                schema: "search",
                table: "TaxonomyTerms");

            migrationBuilder.DropColumn(
                name: "LandingLede",
                schema: "search",
                table: "TaxonomyTerms");

            migrationBuilder.DropColumn(
                name: "LandingParagraphs",
                schema: "search",
                table: "TaxonomyTerms");

            migrationBuilder.DropColumn(
                name: "MergedIntoId",
                schema: "search",
                table: "TaxonomyTerms");
        }
    }
}
