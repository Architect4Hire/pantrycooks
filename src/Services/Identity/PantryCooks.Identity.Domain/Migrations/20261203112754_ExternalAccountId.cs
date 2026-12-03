using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PantryCooks.Identity.Domain.Migrations
{
    /// <inheritdoc />
    public partial class ExternalAccountId : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Accounts made before PC-40 each need their own random id before the column can be required and unique;
            // EF's generated default (one empty Guid for every row) would fail the unique index on the second account.
            // NEWID() is random, as Guid.NewGuid() is for a new registration (version 4 in every value checked on SQL
            // Server 2025; PC-40). The UPDATE runs through EXEC so a script run as one batch compiles it after the column
            // exists.
            migrationBuilder.AddColumn<Guid>(
                name: "ExternalAccountId",
                schema: "identity",
                table: "Accounts",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.Sql(
                "EXEC(N'UPDATE [identity].[Accounts] SET [ExternalAccountId] = NEWID() WHERE [ExternalAccountId] IS NULL');");

            // Raw SQL rather than AlterColumn, whose SQL Server script first looks for a default constraint to drop in
            // [sys].[default_constraints], a schema SchemaOwnershipTests refuses. The column was added without a
            // default, so there is none to drop.
            migrationBuilder.Sql(
                "ALTER TABLE [identity].[Accounts] ALTER COLUMN [ExternalAccountId] uniqueidentifier NOT NULL;");

            migrationBuilder.CreateIndex(
                name: "ExternalAccountIdIndex",
                schema: "identity",
                table: "Accounts",
                column: "ExternalAccountId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ExternalAccountIdIndex",
                schema: "identity",
                table: "Accounts");

            migrationBuilder.DropColumn(
                name: "ExternalAccountId",
                schema: "identity",
                table: "Accounts");
        }
    }
}
