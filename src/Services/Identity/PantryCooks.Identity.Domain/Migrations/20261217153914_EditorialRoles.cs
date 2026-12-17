using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace PantryCooks.Identity.Domain.Migrations
{
    /// <summary>
    /// The editorial desk's two new platform roles (AD-01, RP.4.1): <c>Writer</c> and <c>Publisher</c>, seeded beside
    /// the four that shipped with the Initial migration. Fixed ids and stamps, as those four have, so seed data
    /// compared by value is not rewritten on every migration.
    /// </summary>
    /// <remarks>
    /// Identity owns platform-role assignment (<c>.claude/rules/auth.md</c>), so Editorial reads these names off the
    /// gateway's user token and assigns nothing. None of the four desk roles implies another: a writer cannot approve
    /// their own piece, an editor cannot publish one, and a publisher cannot write one.
    /// </remarks>
    public partial class EditorialRoles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                schema: "identity",
                table: "Roles",
                columns: new[] { "Id", "ConcurrencyStamp", "Name", "NormalizedName" },
                values: new object[,]
                {
                    { new Guid("0193a6c0-0000-7000-8000-000000000005"), "0193a6c0000070008000000000000005", "Writer", "WRITER" },
                    { new Guid("0193a6c0-0000-7000-8000-000000000006"), "0193a6c0000070008000000000000006", "Publisher", "PUBLISHER" }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                schema: "identity",
                table: "Roles",
                keyColumn: "Id",
                keyValue: new Guid("0193a6c0-0000-7000-8000-000000000005"));

            migrationBuilder.DeleteData(
                schema: "identity",
                table: "Roles",
                keyColumn: "Id",
                keyValue: new Guid("0193a6c0-0000-7000-8000-000000000006"));
        }
    }
}
