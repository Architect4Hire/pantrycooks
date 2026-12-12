using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PantryCooks.Recipes.Domain.Migrations
{
    /// <inheritdoc />
    public partial class RecipeBox : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "RecipeBoxFolders",
                schema: "recipes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    NormalizedName = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RecipeBoxFolders", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "RecipeBoxSaves",
                schema: "recipes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RecipeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FolderId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RecipeTitle = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Note = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    SavedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RecipeBoxSaves", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RecipeBoxSaves_RecipeBoxFolders_FolderId",
                        column: x => x.FolderId,
                        principalSchema: "recipes",
                        principalTable: "RecipeBoxFolders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "UX_RecipeBoxFolders_Account_Name",
                schema: "recipes",
                table: "RecipeBoxFolders",
                columns: new[] { "AccountId", "NormalizedName" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RecipeBoxSaves_Account_Folder_SavedAt",
                schema: "recipes",
                table: "RecipeBoxSaves",
                columns: new[] { "AccountId", "FolderId", "SavedAt", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_RecipeBoxSaves_Account_SavedAt",
                schema: "recipes",
                table: "RecipeBoxSaves",
                columns: new[] { "AccountId", "SavedAt", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_RecipeBoxSaves_FolderId",
                schema: "recipes",
                table: "RecipeBoxSaves",
                column: "FolderId");

            migrationBuilder.CreateIndex(
                name: "UX_RecipeBoxSaves_Account_Recipe",
                schema: "recipes",
                table: "RecipeBoxSaves",
                columns: new[] { "AccountId", "RecipeId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "RecipeBoxSaves",
                schema: "recipes");

            migrationBuilder.DropTable(
                name: "RecipeBoxFolders",
                schema: "recipes");
        }
    }
}
