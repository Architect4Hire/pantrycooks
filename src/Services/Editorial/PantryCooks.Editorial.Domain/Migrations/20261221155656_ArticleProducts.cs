using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PantryCooks.Editorial.Domain.Migrations
{
    /// <inheritdoc />
    public partial class ArticleProducts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "AffiliateLinkId",
                schema: "editorial",
                table: "ArticleBlocks",
                type: "uniqueidentifier",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AffiliateLinkId",
                schema: "editorial",
                table: "ArticleBlocks");
        }
    }
}
