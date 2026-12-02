namespace PantryCooks.Identity.Domain.Managers.DataRights;

/// <summary>What happens to a table's rows when the account that owns them is deleted.</summary>
public enum AccountDataDisposition
{
    /// <summary>
    /// The row stays and every personal column in it is cleared. One table only: <c>Accounts</c>, whose id is the
    /// account's Pantry family subject and must never be issued to another person (PC-40).
    /// </summary>
    Tombstoned,

    /// <summary>Every row the account owns is deleted.</summary>
    Erased,

    /// <summary>
    /// A transport table the building blocks own: the account's rows go through
    /// <c>TransportDataErasure</c>, which keeps an unsent outbox message — it may be the very event that tells
    /// another service to erase.
    /// </summary>
    TransportCleared,

    /// <summary>Platform reference or infrastructure: no account owns a row of it, and deletion does not touch it.</summary>
    NotAccountData,
}

/// <summary>
/// One table of the <c>identity</c> schema, what it holds, what deletion does to it, and which file of an export
/// carries it.
/// </summary>
/// <param name="Table">The table name, as the model maps it.</param>
/// <param name="Holds">What it holds, in words a person reads on the privacy page.</param>
/// <param name="ExportFile">The archive entry that carries it, or null when an export carries nothing of it.</param>
public sealed record AccountDataTable(
    string Table, AccountDataDisposition Disposition, string Holds, string? ExportFile = null);

/// <summary>
/// <strong>Every table in Identity's schema, with what deletion does to it and what an export carries</strong>
/// (AC-05, the prompt's restriction: "Deletion lists every table it touches, and a test fails when a new
/// account-owned table is missing from the list").
/// </summary>
/// <remarks>
/// <para>
/// This is the one list, and three things read it: the erasure in <c>DataRightsRepository</c>, the manifest in
/// every export archive, and the answer the privacy page shows before anything is deleted. They cannot drift
/// apart, because none of them keeps a list of its own.
/// </para>
/// <para>
/// <c>AccountDataMapTests</c> compares <see cref="Tables"/> with the live <c>IdentityDbContext</c> model: a
/// table added without a disposition fails the build, and so does a disposition for a table that no longer
/// exists. Adding an account-owned table is therefore a decision about erasure and export, taken in the same
/// change as the table.
/// </para>
/// <para>
/// When the second service that stores account data arrives, it keeps its own map of its own schema and joins
/// the deletion workflow (<c>.claude/rules/tenancy.md</c>, "Ownership across services"); this one never names
/// another service's table.
/// </para>
/// </remarks>
public static class AccountDataMap
{
    // Archive entries. Named here so the writer, the manifest and the tests spell them once.
    public const string AccountFile = "account.json";
    public const string PreferencesFile = "preferences.json";
    public const string ConsentFile = "consent.json";
    public const string ManifestFile = "manifest.json";
    public const string ReadmeFile = "README.txt";

    public static readonly IReadOnlyList<AccountDataTable> Tables =
    [
        new("Accounts", AccountDataDisposition.Tombstoned,
            "Your email address, the name you chose, when you joined, and whether your address is confirmed.",
            AccountFile),

        new("AccountRoles", AccountDataDisposition.Erased,
            "Any PantryCooks staff role your account holds.",
            AccountFile),

        new("AccountPreferences", AccountDataDisposition.Erased,
            "Your diets, allergens, ingredients you avoid, units, skill level, household size and usual shop.",
            PreferencesFile),

        new("AccountConsentDecisions", AccountDataDisposition.Erased,
            "Every privacy choice you have made, and when you made it.",
            ConsentFile),

        new("AccountExports", AccountDataDisposition.Erased,
            "The record of each data export you have asked for."),

        new("IdempotencyRecords", AccountDataDisposition.TransportCleared,
            "Short-lived records that stop a repeated request being carried out twice."),

        new("OutboxMessages", AccountDataDisposition.TransportCleared,
            "Messages this service has sent other parts of PantryCooks about your account."),

        new("InboxMessages", AccountDataDisposition.NotAccountData,
            "Which messages this service has already handled. It holds nothing about you."),

        new("Roles", AccountDataDisposition.NotAccountData,
            "The list of PantryCooks staff roles. Platform data, the same for everyone."),

        new("DataProtectionKeys", AccountDataDisposition.NotAccountData,
            "The keys this service protects its email links with. Infrastructure, not yours or anyone's."),
    ];

    /// <summary>What an export carries, in the order the manifest lists it.</summary>
    public static IReadOnlyList<AccountDataTable> Exported { get; } =
        [.. Tables.Where(table => table.ExportFile is not null)];

    /// <summary>What deletion erases or clears, in the order the privacy page lists it.</summary>
    public static IReadOnlyList<AccountDataTable> Deleted { get; } =
        [.. Tables.Where(table => table.Disposition != AccountDataDisposition.NotAccountData)];
}
