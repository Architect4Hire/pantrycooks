using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PantryCooks.Catalog.Domain.Migrations
{
    /// <inheritdoc />
    public partial class TaxonomyEditors : Migration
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

            migrationBuilder.CreateTable(
                name: "TaxonomyTermLandings",
                schema: "catalog",
                columns: table => new
                {
                    TermId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Locale = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Lede = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    Body = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TaxonomyTermLandings", x => new { x.TermId, x.Locale });
                    table.ForeignKey(
                        name: "FK_TaxonomyTermLandings_TaxonomyTerms_TermId",
                        column: x => x.TermId,
                        principalSchema: "catalog",
                        principalTable: "TaxonomyTerms",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TaxonomyTerms_MergedIntoId",
                schema: "catalog",
                table: "TaxonomyTerms",
                column: "MergedIntoId");

            migrationBuilder.AddForeignKey(
                name: "FK_TaxonomyTerms_TaxonomyTerms_MergedIntoId",
                schema: "catalog",
                table: "TaxonomyTerms",
                column: "MergedIntoId",
                principalSchema: "catalog",
                principalTable: "TaxonomyTerms",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_TaxonomyTerms_TaxonomyTerms_MergedIntoId",
                schema: "catalog",
                table: "TaxonomyTerms");

            migrationBuilder.DropTable(
                name: "TaxonomyTermLandings",
                schema: "catalog");

            migrationBuilder.DropIndex(
                name: "IX_TaxonomyTerms_MergedIntoId",
                schema: "catalog",
                table: "TaxonomyTerms");

            migrationBuilder.DropColumn(
                name: "MergedIntoId",
                schema: "catalog",
                table: "TaxonomyTerms");
        }
    }
}
