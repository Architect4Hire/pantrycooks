namespace PantryCooks.BuildingBlocks.Persistence;

/// <summary>What an account's deletion does to one table (<c>.claude/rules/tenancy.md</c>, "Ownership across services").</summary>
public enum AccountErasure
{
    /// <summary>Every row about the account is deleted. The only action for an <see cref="IAccountOwned"/> table.</summary>
    Delete,

    /// <summary>
    /// The rows stay as they are, for the reason given: a tombstone keyed by the opaque account id and holding nothing
    /// personal. Never an <see cref="IAccountOwned"/> table, and never one with a personal column (an address, a name).
    /// </summary>
    /// <remarks>
    /// A row the deletion <em>changes</em> to keep without its person is <see cref="Anonymize"/>, not this: this is a row
    /// left exactly as it was.
    /// </remarks>
    Retain,

    /// <summary>
    /// The rows stay, and the deletion rewrites them so they no longer name the account: its key is cleared and
    /// anything that said who it was goes with it. For a row worth keeping without its person — a published recipe
    /// whose author has left keeps its words and loses its byline (RP.1.7, PC-137). Never an
    /// <see cref="IAccountOwned"/> table, whose rows are the account's own and are deleted, and never one with a
    /// personal column the rewrite would leave behind.
    /// </summary>
    Anonymize,

    /// <summary>The table holds nothing about any account: reference data, transport, key material.</summary>
    NotAccountData,
}

/// <summary>
/// One table of a service, as its account deletion and its data export treat it (RP.0.8, AC-05, NF-09). A service
/// lists every table its context maps — <c>AccountDataCoverage</c> in its guard tests fails on a table it left out,
/// so a new table cannot hold account data that deletion forgets or the export leaves behind.
/// </summary>
/// <param name="Table">The table's name in the service's schema.</param>
/// <param name="Erasure">What deletion does to it.</param>
/// <param name="Why">Said in the decision record and to a reviewer: why this action, and what it covers.</param>
public sealed record AccountDataTable(string Table, AccountErasure Erasure, string Why)
{
    /// <summary>The file in the export archive the table's rows are written to, or null when it is not exported.</summary>
    public string? ExportFile { get; init; }

    /// <summary>Why a table that holds account data is not in the export. Required when <see cref="ExportFile"/> is null.</summary>
    public string? NotExportedBecause { get; init; }

    /// <summary>The columns whose values the export carries (a key may be carried as what it names).</summary>
    public IReadOnlyList<string> ExportedColumns { get; init; } = [];

    /// <summary>The columns the export leaves out, each with the reason. With <see cref="ExportedColumns"/>, every column.</summary>
    public IReadOnlyDictionary<string, string> WithheldColumns { get; init; } = new Dictionary<string, string>();

    /// <summary>Whether deletion removes or rewrites what the table holds about the account.</summary>
    public bool HoldsAccountData => Erasure is not AccountErasure.NotAccountData;
}
