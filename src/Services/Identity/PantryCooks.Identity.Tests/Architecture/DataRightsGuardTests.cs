using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.Identity.Domain;
using PantryCooks.Identity.Domain.Data;
using PantryCooks.Identity.Domain.Managers.DataRights;

namespace PantryCooks.Identity.Tests.Architecture;

/// <summary>
/// The guard RP.0.8's restriction asks for: "Deletion lists every table it touches, and a test fails when a new
/// account-owned table is missing from the list."
/// </summary>
/// <remarks>
/// <see cref="AccountDataMap"/> is read by three things — the erasure, every export manifest, and the answer the
/// privacy page shows before anything is deleted — so a table the map has not classified is a table one of them
/// is silently wrong about. Adding an account-owned table to this service is therefore a decision about erasure
/// and export, taken in the same change as the table.
/// </remarks>
public class AccountDataMapTests
{
    private static IReadOnlyList<string> ModelTables()
    {
        var builder = new DbContextOptionsBuilder<IdentityDbContext>();
        builder.UseServiceSqlServer(connectionString: null, IdentityDbContext.SchemaName);

        using var context = new IdentityDbContext(builder.Options);
        return [.. context.Model.GetEntityTypes()
            .Select(entity => entity.GetTableName())
            .Where(table => table is not null)
            .Select(table => table!)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)];
    }

    [Fact]
    public void Every_table_this_service_stores_is_classified()
    {
        var unclassified = ModelTables()
            .Except(AccountDataMap.Tables.Select(table => table.Table), StringComparer.Ordinal)
            .ToList();

        Assert.Empty(unclassified);
    }

    [Fact]
    public void The_map_classifies_no_table_this_service_does_not_store()
    {
        var stale = AccountDataMap.Tables
            .Select(table => table.Table)
            .Except(ModelTables(), StringComparer.Ordinal)
            .ToList();

        Assert.Empty(stale);
    }

    [Fact]
    public void No_table_is_classified_twice()
    {
        var repeated = AccountDataMap.Tables
            .GroupBy(table => table.Table, StringComparer.Ordinal)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key)
            .ToList();

        Assert.Empty(repeated);
    }

    [Fact]
    public void Only_the_accounts_table_is_kept_as_a_tombstone()
    {
        // One id must survive deletion — the account's Pantry family subject (PC-40) — and only that one.
        Assert.Equal<string[]>(
            ["Accounts"],
            [.. AccountDataMap.Tables
                .Where(table => table.Disposition == AccountDataDisposition.Tombstoned)
                .Select(table => table.Table)]);
    }

    [Fact]
    public void Every_table_an_export_carries_is_a_table_deletion_erases_or_clears()
    {
        // Anything a person can download about themselves is something they can also have erased: the right of
        // access and the right of erasure cover the same rows.
        var exportedButKept = AccountDataMap.Exported
            .Where(table => table.Disposition == AccountDataDisposition.NotAccountData)
            .Select(table => table.Table)
            .ToList();

        Assert.Empty(exportedButKept);
    }

    [Fact]
    public void The_erasure_handles_exactly_the_tables_the_map_marks_erased()
    {
        // The guard the map's own remarks promise: the erasure is keyed by table name, so a table classified as
        // erased that nothing deletes — or a delete for a table nobody classified — fails here rather than
        // leaving one account's rows behind after it asked to be forgotten.
        var builder = new DbContextOptionsBuilder<IdentityDbContext>();
        builder.UseServiceSqlServer(connectionString: null, IdentityDbContext.SchemaName);
        using var context = new IdentityDbContext(builder.Options);

        var erasure = new DataRightsRepository(context, NullLogger<DataRightsRepository>.Instance);

        Assert.Equal(
            [.. AccountDataMap.Tables
                .Where(table => table.Disposition == AccountDataDisposition.Erased)
                .Select(table => table.Table)
                .Order(StringComparer.Ordinal)],
            [.. erasure.ErasersFor(Guid.NewGuid()).Keys.Order(StringComparer.Ordinal)]);
    }

    [Fact]
    public void Every_table_has_words_a_person_can_read()
    {
        Assert.All(AccountDataMap.Tables, table =>
        {
            Assert.False(string.IsNullOrWhiteSpace(table.Holds));
            Assert.EndsWith(".", table.Holds, StringComparison.Ordinal);
        });
    }
}
