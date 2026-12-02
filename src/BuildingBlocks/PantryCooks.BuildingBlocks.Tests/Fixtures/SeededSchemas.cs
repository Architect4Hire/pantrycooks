using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using PantryCooks.BuildingBlocks.Persistence;

namespace PantryCooks.BuildingBlocks.Tests.Fixtures;

/// <summary>
/// Two services of the tests' own, each with one hand-written migration, for the half of <c>SchemaOwnership</c> that
/// reads migration scripts: one seeds reference rows as <c>HasData</c> would, which reads SQL Server's catalog;
/// the other reads the catalog for no such reason.
/// </summary>
public sealed class SeededDbContext(DbContextOptions<SeededDbContext> options) : ServiceDbContext(options)
{
    public override string Schema => "seeded";

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<Kind>(kind =>
        {
            kind.ToTable("Kinds");
            kind.HasKey(row => row.Id);
        });
    }
}

public sealed class CatalogReadingDbContext(DbContextOptions<CatalogReadingDbContext> options) : ServiceDbContext(options)
{
    public override string Schema => "catalogreading";
}

public class Kind
{
    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;
}

/// <summary>Creates a table and seeds it: EF Core's insert reads <c>[sys].[identity_columns]</c> first.</summary>
[DbContext(typeof(SeededDbContext))]
[Migration("20260101000000_Seed")]
public sealed class SeedMigration : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema("seeded");
        migrationBuilder.CreateTable(
            name: "Kinds",
            schema: "seeded",
            columns: table => new
            {
                Id = table.Column<Guid>(nullable: false),
                Name = table.Column<string>(nullable: false),
            },
            constraints: table => table.PrimaryKey("PK_Kinds", row => row.Id));
        migrationBuilder.InsertData(
            table: "Kinds",
            schema: "seeded",
            columns: ["Id", "Name"],
            columnTypes: ["uniqueidentifier", "nvarchar(max)"],
            values: new object[] { new Guid("0193a6c0-0000-7000-8000-0000000000aa"), "Seeded" });
    }
}

/// <summary>Reads another catalog object outright, which no service has a reason to.</summary>
[DbContext(typeof(CatalogReadingDbContext))]
[Migration("20260101000000_ReadCatalog")]
public sealed class ReadCatalogMigration : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("SELECT [name] FROM [sys].[tables];");
}
