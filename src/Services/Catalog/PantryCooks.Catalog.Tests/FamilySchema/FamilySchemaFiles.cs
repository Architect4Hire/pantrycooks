using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using Corvus.Text.Json;
using Corvus.Text.Json.Validator;

namespace PantryCooks.Catalog.Tests.FamilySchema;

/// <summary>
/// The shared schema package as it sits in the repository (<c>PantryCooks.Catalog.Schema.Contracts</c>, RP.0.10):
/// its version, its files per major, and its frozen releases (<c>FamilySchema/Released/&lt;version&gt;/</c>). The
/// tests read the very files <c>dotnet pack</c> puts in the package.
/// </summary>
internal static class FamilySchemaFiles
{
    /// <summary>Freezes the current version's files as a release (never overwriting one): <c>RELEASE_FAMILY_SCHEMA=1</c>.</summary>
    public const string ReleaseVariable = "RELEASE_FAMILY_SCHEMA";

    /// <summary>Rewrites <c>vocabulary.json</c> from the catalogue's vocabulary: <c>UPDATE_FAMILY_VOCABULARY=1</c>.</summary>
    public const string VocabularyUpdateVariable = "UPDATE_FAMILY_VOCABULARY";

    public const string Recipe = "recipe.schema.json";
    public const string Ingredient = "ingredient.schema.json";
    public const string VocabularySchema = "vocabulary.schema.json";
    public const string Vocabulary = "vocabulary.json";

    /// <summary>The contract's files in one major, examples aside: what a release freezes.</summary>
    public static readonly IReadOnlyList<string> ContractFiles = [Recipe, Ingredient, VocabularySchema, Vocabulary];

    public static string PackageDirectory { get; } = Locate("../../PantryCooks.Catalog.Schema.Contracts");

    public static string ProjectFile => Path.Combine(PackageDirectory, "PantryCooks.Catalog.Schema.Contracts.csproj");

    public static string ReleasedDirectory { get; } = Locate("Released");

    /// <summary>The package's <c>Version</c>: the contract's semantic version.</summary>
    public static ContractVersion Version
    {
        get
        {
            var text = XDocument.Load(ProjectFile).Descendants("Version").Single().Value;
            return ContractVersion.Parse(text);
        }
    }

    public static string MajorDirectory(int major) => Path.Combine(PackageDirectory, "schemas", $"v{major}");

    public static string ExamplesDirectory(int major) => Path.Combine(MajorDirectory(major), "examples");

    /// <summary>The majors the package ships, from its <c>schemas/v&lt;n&gt;</c> folders.</summary>
    public static IReadOnlyList<int> ShippedMajors() =>
    [
        .. Directory.GetDirectories(Path.Combine(PackageDirectory, "schemas"), "v*")
            .Select(path => int.Parse(Path.GetFileName(path)[1..], CultureInfo.InvariantCulture))
            .Order(),
    ];

    public static string Read(int major, string file) => File.ReadAllText(Path.Combine(MajorDirectory(major), file));

    public static JsonObject Parse(string text) =>
        JsonNode.Parse(text) as JsonObject ?? throw new InvalidOperationException("Expected a JSON object.");

    /// <summary>One major's contract files, as they are now.</summary>
    public static IReadOnlyDictionary<string, JsonObject> Current(int major) =>
        ContractFiles.ToDictionary(file => file, file => Parse(Read(major, file)), StringComparer.Ordinal);

    /// <summary>Every frozen release, by version.</summary>
    public static IReadOnlyDictionary<ContractVersion, IReadOnlyDictionary<string, JsonObject>> Releases() =>
        Directory.Exists(ReleasedDirectory)
            ? Directory.GetDirectories(ReleasedDirectory).ToDictionary(
                path => ContractVersion.Parse(Path.GetFileName(path)),
                path => (IReadOnlyDictionary<string, JsonObject>)ContractFiles.ToDictionary(
                    file => file, file => Parse(File.ReadAllText(Path.Combine(path, file))), StringComparer.Ordinal))
            : [];

    /// <summary>Copies the current version's files into a new release folder. Never touches an existing one.</summary>
    public static void FreezeRelease(ContractVersion version)
    {
        var target = Path.Combine(ReleasedDirectory, version.ToString());
        if (Directory.Exists(target))
        {
            return;
        }

        Directory.CreateDirectory(target);
        foreach (var file in ContractFiles)
        {
            File.Copy(Path.Combine(MajorDirectory(version.Major), file), Path.Combine(target, file));
        }
    }

    /// <summary>A compiled schema of the current major, which asserts <c>format</c> as well.</summary>
    public static JsonSchema Compile(int major, string file) =>
        JsonSchema.FromText(Read(major, file), options: new JsonSchema.Options(alwaysAssertFormat: true), refreshCache: true);

    /// <summary>The errors <paramref name="schema"/> finds in <paramref name="document"/>; empty when it is valid.</summary>
    public static IReadOnlyList<string> Errors(JsonSchema schema, string document)
    {
        using var collector = JsonSchemaResultsCollector.Create(JsonSchemaResultsLevel.Detailed);
        if (schema.Validate(document, collector))
        {
            return [];
        }

        var errors = new List<string>();
        foreach (var result in collector.EnumerateResults())
        {
            if (!result.IsMatch && result.GetMessageText() is { Length: > 0 } message)
            {
                errors.Add($"{result.GetDocumentEvaluationLocationText()} ({result.GetSchemaEvaluationLocationText()}): {message}");
            }
        }

        return errors.Count > 0 ? errors : ["invalid"];
    }

    public static string Write(JsonNode node) =>
        node.ToJsonString(new JsonSerializerOptions { WriteIndented = true }).Replace("\r\n", "\n", StringComparison.Ordinal) + "\n";

    private static string Locate(string relative, [CallerFilePath] string thisFile = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(thisFile)!, relative));
}

/// <summary>A contract's semantic version: major.minor.patch.</summary>
internal readonly record struct ContractVersion(int Major, int Minor, int Patch) : IComparable<ContractVersion>
{
    public static ContractVersion Parse(string text)
    {
        var parts = text.Split('.');
        if (parts.Length != 3 || parts.Any(part => !int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out _)))
        {
            throw new FormatException($"'{text}' is not major.minor.patch.");
        }

        return new ContractVersion(
            int.Parse(parts[0], CultureInfo.InvariantCulture),
            int.Parse(parts[1], CultureInfo.InvariantCulture),
            int.Parse(parts[2], CultureInfo.InvariantCulture));
    }

    /// <summary>What a document of this version says in its <c>schemaVersion</c>.</summary>
    public string DocumentVersion => $"{Major}.{Minor}";

    public int CompareTo(ContractVersion other) =>
        Major != other.Major ? Major.CompareTo(other.Major)
        : Minor != other.Minor ? Minor.CompareTo(other.Minor)
        : Patch.CompareTo(other.Patch);

    public static bool operator <(ContractVersion left, ContractVersion right) => left.CompareTo(right) < 0;

    public static bool operator >(ContractVersion left, ContractVersion right) => left.CompareTo(right) > 0;

    public static bool operator <=(ContractVersion left, ContractVersion right) => left.CompareTo(right) <= 0;

    public static bool operator >=(ContractVersion left, ContractVersion right) => left.CompareTo(right) >= 0;

    public override string ToString() => $"{Major}.{Minor}.{Patch}";
}
