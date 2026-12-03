using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using PantryCooks.BuildingBlocks.Persistence;

namespace PantryCooks.BuildingBlocks.Testing;

/// <summary>
/// A service's account-data list against the tables its context really maps (RP.0.8, AC-05): every table is listed
/// once, with what deletion does to it and what the export carries, so a new table cannot hold account data that
/// deletion forgets or the export leaves behind.
/// </summary>
public static class AccountDataCoverage
{
    /// <summary>
    /// Every way <paramref name="tables"/> disagrees with the context's model. Empty when they agree.
    /// </summary>
    /// <remarks>
    /// A table holds account data, and may not be listed as <see cref="AccountErasure.NotAccountData"/>, when an
    /// entity mapped to it is <see cref="IAccountOwned"/>, it has an account key (a column named <c>AccountId</c> or
    /// <c>UserId</c>, or ending in <c>AccountId</c>) or a personal column (an address, a name, a phone or network
    /// address). An <see cref="IAccountOwned"/> table must be deleted, and a table with a personal column may not be
    /// retained: only a tombstone keyed by the opaque id is.
    /// </remarks>
    public static IReadOnlyList<string> Violations<TContext>(IEnumerable<AccountDataTable> tables) where TContext : ServiceDbContext
    {
        ArgumentNullException.ThrowIfNull(tables);
        var listed = tables.ToList();
        var offenders = new List<string>();

        var options = new DbContextOptionsBuilder<TContext>()
            .UseServiceSqlServer("Server=account-data-check;Database=none", ServicePersistence.SchemaOf<TContext>())
            .Options;
        using var context = (TContext)Activator.CreateInstance(typeof(TContext), options)!;
        var mapped = context.GetService<IDesignTimeModel>().Model.GetRelationalModel().Tables
            .ToDictionary(table => table.Name, StringComparer.Ordinal);

        foreach (var duplicate in listed.GroupBy(entry => entry.Table, StringComparer.Ordinal).Where(group => group.Count() > 1))
        {
            offenders.Add($"{duplicate.Key} is listed {duplicate.Count()} times");
        }

        foreach (var table in mapped.Keys.Where(name => !listed.Any(entry => entry.Table == name)).Order(StringComparer.Ordinal))
        {
            offenders.Add($"{table} is not on the account-data list: say what deletion does to it and what the export carries");
        }

        foreach (var entry in listed)
        {
            if (!mapped.TryGetValue(entry.Table, out var table))
            {
                offenders.Add($"{entry.Table} is listed but the context maps no such table");
                continue;
            }

            if (string.IsNullOrWhiteSpace(entry.Why))
            {
                offenders.Add($"{entry.Table} gives no reason for {entry.Erasure}");
            }

            if (entry.Erasure is not AccountErasure.Delete && OwnedEntityOf(table) is { } owned)
            {
                offenders.Add($"{entry.Table} is listed as {entry.Erasure}, but {owned} is {nameof(IAccountOwned)}: an account's own rows are deleted with it");
            }

            if (entry.Erasure is not AccountErasure.Delete && PersonalColumnOf(table) is { } personal)
            {
                offenders.Add($"{entry.Table} is listed as {entry.Erasure}, but it keeps the personal column {personal}");
            }

            if (!entry.HoldsAccountData)
            {
                if (AccountKeyOf(table) is { } evidence)
                {
                    offenders.Add($"{entry.Table} is listed as holding no account data, but {evidence}");
                }

                if (entry.ExportFile is not null || entry.NotExportedBecause is not null)
                {
                    offenders.Add($"{entry.Table} holds no account data, so the export has nothing to say about it");
                }

                continue;
            }

            CheckExport(entry, table, offenders);
        }

        return offenders;
    }

    private static void CheckExport(AccountDataTable entry, ITable table, List<string> offenders)
    {
        if (entry.ExportFile is null)
        {
            if (string.IsNullOrWhiteSpace(entry.NotExportedBecause))
            {
                offenders.Add($"{entry.Table} holds account data but is neither exported nor says why not");
            }

            return;
        }

        if (entry.NotExportedBecause is not null)
        {
            offenders.Add($"{entry.Table} is exported and also says why it is not");
        }

        var columns = table.Columns.Select(column => column.Name).ToHashSet(StringComparer.Ordinal);
        var exported = entry.ExportedColumns.ToHashSet(StringComparer.Ordinal);
        var withheld = entry.WithheldColumns.Keys.ToHashSet(StringComparer.Ordinal);

        foreach (var column in columns.Where(column => !exported.Contains(column) && !withheld.Contains(column)).Order(StringComparer.Ordinal))
        {
            offenders.Add($"{entry.Table}.{column} is neither exported nor withheld with a reason");
        }

        foreach (var column in exported.Concat(withheld).Where(column => !columns.Contains(column)).Distinct().Order(StringComparer.Ordinal))
        {
            offenders.Add($"{entry.Table}.{column} is listed but the table has no such column");
        }

        foreach (var column in exported.Intersect(withheld).Order(StringComparer.Ordinal))
        {
            offenders.Add($"{entry.Table}.{column} is both exported and withheld");
        }

        foreach (var (column, reason) in entry.WithheldColumns.Where(pair => string.IsNullOrWhiteSpace(pair.Value)))
        {
            offenders.Add($"{entry.Table}.{column} is withheld without a reason");
        }
    }

    /// <summary>Why a table is account data, or null when nothing says it is.</summary>
    private static string? AccountKeyOf(ITable table)
    {
        if (OwnedEntityOf(table) is { } owned)
        {
            return $"{owned} is {nameof(IAccountOwned)}";
        }

        return table.Columns.FirstOrDefault(column => IsAccountKey(column.Name)) is { } key
            ? $"it has the account key {key.Name}"
            : PersonalColumnOf(table) is { } personal
                ? $"it has the personal column {personal}"
                : null;
    }

    private static string? OwnedEntityOf(ITable table) =>
        table.EntityTypeMappings.FirstOrDefault(mapping => typeof(IAccountOwned).IsAssignableFrom(mapping.TypeBase.ClrType))
            ?.TypeBase.ClrType.Name;

    /// <summary>A column that says who someone is: an address, a name, a phone number, a network address.</summary>
    private static string? PersonalColumnOf(ITable table) =>
        table.Columns.Select(column => column.Name).FirstOrDefault(IsPersonal);

    private static bool IsPersonal(string column) =>
        column.Contains("Email", StringComparison.OrdinalIgnoreCase)
        || column.Contains("Phone", StringComparison.OrdinalIgnoreCase)
        || column.Contains("IpAddress", StringComparison.OrdinalIgnoreCase)
        || column is "UserName" or "NormalizedUserName" or "DisplayName" or "FullName" or "FirstName" or "LastName";

    private static bool IsAccountKey(string column) =>
        column is "AccountId" or "UserId" || column.EndsWith("AccountId", StringComparison.Ordinal);
}
