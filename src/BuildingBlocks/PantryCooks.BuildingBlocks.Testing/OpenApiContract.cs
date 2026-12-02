using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace PantryCooks.BuildingBlocks.Testing;

/// <summary>
/// A service's reviewed HTTP contract, <c>Api/Snapshots/openapi-v1.json</c> beside <c>events-v1.json</c>
/// (<c>.claude/rules/api-contract.md</c>, "Compatibility"). Any change to the document fails until the snapshot is
/// regenerated with <c>UPDATE_OPENAPI_SNAPSHOT=1</c>, and that diff is what tells a reviewer whether the change was
/// additive.
/// </summary>
public static class OpenApiContract
{
    public const string UpdateVariable = "UPDATE_OPENAPI_SNAPSHOT";

    public const string SnapshotName = "openapi-v1.json";

    /// <summary>
    /// The differences between the snapshot on disk and <paramref name="document"/>, the service's
    /// <c>/openapi/v1.json</c> as it serves it now; empty when they agree. With <see cref="UpdateVariable"/> set,
    /// rewrites the snapshot instead and reports nothing.
    /// </summary>
    /// <param name="document">The document the service served.</param>
    /// <param name="testFile">Supplied by the compiler: the snapshot lives in the calling test project.</param>
    public static IReadOnlyList<string> Differences(string document, [CallerFilePath] string testFile = "")
    {
        var path = EventContract.SnapshotPath(testFile, SnapshotName);
        var current = Normalize(document);

        if (Environment.GetEnvironmentVariable(UpdateVariable) == "1")
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, current);
            return [];
        }

        if (!File.Exists(path))
        {
            return [$"There is no snapshot at {path}. Run the tests with {UpdateVariable}=1 and review it."];
        }

        return string.Equals(Normalize(File.ReadAllText(path)), current, StringComparison.Ordinal)
            ? []
            : [$"The HTTP contract differs from {path}. If the change is intended and additive, regenerate it with "
                + $"{UpdateVariable}=1 and read the diff; a breaking change is a new version (.claude/rules/api-contract.md)."];
    }

    /// <summary>
    /// The document without what varies by where it was served from (<c>servers</c>), indented, with LF line
    /// endings, so the snapshot is the same on every machine.
    /// </summary>
    public static string Normalize(string document)
    {
        var node = JsonNode.Parse(document) as JsonObject
            ?? throw new ArgumentException("An OpenAPI document is a JSON object.", nameof(document));
        node.Remove("servers");

        return node.ToJsonString(new JsonSerializerOptions { WriteIndented = true }).Replace("\r\n", "\n", StringComparison.Ordinal) + "\n";
    }
}
