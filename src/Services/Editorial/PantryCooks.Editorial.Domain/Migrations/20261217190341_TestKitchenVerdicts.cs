using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PantryCooks.Editorial.Domain.Migrations
{
    /// <inheritdoc />
    public partial class TestKitchenVerdicts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "RecipeTests",
                schema: "editorial",
                columns: table => new
                {
                    RecipeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RecipeTitle = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    RecipeSlug = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    TestedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Notes = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    TesterAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RecipeTests", x => x.RecipeId);
                });

            migrationBuilder.CreateIndex(
                name: "IX_RecipeTests_Tester",
                schema: "editorial",
                table: "RecipeTests",
                column: "TesterAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_RecipeTests_Updated",
                schema: "editorial",
                table: "RecipeTests",
                column: "UpdatedAt");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "RecipeTests",
                schema: "editorial");
        }
    }
}
