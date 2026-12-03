using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PantryCooks.Identity.Domain.Migrations
{
    /// <inheritdoc />
    public partial class AnalyticsEvents : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "AnalyticsConsentGranted",
                schema: "identity",
                table: "Accounts",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "AnalyticsConsentVersion",
                schema: "identity",
                table: "Accounts",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "AnalyticsEvents",
                schema: "identity",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EventName = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false),
                    Service = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    AccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    SpanId = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    OccurredAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Fields = table.Column<string>(type: "nvarchar(1024)", maxLength: 1024, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AnalyticsEvents", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AnalyticsEvents_AccountId",
                schema: "identity",
                table: "AnalyticsEvents",
                column: "AccountId");

            migrationBuilder.CreateIndex(
                name: "IX_AnalyticsEvents_EventName_OccurredAt",
                schema: "identity",
                table: "AnalyticsEvents",
                columns: new[] { "EventName", "OccurredAt" });

            migrationBuilder.CreateIndex(
                name: "IX_AnalyticsEvents_OccurredAt",
                schema: "identity",
                table: "AnalyticsEvents",
                column: "OccurredAt");

            // The account's current answer to the analytics purpose, copied from the record it already made
            // (RP.0.11, PC-74): without this, an account that said yes under RP.0.8 would read as denied here while
            // its own record says yes. The latest row per account wins, as every read of the record does. Written
            // with fully qualified names and no aliases, so SchemaOwnershipTests can see that it names nothing
            // outside this service's schema.
            migrationBuilder.Sql("""
                UPDATE [identity].[Accounts]
                SET [AnalyticsConsentVersion] = (
                        SELECT TOP (1) [identity].[ConsentRecords].[Version]
                        FROM [identity].[ConsentRecords]
                        WHERE [identity].[ConsentRecords].[AccountId] = [identity].[Accounts].[Id]
                          AND [identity].[ConsentRecords].[Purpose] = 'analytics'
                        ORDER BY [identity].[ConsentRecords].[Id] DESC),
                    [AnalyticsConsentGranted] = COALESCE((
                        SELECT TOP (1) [identity].[ConsentRecords].[Granted]
                        FROM [identity].[ConsentRecords]
                        WHERE [identity].[ConsentRecords].[AccountId] = [identity].[Accounts].[Id]
                          AND [identity].[ConsentRecords].[Purpose] = 'analytics'
                        ORDER BY [identity].[ConsentRecords].[Id] DESC), CAST(0 AS bit))
                WHERE EXISTS (
                    SELECT 1
                    FROM [identity].[ConsentRecords]
                    WHERE [identity].[ConsentRecords].[AccountId] = [identity].[Accounts].[Id]
                      AND [identity].[ConsentRecords].[Purpose] = 'analytics')
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AnalyticsEvents",
                schema: "identity");

            migrationBuilder.DropColumn(
                name: "AnalyticsConsentGranted",
                schema: "identity",
                table: "Accounts");

            migrationBuilder.DropColumn(
                name: "AnalyticsConsentVersion",
                schema: "identity",
                table: "Accounts");
        }
    }
}
