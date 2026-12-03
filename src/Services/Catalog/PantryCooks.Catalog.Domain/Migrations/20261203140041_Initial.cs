using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace PantryCooks.Catalog.Domain.Migrations
{
    /// <inheritdoc />
    public partial class Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "catalog");

            migrationBuilder.CreateTable(
                name: "Aisles",
                schema: "catalog",
                columns: table => new
                {
                    Key = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Position = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Aisles", x => x.Key);
                });

            migrationBuilder.CreateTable(
                name: "Allergens",
                schema: "catalog",
                columns: table => new
                {
                    Key = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Position = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Allergens", x => x.Key);
                });

            migrationBuilder.CreateTable(
                name: "Diets",
                schema: "catalog",
                columns: table => new
                {
                    Key = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Position = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Diets", x => x.Key);
                });

            migrationBuilder.CreateTable(
                name: "IdempotencyRecords",
                schema: "catalog",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AccountId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    HouseholdId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Operation = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Key = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: false),
                    FingerprintHash = table.Column<byte[]>(type: "binary(32)", fixedLength: true, maxLength: 32, nullable: false),
                    ResultJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IdempotencyRecords", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "InboxMessages",
                schema: "catalog",
                columns: table => new
                {
                    MessageId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Handler = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    EventType = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Source = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    HandledAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InboxMessages", x => new { x.MessageId, x.Handler });
                });

            migrationBuilder.CreateTable(
                name: "MeasurementUnits",
                schema: "catalog",
                columns: table => new
                {
                    Key = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Dimension = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    BaseAmount = table.Column<decimal>(type: "decimal(18,9)", precision: 18, scale: 9, nullable: true),
                    System = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Position = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MeasurementUnits", x => x.Key);
                });

            migrationBuilder.CreateTable(
                name: "NutritionSources",
                schema: "catalog",
                columns: table => new
                {
                    Key = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Position = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NutritionSources", x => x.Key);
                });

            migrationBuilder.CreateTable(
                name: "OutboxMessages",
                schema: "catalog",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EventType = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Destination = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Body = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    CorrelationId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    CausationId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    HouseholdId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    AccountId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    SessionId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    TraceParent = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    OccurredAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Status = table.Column<byte>(type: "tinyint", nullable: false),
                    Attempts = table.Column<int>(type: "int", nullable: false),
                    AvailableAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    LeasedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    LeaseExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    SentAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    LastError = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OutboxMessages", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "StarterImports",
                schema: "catalog",
                columns: table => new
                {
                    Version = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    AppliedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Added = table.Column<int>(type: "int", nullable: false),
                    Skipped = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StarterImports", x => x.Version);
                });

            migrationBuilder.CreateTable(
                name: "Ingredients",
                schema: "catalog",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Key = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    MergedIntoId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    AisleKey = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: true),
                    Version = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Ingredients", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Ingredients_Aisles_AisleKey",
                        column: x => x.AisleKey,
                        principalSchema: "catalog",
                        principalTable: "Aisles",
                        principalColumn: "Key",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Ingredients_Ingredients_MergedIntoId",
                        column: x => x.MergedIntoId,
                        principalSchema: "catalog",
                        principalTable: "Ingredients",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "IngredientAllergens",
                schema: "catalog",
                columns: table => new
                {
                    IngredientId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AllergenKey = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Source = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Citation = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IngredientAllergens", x => new { x.IngredientId, x.AllergenKey });
                    table.ForeignKey(
                        name: "FK_IngredientAllergens_Allergens_AllergenKey",
                        column: x => x.AllergenKey,
                        principalSchema: "catalog",
                        principalTable: "Allergens",
                        principalColumn: "Key",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_IngredientAllergens_Ingredients_IngredientId",
                        column: x => x.IngredientId,
                        principalSchema: "catalog",
                        principalTable: "Ingredients",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "IngredientDensities",
                schema: "catalog",
                columns: table => new
                {
                    IngredientId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Grams = table.Column<decimal>(type: "decimal(12,4)", precision: 12, scale: 4, nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(12,4)", precision: 12, scale: 4, nullable: false),
                    UnitKey = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    GramsPerMillilitre = table.Column<decimal>(type: "decimal(12,6)", precision: 12, scale: 6, nullable: false),
                    Citation = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IngredientDensities", x => x.IngredientId);
                    table.ForeignKey(
                        name: "FK_IngredientDensities_Ingredients_IngredientId",
                        column: x => x.IngredientId,
                        principalSchema: "catalog",
                        principalTable: "Ingredients",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_IngredientDensities_MeasurementUnits_UnitKey",
                        column: x => x.UnitKey,
                        principalSchema: "catalog",
                        principalTable: "MeasurementUnits",
                        principalColumn: "Key",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "IngredientLookupKeys",
                schema: "catalog",
                columns: table => new
                {
                    Locale = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Normalized = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    IngredientId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Text = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IngredientLookupKeys", x => new { x.Locale, x.Normalized });
                    table.ForeignKey(
                        name: "FK_IngredientLookupKeys_Ingredients_IngredientId",
                        column: x => x.IngredientId,
                        principalSchema: "catalog",
                        principalTable: "Ingredients",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "IngredientNames",
                schema: "catalog",
                columns: table => new
                {
                    IngredientId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Locale = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Singular = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    Plural = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IngredientNames", x => new { x.IngredientId, x.Locale });
                    table.ForeignKey(
                        name: "FK_IngredientNames_Ingredients_IngredientId",
                        column: x => x.IngredientId,
                        principalSchema: "catalog",
                        principalTable: "Ingredients",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "IngredientNutritionReferences",
                schema: "catalog",
                columns: table => new
                {
                    IngredientId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Source = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    ExternalId = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IngredientNutritionReferences", x => new { x.IngredientId, x.Source });
                    table.ForeignKey(
                        name: "FK_IngredientNutritionReferences_Ingredients_IngredientId",
                        column: x => x.IngredientId,
                        principalSchema: "catalog",
                        principalTable: "Ingredients",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_IngredientNutritionReferences_NutritionSources_Source",
                        column: x => x.Source,
                        principalSchema: "catalog",
                        principalTable: "NutritionSources",
                        principalColumn: "Key",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "IngredientSynonyms",
                schema: "catalog",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    IngredientId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Locale = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Singular = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    Plural = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: true),
                    Position = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IngredientSynonyms", x => x.Id);
                    table.ForeignKey(
                        name: "FK_IngredientSynonyms_Ingredients_IngredientId",
                        column: x => x.IngredientId,
                        principalSchema: "catalog",
                        principalTable: "Ingredients",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                schema: "catalog",
                table: "Aisles",
                columns: new[] { "Key", "Position" },
                values: new object[,]
                {
                    { "bakery", 3 },
                    { "baking", 4 },
                    { "beverages", 11 },
                    { "canned-jarred", 7 },
                    { "dairy-eggs", 2 },
                    { "frozen", 10 },
                    { "meat-seafood", 1 },
                    { "nuts-seeds-dried-fruit", 9 },
                    { "oils-condiments", 6 },
                    { "other", 12 },
                    { "pasta-grains", 8 },
                    { "produce", 0 },
                    { "spices", 5 }
                });

            migrationBuilder.InsertData(
                schema: "catalog",
                table: "Allergens",
                columns: new[] { "Key", "Position" },
                values: new object[,]
                {
                    { "crustacean-shellfish", 3 },
                    { "eggs", 1 },
                    { "fish", 2 },
                    { "milk", 0 },
                    { "peanuts", 5 },
                    { "sesame", 8 },
                    { "soybeans", 7 },
                    { "tree-nuts", 4 },
                    { "wheat", 6 }
                });

            migrationBuilder.InsertData(
                schema: "catalog",
                table: "Diets",
                columns: new[] { "Key", "Position" },
                values: new object[,]
                {
                    { "dairy-free", 4 },
                    { "gluten-free", 3 },
                    { "keto", 6 },
                    { "low-carb", 5 },
                    { "paleo", 7 },
                    { "pescatarian", 2 },
                    { "vegan", 1 },
                    { "vegetarian", 0 }
                });

            migrationBuilder.InsertData(
                schema: "catalog",
                table: "MeasurementUnits",
                columns: new[] { "Key", "BaseAmount", "Dimension", "Position", "System" },
                values: new object[,]
                {
                    { "cup", 236.5882365m, "volume", 9, "us" },
                    { "each", null, "count", 13, "any" },
                    { "fl-oz", 29.5735295625m, "volume", 8, "us" },
                    { "g", 1m, "mass", 0, "metric" },
                    { "gallon", 3785.411784m, "volume", 12, "us" },
                    { "kg", 1000m, "mass", 1, "metric" },
                    { "l", 1000m, "volume", 5, "metric" },
                    { "lb", 453.59237m, "mass", 3, "us" },
                    { "ml", 1m, "volume", 4, "metric" },
                    { "oz", 28.349523125m, "mass", 2, "us" },
                    { "pint", 473.176473m, "volume", 10, "us" },
                    { "quart", 946.352946m, "volume", 11, "us" },
                    { "tbsp", 14.78676478125m, "volume", 7, "us" },
                    { "tsp", 4.92892159375m, "volume", 6, "us" }
                });

            migrationBuilder.InsertData(
                schema: "catalog",
                table: "NutritionSources",
                columns: new[] { "Key", "Position" },
                values: new object[] { "usda-fdc", 0 });

            migrationBuilder.CreateIndex(
                name: "IX_IdempotencyRecords_ExpiresAt",
                schema: "catalog",
                table: "IdempotencyRecords",
                column: "ExpiresAt");

            migrationBuilder.CreateIndex(
                name: "UX_IdempotencyRecords_Scope",
                schema: "catalog",
                table: "IdempotencyRecords",
                columns: new[] { "AccountId", "HouseholdId", "Operation", "Key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_InboxMessages_HandledAt",
                schema: "catalog",
                table: "InboxMessages",
                column: "HandledAt");

            migrationBuilder.CreateIndex(
                name: "IX_IngredientAllergens_AllergenKey",
                schema: "catalog",
                table: "IngredientAllergens",
                column: "AllergenKey");

            migrationBuilder.CreateIndex(
                name: "IX_IngredientDensities_UnitKey",
                schema: "catalog",
                table: "IngredientDensities",
                column: "UnitKey");

            migrationBuilder.CreateIndex(
                name: "IX_IngredientLookupKeys_IngredientId",
                schema: "catalog",
                table: "IngredientLookupKeys",
                column: "IngredientId");

            migrationBuilder.CreateIndex(
                name: "IX_IngredientNutritionReferences_Source",
                schema: "catalog",
                table: "IngredientNutritionReferences",
                column: "Source");

            migrationBuilder.CreateIndex(
                name: "IX_Ingredients_AisleKey",
                schema: "catalog",
                table: "Ingredients",
                column: "AisleKey");

            migrationBuilder.CreateIndex(
                name: "IX_Ingredients_Key",
                schema: "catalog",
                table: "Ingredients",
                column: "Key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Ingredients_MergedIntoId",
                schema: "catalog",
                table: "Ingredients",
                column: "MergedIntoId");

            migrationBuilder.CreateIndex(
                name: "IX_Ingredients_Status",
                schema: "catalog",
                table: "Ingredients",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_IngredientSynonyms_IngredientId_Locale_Position",
                schema: "catalog",
                table: "IngredientSynonyms",
                columns: new[] { "IngredientId", "Locale", "Position" });

            migrationBuilder.CreateIndex(
                name: "IX_OutboxMessages_Status_AvailableAt",
                schema: "catalog",
                table: "OutboxMessages",
                columns: new[] { "Status", "AvailableAt" });

            migrationBuilder.CreateIndex(
                name: "IX_OutboxMessages_Status_LeaseExpiresAt",
                schema: "catalog",
                table: "OutboxMessages",
                columns: new[] { "Status", "LeaseExpiresAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Diets",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "IdempotencyRecords",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "InboxMessages",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "IngredientAllergens",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "IngredientDensities",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "IngredientLookupKeys",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "IngredientNames",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "IngredientNutritionReferences",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "IngredientSynonyms",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "OutboxMessages",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "StarterImports",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "Allergens",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "MeasurementUnits",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "NutritionSources",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "Ingredients",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "Aisles",
                schema: "catalog");
        }
    }
}
