using System;
using Microsoft.EntityFrameworkCore.Migrations;
using PantryCooks.BuildingBlocks.Persistence.Audit;

#nullable disable

namespace PantryCooks.Recipes.Domain.Migrations
{
    /// <inheritdoc />
    public partial class AdminAuditLog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AdminAuditEntries",
                schema: "recipes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Action = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    Service = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Subject = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    SubjectId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    SubjectKey = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    ActorAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ActorRole = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    FromState = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: true),
                    ToState = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: true),
                    CorrelationId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AdminAuditEntries", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AdminAuditEntries_Action_At",
                schema: "recipes",
                table: "AdminAuditEntries",
                columns: new[] { "Action", "At" });

            migrationBuilder.CreateIndex(
                name: "IX_AdminAuditEntries_Actor",
                schema: "recipes",
                table: "AdminAuditEntries",
                column: "ActorAccountId",
                filter: "[ActorAccountId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_AdminAuditEntries_At",
                schema: "recipes",
                table: "AdminAuditEntries",
                column: "At");

            migrationBuilder.CreateIndex(
                name: "IX_AdminAuditEntries_Subject_At",
                schema: "recipes",
                table: "AdminAuditEntries",
                columns: new[] { "SubjectId", "At" },
                filter: "[SubjectId] IS NOT NULL");

            // The log is append-only at the database, not only in the code above it (RP.3.1, AD-09): the trigger
            // refuses every delete, and every update but the one an account's deletion needs — clearing the actor.
            migrationBuilder.Sql(AdminAuditAppendOnly.CreateSqlServer("recipes"));

            // RP.1.9's interim record becomes the log's rows (PC-152): the same ids — each already a version-7 GUID
            // made from its instant — under the catalogue's names for the two actions, so nothing a moderator did is
            // lost and the recipe's own audit route answers exactly what it answered before.
            migrationBuilder.Sql(
                """
                INSERT INTO [recipes].[AdminAuditEntries]
                    ([Id], [Action], [Service], [Subject], [SubjectId], [SubjectKey], [ActorAccountId], [ActorRole],
                     [Reason], [FromState], [ToState], [CorrelationId], [At])
                SELECT
                    [Id],
                    CASE WHEN [ToState] IS NULL THEN N'recipes.tag.override-cleared' ELSE N'recipes.tag.override-set' END,
                    N'recipes',
                    N'tag',
                    [RecipeId],
                    [Tag],
                    [ActorAccountId],
                    N'Moderator',
                    [Reason],
                    [FromState],
                    [ToState],
                    N'rp-3-1-migration',
                    [At]
                FROM [recipes].[RecipeTagAuditEntries];
                """);

            migrationBuilder.DropTable(
                name: "RecipeTagAuditEntries",
                schema: "recipes");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(AdminAuditAppendOnly.DropSqlServer("recipes"));

            migrationBuilder.DropTable(
                name: "AdminAuditEntries",
                schema: "recipes");

            migrationBuilder.CreateTable(
                name: "RecipeTagAuditEntries",
                schema: "recipes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Action = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    ActorAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    FromState = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    RecipeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Tag = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    ToState = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RecipeTagAuditEntries", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_RecipeTagAuditEntries_Actor",
                schema: "recipes",
                table: "RecipeTagAuditEntries",
                column: "ActorAccountId",
                filter: "[ActorAccountId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_RecipeTagAuditEntries_Recipe",
                schema: "recipes",
                table: "RecipeTagAuditEntries",
                columns: new[] { "RecipeId", "At" });
        }
    }
}
