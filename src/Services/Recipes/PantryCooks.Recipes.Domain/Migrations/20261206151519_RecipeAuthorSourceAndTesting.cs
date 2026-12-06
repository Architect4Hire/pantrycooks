using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PantryCooks.Recipes.Domain.Migrations
{
    /// <inheritdoc />
    public partial class RecipeAuthorSourceAndTesting : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "AuthorAccountId",
                schema: "recipes",
                table: "Recipes",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Source",
                schema: "recipes",
                table: "Recipes",
                type: "nvarchar(40)",
                maxLength: 40,
                nullable: false,
                defaultValue: "editorial");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "TestedAt",
                schema: "recipes",
                table: "Recipes",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Recipes_Author",
                schema: "recipes",
                table: "Recipes",
                column: "AuthorAccountId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Recipes_Author",
                schema: "recipes",
                table: "Recipes");

            migrationBuilder.DropColumn(
                name: "AuthorAccountId",
                schema: "recipes",
                table: "Recipes");

            migrationBuilder.DropColumn(
                name: "Source",
                schema: "recipes",
                table: "Recipes");

            migrationBuilder.DropColumn(
                name: "TestedAt",
                schema: "recipes",
                table: "Recipes");
        }
    }
}
