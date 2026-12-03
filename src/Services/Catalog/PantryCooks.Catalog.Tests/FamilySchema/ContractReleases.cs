using System.Text.Json.Nodes;

namespace PantryCooks.Catalog.Tests.FamilySchema;

/// <summary>
/// The versioning rules of the shared schema (PC-70), checked against its frozen releases:
/// <list type="bullet">
/// <item>a released version's files never change: a change is a new version;</item>
/// <item>within a major, nothing a released version accepted is refused (a break is a new major);</item>
/// <item>an addition moves the minor, and an editorial change at least the patch;</item>
/// <item>an older major is still shipped, beside the new one, exactly as it was last released.</item>
/// </list>
/// </summary>
internal static class ContractReleases
{
    /// <summary>Every way <paramref name="version"/> and the shipped files break the rules; empty when they keep them.</summary>
    /// <param name="version">The package's version now.</param>
    /// <param name="shipped">The contract files of every major the package ships, by major.</param>
    /// <param name="releases">Every frozen release.</param>
    public static IReadOnlyList<string> Problems(
        ContractVersion version,
        IReadOnlyDictionary<int, IReadOnlyDictionary<string, JsonObject>> shipped,
        IReadOnlyDictionary<ContractVersion, IReadOnlyDictionary<string, JsonObject>> releases)
    {
        var problems = new List<string>();

        if (!shipped.TryGetValue(version.Major, out var current))
        {
            return [$"The package is version {version} but ships no schemas/v{version.Major} folder."];
        }

        if (releases.Keys.Where(released => released > version).ToList() is { Count: > 0 } ahead)
        {
            problems.Add($"Version {version} is behind the release of {string.Join(", ", ahead.Order())}.");
        }

        if (releases.TryGetValue(version, out var frozen))
        {
            var changes = Changes(frozen, current);
            if (changes.Count > 0)
            {
                problems.Add($"{version} is released, and its files have changed since. A released version never changes: "
                    + $"set Version to {Next(version, changes)} in PantryCooks.Catalog.Schema.Contracts.csproj. The changes: "
                    + string.Join("; ", changes));
            }
        }

        // Against the release before it, whether or not this version is frozen too: freezing a version never makes a
        // break or an unannounced addition acceptable.
        if (releases.Keys.Where(released => released.Major == version.Major && released < version).Order().ToList() is { Count: > 0 } earlier)
        {
            var previous = earlier[^1];
            var changes = Changes(releases[previous], current);
            if (changes.Where(change => change.Kind == SchemaChangeKind.Breaking).ToList() is { Count: > 0 } breaking)
            {
                problems.Add($"Since {previous}, a change breaks documents written to it: a break is a new major version, "
                    + $"published beside v{version.Major} (.claude/rules/api-contract.md). " + string.Join("; ", breaking));
            }
            else if (version.Minor == previous.Minor && changes.Any(change => change.Kind == SchemaChangeKind.Additive))
            {
                problems.Add($"Since {previous}, something was added: an addition is a minor version, {version.Major}.{previous.Minor + 1}.0. "
                    + string.Join("; ", changes.Where(change => change.Kind == SchemaChangeKind.Additive)));
            }
        }

        foreach (var (major, files) in shipped.Where(pair => pair.Key != version.Major))
        {
            if (major > version.Major)
            {
                problems.Add($"The package ships schemas/v{major}, ahead of its version {version}.");
                continue;
            }

            var last = releases.Keys.Where(released => released.Major == major).Order().LastOrDefault();
            if (last.Major != major)
            {
                problems.Add($"The package ships schemas/v{major}, which was never released.");
            }
            else if (Changes(releases[last], files) is { Count: > 0 } changes)
            {
                problems.Add($"schemas/v{major} has changed since {last}: an older major is shipped as it was released. " + string.Join("; ", changes));
            }
        }

        foreach (var released in releases.Keys.Select(released => released.Major).Distinct().Where(major => !shipped.ContainsKey(major)))
        {
            problems.Add($"v{released} was released and is no longer shipped: retiring a major is a decision record, not a deletion.");
        }

        return problems;
    }

    /// <summary>Every change from one release's files to another's.</summary>
    public static IReadOnlyList<SchemaChange> Changes(IReadOnlyDictionary<string, JsonObject> before, IReadOnlyDictionary<string, JsonObject> after)
    {
        var changes = new List<SchemaChange>();
        foreach (var file in FamilySchemaFiles.ContractFiles)
        {
            var found = file == FamilySchemaFiles.Vocabulary
                ? SchemaCompatibility.CompareVocabulary(before[file], after[file])
                : SchemaCompatibility.Compare(before[file], after[file]);
            changes.AddRange(found.Select(change => change with { Path = $"{file} {change.Path}" }));
        }

        return changes;
    }

    private static ContractVersion Next(ContractVersion version, IReadOnlyList<SchemaChange> changes) =>
        changes.Any(change => change.Kind == SchemaChangeKind.Breaking) ? new ContractVersion(version.Major + 1, 0, 0)
        : changes.Any(change => change.Kind == SchemaChangeKind.Additive) ? new ContractVersion(version.Major, version.Minor + 1, 0)
        : version with { Patch = version.Patch + 1 };
}
