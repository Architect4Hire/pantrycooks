using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using PantryCooks.Identity.Domain.Managers.Preferences;

namespace PantryCooks.Identity.Domain.Managers.DataRights;

/// <summary>
/// Everything one account owns in Identity, read in one go for an export. Nothing in it leaves this service
/// except inside the archive the account downloads itself.
/// </summary>
/// <param name="Preferences">Null when the account has never saved any; the file then says so rather than inventing defaults.</param>
internal sealed record AccountExportData(
    string Email,
    string DisplayName,
    DateTimeOffset CreatedAt,
    bool EmailConfirmed,
    IReadOnlyList<string> PlatformRoles,
    AccountPreferences? Preferences,
    IReadOnlyList<AccountConsentDecision> ConsentDecisions);

/// <summary>
/// Writes the export archive: a ZIP of small JSON files and a README, built from the account's live rows at the
/// moment it is downloaded.
/// </summary>
/// <remarks>
/// <para>
/// <strong>The account's id is not in it.</strong> The id is the account's Pantry family subject (PC-40), and
/// PC-42 keeps it out of everything that reaches a browser — an export is a response to a browser. Nor is the
/// password hash, the security stamp, a token or a concurrency stamp: none of them is the person's data, and
/// each of them is a credential or a secret in some part.
/// </para>
/// <para>
/// The file names, and what each one holds, come from <see cref="AccountDataMap"/>, so the manifest cannot claim
/// a file the writer does not write.
/// </para>
/// </remarks>
internal static class ExportArchive
{
    /// <summary>Raised when the shape of the files changes, so a person comparing two archives can tell.</summary>
    public const int SchemaVersion = 1;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    public static byte[] Write(Guid exportId, DateTimeOffset requestedAt, DateTimeOffset builtAt, AccountExportData data)
    {
        ArgumentNullException.ThrowIfNull(data);

        using var buffer = new MemoryStream();
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            Add(archive, builtAt, AccountDataMap.ReadmeFile, Encoding.UTF8.GetBytes(Readme(exportId, builtAt)));
            Add(archive, builtAt, AccountDataMap.ManifestFile, Serialize(Manifest(exportId, requestedAt, builtAt)));
            Add(archive, builtAt, AccountDataMap.AccountFile, Serialize(new AccountFile(
                data.Email, data.DisplayName, data.CreatedAt, data.EmailConfirmed, data.PlatformRoles)));
            Add(archive, builtAt, AccountDataMap.PreferencesFile, Serialize(PreferencesFileOf(data.Preferences)));
            Add(archive, builtAt, AccountDataMap.ConsentFile, Serialize(ConsentFileOf(data.ConsentDecisions)));
        }

        return buffer.ToArray();
    }

    private static void Add(ZipArchive archive, DateTimeOffset builtAt, string name, byte[] content)
    {
        var entry = archive.CreateEntry(name, CompressionLevel.Optimal);

        // Set, not left to the clock: two archives of the same rows are then the same bytes.
        entry.LastWriteTime = builtAt;
        using var stream = entry.Open();
        stream.Write(content);
    }

    private static byte[] Serialize<T>(T value) => JsonSerializer.SerializeToUtf8Bytes(value, Json);

    private static string Readme(Guid exportId, DateTimeOffset builtAt) =>
        $"""
        Your PantryCooks data
        =====================

        This archive holds everything PantryCooks stores about your account. It was built for you, on your
        request, and nobody else has a copy of it: PantryCooks does not sell or share your personal data.

        Export    {exportId:D}
        Built     {builtAt.ToString("u", CultureInfo.InvariantCulture)}
        Schema    {SchemaVersion.ToString(CultureInfo.InvariantCulture)}

        The archive is built when you download it, so it holds your data as it stands now rather than as it
        stood when you asked for the export.

        What is in it
        -------------
        {string.Join("\n", AccountDataMap.Exported.Select(group => $"{group.ExportFile,-20}{group.Holds}"))}
        {AccountDataMap.ManifestFile,-20}A machine-readable list of everything above.

        What is not in it
        -----------------
        Nothing has been left out. Your pantry, shopping lists, meal plans, recipe box, reviews and photos are
        not here because those parts of PantryCooks do not exist yet; when they do, they will be in this
        archive too.

        Your account's internal identifier is deliberately not in this archive, and neither is your password:
        PantryCooks never stores a password, only a hash it cannot read back.

        Something missing? Ask for a new export from Privacy and your data, in your account settings.
        """;

    private static ManifestFile Manifest(Guid exportId, DateTimeOffset requestedAt, DateTimeOffset builtAt) => new(
        SchemaVersion,
        exportId.ToString("D"),
        requestedAt,
        builtAt,
        "Everything PantryCooks stores about your account. Built from your live records at the moment you downloaded it.",
        [.. AccountDataMap.Exported.Select(group => new ManifestEntry(group.Table, group.Holds, group.ExportFile!))],
        ["pantry", "shopping lists", "meal plans", "recipe box", "reviews and photos", "grocery orders"]);

    private static PreferencesFile PreferencesFileOf(AccountPreferences? preferences) =>
        preferences is null || preferences.Version == Guid.Empty
            ? new PreferencesFile(false, [], [], [], null, null, null, null, null)
            : new PreferencesFile(
                true,
                preferences.Diets,
                preferences.Allergens,
                preferences.Dislikes,
                PreferenceVocabulary.Wire(preferences.Units),
                PreferenceVocabulary.Wire(preferences.Skill),
                preferences.HouseholdSize,
                preferences.DefaultStoreName,
                preferences.UpdatedAt);

    private static ConsentFile ConsentFileOf(IReadOnlyList<AccountConsentDecision> decisions) => new(
        ConsentVocabulary.PolicyVersion,
        [.. decisions
            .OrderBy(decision => decision.DecidedAt)
            .Select(decision => new ConsentEntry(
                ConsentVocabulary.Wire(decision.Purpose),
                decision.Granted,
                decision.DecidedAt,
                decision.PolicyVersion,
                ConsentVocabulary.Wire(decision.Source)))]);

    // The archive's own shapes. Not ServiceModels: they are the contents of a file a person opens, versioned by
    // SchemaVersion rather than by the API version.
    private sealed record ManifestFile(
        int SchemaVersion,
        string ExportId,
        DateTimeOffset RequestedAt,
        DateTimeOffset BuiltAt,
        string About,
        IReadOnlyList<ManifestEntry> Contents,
        IReadOnlyList<string> NotYetPartOfPantryCooks);

    private sealed record ManifestEntry(string Name, string Holds, string File);

    private sealed record AccountFile(
        string Email, string DisplayName, DateTimeOffset CreatedAt, bool EmailConfirmed, IReadOnlyList<string> PlatformRoles);

    private sealed record PreferencesFile(
        bool Saved,
        IReadOnlyList<string> Diets,
        IReadOnlyList<string> Allergens,
        IReadOnlyList<string> Dislikes,
        string? Units,
        string? Skill,
        int? HouseholdSize,
        string? DefaultStoreName,
        DateTimeOffset? UpdatedAt);

    private sealed record ConsentFile(int CurrentPolicyVersion, IReadOnlyList<ConsentEntry> Decisions);

    private sealed record ConsentEntry(
        string Purpose, bool Granted, DateTimeOffset DecidedAt, int PolicyVersion, string Source);
}
