using Microsoft.EntityFrameworkCore;
using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.BuildingBlocks.Persistence.Analytics;
using PantryCooks.BuildingBlocks.Persistence.Audit;
using PantryCooks.BuildingBlocks.Testing;

namespace PantryCooks.BuildingBlocks.Tests.Contracts;

/// <summary>
/// The account-data guard every service runs (RP.0.8): it fails on a table left off the list, on account data
/// listed as none, and on an exported table whose columns are not all accounted for.
/// </summary>
public class AccountDataCoverageTests
{
    public sealed class NotesDbContext(DbContextOptions<NotesDbContext> options) : ServiceDbContext(options)
    {
        public override string Schema => "notes";

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            modelBuilder.Entity<Note>(note =>
            {
                note.ToTable("Notes");
                note.HasKey(row => row.Id);
            });
            modelBuilder.Entity<Shelf>(shelf =>
            {
                shelf.ToTable("Shelves");
                shelf.HasKey(row => row.Id);
            });
            modelBuilder.Entity<Share>(share =>
            {
                share.ToTable("Shares");
                share.HasKey(row => row.Id);
            });
            modelBuilder.Entity<Visitor>(visitor =>
            {
                visitor.ToTable("Visitors");
                visitor.HasKey(row => row.Id);
            });
        }
    }

    public sealed class Note : IAccountOwned
    {
        public Guid Id { get; set; }

        public Guid AccountId { get; set; }

        public string Text { get; set; } = string.Empty;
    }

    /// <summary>Reference data: no account in it.</summary>
    public sealed class Shelf
    {
        public Guid Id { get; set; }

        public string Name { get; set; } = string.Empty;
    }

    /// <summary>Not account-owned by interface, but it names an account.</summary>
    public sealed class Share
    {
        public Guid Id { get; set; }

        public Guid SharedWithAccountId { get; set; }
    }

    /// <summary>No account key, but it says who someone is.</summary>
    public sealed class Visitor
    {
        public Guid Id { get; set; }

        public string ContactEmail { get; set; } = string.Empty;
    }

    private static AccountDataTable VisitorsDeleted => new("Visitors", AccountErasure.Delete, "Visitors.")
    {
        NotExportedBecause = "Not tied to an account.",
    };

    private static AccountDataTable NotesExported => new("Notes", AccountErasure.Delete, "The account's notes.")
    {
        ExportFile = "notes/notes.json",
        ExportedColumns = ["Text"],
        WithheldColumns = new Dictionary<string, string> { ["Id"] = "Internal id.", ["AccountId"] = "Internal id." },
    };

    private static AccountDataTable SharesDeleted => new("Shares", AccountErasure.Delete, "Shares with the account.")
    {
        NotExportedBecause = "Another account's choice, not this one's.",
    };

    private static AccountDataTable ShelvesReference => new("Shelves", AccountErasure.NotAccountData, "Reference data.");

    /// <summary>The service's own tables, plus the ones every service's context maps for it.</summary>
    private static IEnumerable<AccountDataTable> Complete(params AccountDataTable[] own) =>
        [.. own, .. TransportDataErasure.Tables, .. AnalyticsDataErasure.Tables, .. AdminAuditDataErasure.Tables];

    [Fact]
    public void A_list_that_names_every_table_with_its_columns_passes() =>
        Assert.Empty(AccountDataCoverage.Violations<NotesDbContext>(Complete(NotesExported, SharesDeleted, ShelvesReference, VisitorsDeleted)));

    [Fact]
    public void A_table_left_off_the_list_fails_by_name()
    {
        var violations = AccountDataCoverage.Violations<NotesDbContext>(Complete(NotesExported, ShelvesReference, VisitorsDeleted));

        Assert.Contains(violations, violation => violation.StartsWith("Shares is not on the account-data list", StringComparison.Ordinal));
    }

    [Fact]
    public void A_transport_table_left_off_fails_too() =>
        Assert.Contains(
            AccountDataCoverage.Violations<NotesDbContext>([NotesExported, SharesDeleted, ShelvesReference, VisitorsDeleted]),
            violation => violation.StartsWith("OutboxMessages is not on", StringComparison.Ordinal));

    [Fact]
    public void Account_data_listed_as_none_fails_whether_it_is_account_owned_or_only_names_an_account()
    {
        var violations = AccountDataCoverage.Violations<NotesDbContext>(Complete(
            new("Notes", AccountErasure.NotAccountData, "Wrongly."),
            new("Shares", AccountErasure.NotAccountData, "Wrongly."),
            ShelvesReference,
            new("Visitors", AccountErasure.NotAccountData, "Wrongly.")));

        Assert.Contains(violations, violation => violation.Contains("Notes is listed as holding no account data, but Note is IAccountOwned", StringComparison.Ordinal));
        Assert.Contains(violations, violation => violation.Contains("Shares is listed as holding no account data, but it has the account key SharedWithAccountId", StringComparison.Ordinal));
        Assert.Contains(violations, violation => violation.Contains("Visitors is listed as holding no account data, but it has the personal column ContactEmail", StringComparison.Ordinal));
    }

    [Fact]
    public void An_account_owned_table_cannot_be_retained_and_a_retained_tombstone_keeps_nothing_personal()
    {
        var violations = AccountDataCoverage.Violations<NotesDbContext>(Complete(
            new("Notes", AccountErasure.Retain, "For audit.") { NotExportedBecause = "Audit." },
            SharesDeleted,
            ShelvesReference,
            new("Visitors", AccountErasure.Retain, "A tombstone.") { NotExportedBecause = "Gone." }));

        Assert.Contains(violations, violation => violation.StartsWith("Notes is listed as Retain, but Note is IAccountOwned", StringComparison.Ordinal));
        Assert.Contains("Visitors is listed as Retain, but it keeps the personal column ContactEmail", violations);
    }

    [Fact]
    public void A_row_that_names_an_account_may_be_anonymized_and_still_says_what_the_export_carries()
    {
        // Anonymized rows still hold the account's data until the deletion rewrites them, so the export question is
        // asked of them as of any other account data.
        Assert.Empty(AccountDataCoverage.Violations<NotesDbContext>(Complete(
            NotesExported,
            new("Shares", AccountErasure.Anonymize, "The share stays; whom it was with is cleared.") { NotExportedBecause = "Another account's choice." },
            ShelvesReference,
            VisitorsDeleted)));

        Assert.Contains(
            "Shares holds account data but is neither exported nor says why not",
            AccountDataCoverage.Violations<NotesDbContext>(Complete(
                NotesExported, new("Shares", AccountErasure.Anonymize, "Cleared."), ShelvesReference, VisitorsDeleted)));
    }

    [Fact]
    public void An_account_owned_table_or_one_with_a_personal_column_cannot_be_anonymized()
    {
        var violations = AccountDataCoverage.Violations<NotesDbContext>(Complete(
            new("Notes", AccountErasure.Anonymize, "Kept without the person.") { NotExportedBecause = "Wrongly." },
            SharesDeleted,
            ShelvesReference,
            new("Visitors", AccountErasure.Anonymize, "Kept without the person.") { NotExportedBecause = "Wrongly." }));

        Assert.Contains(violations, violation => violation.StartsWith("Notes is listed as Anonymize, but Note is IAccountOwned", StringComparison.Ordinal));
        Assert.Contains("Visitors is listed as Anonymize, but it keeps the personal column ContactEmail", violations);
    }

    [Fact]
    public void A_tombstone_keyed_by_the_account_alone_may_be_retained() =>
        Assert.Empty(AccountDataCoverage.Violations<NotesDbContext>(Complete(
            NotesExported,
            new("Shares", AccountErasure.Retain, "A tombstone keyed by the opaque id.") { NotExportedBecause = "It outlives the account." },
            ShelvesReference,
            VisitorsDeleted)));

    [Fact]
    public void An_exported_table_must_account_for_every_column_and_name_only_real_ones()
    {
        var violations = AccountDataCoverage.Violations<NotesDbContext>(Complete(
            NotesExported with
            {
                ExportedColumns = ["Text", "Title"],
                WithheldColumns = new Dictionary<string, string> { ["Id"] = "Internal id." },
            },
            SharesDeleted,
            ShelvesReference,
            VisitorsDeleted));

        Assert.Contains("Notes.AccountId is neither exported nor withheld with a reason", violations);
        Assert.Contains("Notes.Title is listed but the table has no such column", violations);
    }

    [Fact]
    public void Account_data_that_is_neither_exported_nor_explained_fails() =>
        Assert.Contains(
            "Shares holds account data but is neither exported nor says why not",
            AccountDataCoverage.Violations<NotesDbContext>(Complete(NotesExported, SharesDeleted with { NotExportedBecause = null }, ShelvesReference, VisitorsDeleted)));

    [Fact]
    public void A_listed_table_the_context_does_not_map_fails() =>
        Assert.Contains(
            "Drawers is listed but the context maps no such table",
            AccountDataCoverage.Violations<NotesDbContext>(Complete(
                NotesExported, SharesDeleted, ShelvesReference, VisitorsDeleted, new("Drawers", AccountErasure.Delete, "Gone.") { NotExportedBecause = "Gone." })));
}
