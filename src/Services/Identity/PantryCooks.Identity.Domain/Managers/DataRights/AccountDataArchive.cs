using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;

namespace PantryCooks.Identity.Domain.Managers.DataRights;

// What the layers below the facade pass each other. None of these leaves the service except as the archive's JSON.

/// <summary>Everything the account holds in Identity, read at once for its export.</summary>
internal sealed record AccountDataSnapshot(
    AccountExportRecord Account,
    IReadOnlyList<string> Roles,
    PreferencesExportRecord? Preferences,
    IReadOnlyList<ConsentExportRecord> Consent,
    IReadOnlyList<DataExportExportRecord> Exports);

internal sealed record AccountExportRecord(string Email, string DisplayName, bool EmailConfirmed, DateTimeOffset CreatedAt);

internal sealed record PreferencesExportRecord(
    IReadOnlyList<string> Diets,
    IReadOnlyList<string> Allergens,
    IReadOnlyList<string> Dislikes,
    string? SkillLevel,
    string UnitSystem,
    int? HouseholdSize,
    DateTimeOffset UpdatedAt);

internal sealed record ConsentExportRecord(string Purpose, int Version, bool Granted, string Source, DateTimeOffset RecordedAt);

internal sealed record DataExportExportRecord(DateTimeOffset RequestedAt, DateTimeOffset ExpiresAt);

/// <summary>An export request as the layers below the facade pass it.</summary>
internal sealed record DataExportRecord(Guid Id, DateTimeOffset RequestedAt, DateTimeOffset ExpiresAt);

/// <summary>
/// The export archive (RP.0.8, AC-05): one zip, a README saying what each file is, a manifest, and one JSON file per
/// part of the account, laid out as <see cref="IdentityAccountData"/> lists them. Built in memory: Identity's part of
/// an account is a few kilobytes.
/// </summary>
internal static class AccountDataArchive
{
    public const string ManifestFile = "manifest.json";
    public const string ReadmeFile = "README.txt";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,

        // The person's own words in their own letters (é, ñ, 中), not \u escapes; still safe as JSON.
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
    };

    public static string FileNameFor(DateTimeOffset generatedAt) =>
        $"pantrycooks-data-{generatedAt.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.zip";

    public static byte[] Write(AccountDataSnapshot snapshot, DateTimeOffset generatedAt)
    {
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            Add(zip, ReadmeFile, Readme(generatedAt), generatedAt);
            AddJson(zip, ManifestFile, new
            {
                formatVersion = DataRightsPolicy.ArchiveFormatVersion,
                generatedAt,
                services = new[] { "identity" },
                files = new[] { IdentityAccountData.AccountFile, IdentityAccountData.PreferencesFile, IdentityAccountData.ConsentFile, IdentityAccountData.ExportsFile },
            }, generatedAt);

            AddJson(zip, IdentityAccountData.AccountFile, new
            {
                email = snapshot.Account.Email,
                displayName = snapshot.Account.DisplayName,
                emailConfirmed = snapshot.Account.EmailConfirmed,
                createdAt = snapshot.Account.CreatedAt,
                roles = snapshot.Roles,
            }, generatedAt);

            AddJson(zip, IdentityAccountData.PreferencesFile, snapshot.Preferences is { } preferences
                ? new
                {
                    saved = true,
                    diets = preferences.Diets,
                    allergens = preferences.Allergens,
                    dislikes = preferences.Dislikes,
                    skillLevel = preferences.SkillLevel,
                    unitSystem = preferences.UnitSystem,
                    householdSize = preferences.HouseholdSize,
                    updatedAt = (DateTimeOffset?)preferences.UpdatedAt,
                }
                : (object)new { saved = false }, generatedAt);

            AddJson(zip, IdentityAccountData.ConsentFile, snapshot.Consent.Select(record => new
            {
                purpose = record.Purpose,
                version = record.Version,
                granted = record.Granted,
                source = record.Source,
                recordedAt = record.RecordedAt,
            }), generatedAt);

            AddJson(zip, IdentityAccountData.ExportsFile, snapshot.Exports.Select(export => new
            {
                requestedAt = export.RequestedAt,
                expiresAt = export.ExpiresAt,
            }), generatedAt);
        }

        return buffer.ToArray();
    }

    private static string Readme(DateTimeOffset generatedAt) => string.Join('\n',
    [
        "Your PantryCooks data",
        string.Empty,
        $"Made on {generatedAt.UtcDateTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)} UTC. Everything PantryCooks holds about your account, as JSON.",
        string.Empty,
        $"{IdentityAccountData.AccountFile}  Your email address, display name, when you signed up, and any platform roles.",
        $"{IdentityAccountData.PreferencesFile}  Your diets, allergies, dislikes and cooking preferences (\"saved\": false if you never saved any).",
        $"{IdentityAccountData.ConsentFile}  Every consent choice you made: what, which wording version, yes or no, where and when.",
        $"{IdentityAccountData.ExportsFile}  When you asked for a copy of your data.",
        $"{ManifestFile}  The layout version and the date this archive was made.",
        string.Empty,
        "Not included: your password (we keep only a one-way hash of it) and the security codes that protect your sign-in.",
        "PantryCooks never sells your data and never shares your diets or allergies with advertisers or partners.",
        string.Empty,
    ]);

    private static void AddJson(ZipArchive zip, string name, object value, DateTimeOffset at) =>
        Add(zip, name, JsonSerializer.Serialize(value, Json) + "\n", at);

    private static void Add(ZipArchive zip, string name, string text, DateTimeOffset at)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        entry.LastWriteTime = at;
        using var stream = entry.Open();
        stream.Write(Encoding.UTF8.GetBytes(text));
    }
}
