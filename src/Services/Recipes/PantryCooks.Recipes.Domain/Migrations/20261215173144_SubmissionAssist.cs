using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PantryCooks.Recipes.Domain.Migrations
{
    /// <inheritdoc />
    public partial class SubmissionAssist : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "RecipeAiProposals",
                schema: "recipes",
                columns: table => new
                {
                    RecipeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    State = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    TaskId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RequestedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    RecipeVersionRead = table.Column<int>(type: "int", nullable: true),
                    ModelName = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    PromptTemplateId = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    PromptTemplateVersion = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    AnsweredAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    DecidedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    FailureReason = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    Version = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RecipeAiProposals", x => new { x.RecipeId, x.Kind });
                    table.ForeignKey(
                        name: "FK_RecipeAiProposals_Recipes_RecipeId",
                        column: x => x.RecipeId,
                        principalSchema: "recipes",
                        principalTable: "Recipes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "RecipeAiRequests",
                schema: "recipes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RecipeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    AccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RecipeAiRequests", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "RecipeAiLineProposals",
                schema: "recipes",
                columns: table => new
                {
                    RecipeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    IngredientLineId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    IngredientId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    IngredientKey = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    TextFingerprint = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RecipeAiLineProposals", x => new { x.RecipeId, x.Kind, x.IngredientLineId });
                    table.ForeignKey(
                        name: "FK_RecipeAiLineProposals_RecipeAiProposals_RecipeId_Kind",
                        columns: x => new { x.RecipeId, x.Kind },
                        principalSchema: "recipes",
                        principalTable: "RecipeAiProposals",
                        principalColumns: new[] { "RecipeId", "Kind" });
                    table.ForeignKey(
                        name: "FK_RecipeAiLineProposals_RecipeIngredientLines_IngredientLineId",
                        column: x => x.IngredientLineId,
                        principalSchema: "recipes",
                        principalTable: "RecipeIngredientLines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "RecipeAiNutritionLines",
                schema: "recipes",
                columns: table => new
                {
                    RecipeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    IngredientLineId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Known = table.Column<bool>(type: "bit", nullable: false),
                    Kcal = table.Column<int>(type: "int", nullable: false),
                    ProteinGrams = table.Column<int>(type: "int", nullable: false),
                    FatGrams = table.Column<int>(type: "int", nullable: false),
                    CarbohydrateGrams = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RecipeAiNutritionLines", x => new { x.RecipeId, x.Kind, x.IngredientLineId });
                    table.ForeignKey(
                        name: "FK_RecipeAiNutritionLines_RecipeAiProposals_RecipeId_Kind",
                        columns: x => new { x.RecipeId, x.Kind },
                        principalSchema: "recipes",
                        principalTable: "RecipeAiProposals",
                        principalColumns: new[] { "RecipeId", "Kind" });
                    table.ForeignKey(
                        name: "FK_RecipeAiNutritionLines_RecipeIngredientLines_IngredientLineId",
                        column: x => x.IngredientLineId,
                        principalSchema: "recipes",
                        principalTable: "RecipeIngredientLines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "RecipeAiTagProposals",
                schema: "recipes",
                columns: table => new
                {
                    RecipeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    TermId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Position = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RecipeAiTagProposals", x => new { x.RecipeId, x.Kind, x.TermId });
                    table.ForeignKey(
                        name: "FK_RecipeAiTagProposals_RecipeAiProposals_RecipeId_Kind",
                        columns: x => new { x.RecipeId, x.Kind },
                        principalSchema: "recipes",
                        principalTable: "RecipeAiProposals",
                        principalColumns: new[] { "RecipeId", "Kind" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_RecipeAiLineProposals_IngredientLineId",
                schema: "recipes",
                table: "RecipeAiLineProposals",
                column: "IngredientLineId");

            migrationBuilder.CreateIndex(
                name: "IX_RecipeAiNutritionLines_IngredientLineId",
                schema: "recipes",
                table: "RecipeAiNutritionLines",
                column: "IngredientLineId");

            migrationBuilder.CreateIndex(
                name: "IX_RecipeAiProposals_Task",
                schema: "recipes",
                table: "RecipeAiProposals",
                column: "TaskId");

            migrationBuilder.CreateIndex(
                name: "IX_RecipeAiRequests_AccountId_RequestedAt",
                schema: "recipes",
                table: "RecipeAiRequests",
                columns: new[] { "AccountId", "RequestedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "RecipeAiLineProposals",
                schema: "recipes");

            migrationBuilder.DropTable(
                name: "RecipeAiNutritionLines",
                schema: "recipes");

            migrationBuilder.DropTable(
                name: "RecipeAiRequests",
                schema: "recipes");

            migrationBuilder.DropTable(
                name: "RecipeAiTagProposals",
                schema: "recipes");

            migrationBuilder.DropTable(
                name: "RecipeAiProposals",
                schema: "recipes");
        }
    }
}
