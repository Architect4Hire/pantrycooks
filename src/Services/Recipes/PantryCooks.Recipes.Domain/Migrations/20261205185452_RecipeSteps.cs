using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PantryCooks.Recipes.Domain.Migrations
{
    /// <summary>
    /// A recipe's ordered steps with their photographs, their timers and the ingredient lines they use (RC-04,
    /// RP.1.4), and the ingredient line row those references name (RC-02's row, PC-115).
    /// </summary>
    /// <remarks>
    /// Nothing is backfilled. Unlike a group, of which every recipe has at least one (PC-109), a line and a step
    /// are zero-or-more: a recipe that exists today has no method entered yet and its three tables start empty.
    /// <para>
    /// Only one foreign key into <c>RecipeStepIngredientLines</c> cascades, the line's. The step's is
    /// <c>NO ACTION</c> on purpose: two cascading paths into one table are what SQL Server refuses, and the line's
    /// is the one the restriction needs — "a reference to a removed ingredient line is never left dangling" is then
    /// the database's own guarantee (PC-118). EF removes a deleted step's references itself.
    /// </para>
    /// </remarks>
    public partial class RecipeSteps : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "RecipeIngredientLines",
                schema: "recipes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RecipeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    IngredientGroupId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Position = table.Column<int>(type: "int", nullable: false),
                    Text = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RecipeIngredientLines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RecipeIngredientLines_RecipeIngredientGroups_IngredientGroupId",
                        column: x => x.IngredientGroupId,
                        principalSchema: "recipes",
                        principalTable: "RecipeIngredientGroups",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "RecipeSteps",
                schema: "recipes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RecipeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StepGroupId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Position = table.Column<int>(type: "int", nullable: false),
                    Text = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false),
                    PictureAssetId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    TimerSeconds = table.Column<int>(type: "int", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RecipeSteps", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RecipeSteps_RecipeStepGroups_StepGroupId",
                        column: x => x.StepGroupId,
                        principalSchema: "recipes",
                        principalTable: "RecipeStepGroups",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "RecipeStepIngredientLines",
                schema: "recipes",
                columns: table => new
                {
                    StepId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    IngredientLineId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Position = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RecipeStepIngredientLines", x => new { x.StepId, x.IngredientLineId });
                    table.ForeignKey(
                        name: "FK_RecipeStepIngredientLines_RecipeIngredientLines_IngredientLineId",
                        column: x => x.IngredientLineId,
                        principalSchema: "recipes",
                        principalTable: "RecipeIngredientLines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_RecipeStepIngredientLines_RecipeSteps_StepId",
                        column: x => x.StepId,
                        principalSchema: "recipes",
                        principalTable: "RecipeSteps",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_RecipeIngredientLines_Group_Position",
                schema: "recipes",
                table: "RecipeIngredientLines",
                columns: new[] { "IngredientGroupId", "Position" });

            migrationBuilder.CreateIndex(
                name: "IX_RecipeIngredientLines_Recipe",
                schema: "recipes",
                table: "RecipeIngredientLines",
                column: "RecipeId");

            migrationBuilder.CreateIndex(
                name: "IX_RecipeStepIngredientLines_Line",
                schema: "recipes",
                table: "RecipeStepIngredientLines",
                column: "IngredientLineId");

            migrationBuilder.CreateIndex(
                name: "IX_RecipeSteps_Group_Position",
                schema: "recipes",
                table: "RecipeSteps",
                columns: new[] { "StepGroupId", "Position" });

            migrationBuilder.CreateIndex(
                name: "IX_RecipeSteps_Picture",
                schema: "recipes",
                table: "RecipeSteps",
                column: "PictureAssetId",
                filter: "[PictureAssetId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_RecipeSteps_Recipe",
                schema: "recipes",
                table: "RecipeSteps",
                column: "RecipeId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "RecipeStepIngredientLines",
                schema: "recipes");

            migrationBuilder.DropTable(
                name: "RecipeIngredientLines",
                schema: "recipes");

            migrationBuilder.DropTable(
                name: "RecipeSteps",
                schema: "recipes");
        }
    }
}
