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
                column: "MergedIntoId",
                filter: "[MergedIntoId] IS NOT NULL");

            // Whatever Catalog published before this column existed was kept without a merge, and would never be
            // read again: a copy takes only a newer version. Every version is therefore forgotten, so the backfill this
            // service runs when it starts reads each term afresh. The terms themselves stay as they are meanwhile.
            migrationBuilder.Sql("UPDATE [recipes].[TaxonomyTerms] SET [Version] = 0;");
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
