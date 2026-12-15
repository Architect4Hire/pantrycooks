using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PantryCooks.Community.Domain.Migrations
{
    /// <inheritdoc />
    public partial class ModerationScores : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "DuplicateOfItemId",
                schema: "community",
                table: "ModerationItems",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "NormalizedTitle",
                schema: "community",
                table: "ModerationItems",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateTable(
                name: "ModerationScores",
                schema: "community",
                columns: table => new
                {
                    ItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    State = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    TaskId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RequestedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Spam = table.Column<int>(type: "int", nullable: true),
                    Toxicity = table.Column<int>(type: "int", nullable: true),
                    RiskScore = table.Column<int>(type: "int", nullable: true),
                    Note = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    FailureReason = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: true),
                    ModelName = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    PromptTemplateId = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    PromptTemplateVersion = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: true),
                    ScoredAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Version = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ModerationScores", x => x.ItemId);
                    table.ForeignKey(
                        name: "FK_ModerationScores_ModerationItems_ItemId",
                        column: x => x.ItemId,
                        principalSchema: "community",
                        principalTable: "ModerationItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ModerationScoreFlags",
                schema: "community",
                columns: table => new
                {
                    ItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Flag = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ModerationScoreFlags", x => new { x.ItemId, x.Flag });
                    table.ForeignKey(
                        name: "FK_ModerationScoreFlags_ModerationScores_ItemId",
                        column: x => x.ItemId,
                        principalSchema: "community",
                        principalTable: "ModerationScores",
                        principalColumn: "ItemId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ModerationItems_NormalizedTitle",
                schema: "community",
                table: "ModerationItems",
                column: "NormalizedTitle");

            migrationBuilder.CreateIndex(
                name: "IX_ModerationScores_Risk",
                schema: "community",
                table: "ModerationScores",
                column: "RiskScore");

            migrationBuilder.CreateIndex(
                name: "IX_ModerationScores_Task",
                schema: "community",
                table: "ModerationScores",
                column: "TaskId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ModerationScoreFlags",
                schema: "community");

            migrationBuilder.DropTable(
                name: "ModerationScores",
                schema: "community");

            migrationBuilder.DropIndex(
                name: "IX_ModerationItems_NormalizedTitle",
                schema: "community",
                table: "ModerationItems");

            migrationBuilder.DropColumn(
                name: "DuplicateOfItemId",
                schema: "community",
                table: "ModerationItems");

            migrationBuilder.DropColumn(
                name: "NormalizedTitle",
                schema: "community",
                table: "ModerationItems");
        }
    }
}
