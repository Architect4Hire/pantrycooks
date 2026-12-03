using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PantryCooks.Recipes.Domain.Migrations
{
    /// <inheritdoc />
    public partial class AccountErasure : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "OwnerAccountId",
                schema: "recipes",
                table: "RecipePictures",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.CreateTable(
                name: "RecipeAccountErasures",
                schema: "recipes",
                columns: table => new
                {
                    AccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ErasedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RecipeAccountErasures", x => x.AccountId);
                });

            migrationBuilder.CreateIndex(
                name: "IX_RecipePictures_Owner",
                schema: "recipes",
                table: "RecipePictures",
                column: "OwnerAccountId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "RecipeAccountErasures",
                schema: "recipes");

            migrationBuilder.DropIndex(
                name: "IX_RecipePictures_Owner",
                schema: "recipes",
                table: "RecipePictures");

            migrationBuilder.DropColumn(
                name: "OwnerAccountId",
                schema: "recipes",
                table: "RecipePictures");
        }
    }
}
