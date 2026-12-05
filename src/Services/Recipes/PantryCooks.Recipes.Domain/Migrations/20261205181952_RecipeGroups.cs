using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PantryCooks.Recipes.Domain.Migrations
{
    /// <summary>
    /// The groups a recipe's ingredients and its method are divided into (RC-03, RP.1.3), and one unnamed group of
    /// each kind for every recipe that already exists — because from here on every recipe has at least one of each,
    /// so RP.1.4's steps and RP.1.8's ingredient lines always have exactly one group to belong to.
    /// </summary>
    public partial class RecipeGroups : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "RecipeIngredientGroups",
                schema: "recipes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RecipeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Position = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RecipeIngredientGroups", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RecipeIngredientGroups_Recipes_RecipeId",
                        column: x => x.RecipeId,
                        principalSchema: "recipes",
                        principalTable: "Recipes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "RecipeStepGroups",
                schema: "recipes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RecipeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Position = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RecipeStepGroups", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RecipeStepGroups_Recipes_RecipeId",
                        column: x => x.RecipeId,
                        principalSchema: "recipes",
                        principalTable: "Recipes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_RecipeIngredientGroups_Recipe_Position",
                schema: "recipes",
                table: "RecipeIngredientGroups",
                columns: new[] { "RecipeId", "Position" });

            migrationBuilder.CreateIndex(
                name: "IX_RecipeStepGroups_Recipe_Position",
                schema: "recipes",
                table: "RecipeStepGroups",
                columns: new[] { "RecipeId", "Position" });

            // One unnamed group of each kind per recipe that predates this migration. Unnamed, so no page draws a
            // heading it was never given; position 1, because it is the only one.
            //
            // NEWID() rather than the v7 ids the application writes (Identity's ExternalAccountId backfill is the
            // precedent): a one-off backfill of the rows that exist on the day of the deployment does not change
            // what insert locality these tables see afterwards, and there is no way to make a v7 id in T-SQL.
            foreach (var table in new[] { "RecipeIngredientGroups", "RecipeStepGroups" })
            {
                migrationBuilder.Sql(
                    $"EXEC(N'INSERT INTO [recipes].[{table}] ([Id], [RecipeId], [Name], [Position], [CreatedAt]) "
                    + "SELECT NEWID(), [Id], NULL, 1, TODATETIMEOFFSET(SYSUTCDATETIME(), 0) FROM [recipes].[Recipes]');");
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "RecipeIngredientGroups",
                schema: "recipes");

            migrationBuilder.DropTable(
                name: "RecipeStepGroups",
                schema: "recipes");
        }
    }
}
