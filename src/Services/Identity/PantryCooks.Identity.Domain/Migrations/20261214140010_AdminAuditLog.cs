using System;
using Microsoft.EntityFrameworkCore.Migrations;
using PantryCooks.BuildingBlocks.Persistence.Audit;

#nullable disable

namespace PantryCooks.Identity.Domain.Migrations
{
    /// <inheritdoc />
    public partial class AdminAuditLog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AdminAuditEntries",
                schema: "identity",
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
                schema: "identity",
                table: "AdminAuditEntries",
                columns: new[] { "Action", "At" });

            migrationBuilder.CreateIndex(
                name: "IX_AdminAuditEntries_Actor",
                schema: "identity",
                table: "AdminAuditEntries",
                column: "ActorAccountId",
                filter: "[ActorAccountId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_AdminAuditEntries_At",
                schema: "identity",
                table: "AdminAuditEntries",
                column: "At");

            migrationBuilder.CreateIndex(
                name: "IX_AdminAuditEntries_Subject_At",
                schema: "identity",
                table: "AdminAuditEntries",
                columns: new[] { "SubjectId", "At" },
                filter: "[SubjectId] IS NOT NULL");

            // The log is append-only at the database, not only in the code above it (RP.3.1, AD-09): the trigger
            // refuses every delete, and every update but the one an account's deletion needs — clearing the actor.
            migrationBuilder.Sql(AdminAuditAppendOnly.CreateSqlServer("identity"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(AdminAuditAppendOnly.DropSqlServer("identity"));

            migrationBuilder.DropTable(
                name: "AdminAuditEntries",
                schema: "identity");
        }
    }
}
