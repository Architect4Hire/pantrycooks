using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PantryCooks.Editorial.Domain.Migrations
{
    /// <inheritdoc />
    public partial class Contributors : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Contributors",
                schema: "editorial",
                columns: table => new
                {
                    ItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Origin = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    ExternalUrl = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Contributors", x => x.ItemId);
                    table.ForeignKey(
                        name: "FK_Contributors_EditorialItems_ItemId",
                        column: x => x.ItemId,
                        principalSchema: "editorial",
                        principalTable: "EditorialItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ItemBylines",
                schema: "editorial",
                columns: table => new
                {
                    ItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ContributorItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Position = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ItemBylines", x => new { x.ItemId, x.ContributorItemId });
                    table.ForeignKey(
                        name: "FK_ItemBylines_EditorialItems_ContributorItemId",
                        column: x => x.ContributorItemId,
                        principalSchema: "editorial",
                        principalTable: "EditorialItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ItemBylines_EditorialItems_ItemId",
                        column: x => x.ItemId,
                        principalSchema: "editorial",
                        principalTable: "EditorialItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Contributors_Account",
                schema: "editorial",
                table: "Contributors",
                column: "AccountId");

            migrationBuilder.CreateIndex(
                name: "IX_ItemBylines_Contributor",
                schema: "editorial",
                table: "ItemBylines",
                column: "ContributorItemId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Contributors",
                schema: "editorial");

            migrationBuilder.DropTable(
                name: "ItemBylines",
                schema: "editorial");
        }
    }
}
