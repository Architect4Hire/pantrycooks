using System.Globalization;
using System.Text.Json.Nodes;

namespace PantryCooks.Catalog.Tests.FamilySchema;

/// <summary>What a change from one version of a contract file to the next does to the documents written to it.</summary>
public enum SchemaChangeKind
{
    /// <summary>Only words a person reads (a title, a description, a label): a patch.</summary>
    Editorial,

    /// <summary>Every document valid before is still valid, and more may be: a minor version.</summary>
    Additive,

    /// <summary>A document valid before may now be refused, or means something else: a new major version.</summary>
    Breaking,
}

internal sealed record SchemaChange(SchemaChangeKind Kind, string Path, string What)
{
    public override string ToString() => $"{Kind} at {Path}: {What}";
}

/// <summary>
/// Compares two versions of the shared schema (PC-70) for the JSON Schema keywords it uses, and nothing else: a keyword
/// the comparison does not understand is reported as breaking, and <see cref="UnsupportedKeywords"/> lets a test
/// refuse it before it is ever released. The rule is the writer's view, because documents travel to PantryCooks from
/// products on older versions: within a major, everything an older version accepted must still be accepted.
/// </summary>
internal static class SchemaCompatibility
{
    private static readonly HashSet<string> Identity = ["$schema", "$id"];

    private static readonly HashSet<string> Annotations = ["title", "description", "$comment"];

    private static readonly HashSet<string> LowerBounds = ["minLength", "minimum", "exclusiveMinimum", "minItems", "minProperties"];

    private static readonly HashSet<string> UpperBounds = ["maxLength", "maximum", "exclusiveMaximum", "maxItems", "maxProperties"];

    private static readonly HashSet<string> Structural =
        ["type", "properties", "required", "additionalProperties", "items", "enum", "const", "pattern", "format", "uniqueItems", "oneOf", "$ref", "$defs"];

    /// <summary>Every keyword the comparison understands.</summary>
    public static IReadOnlySet<string> Supported { get; } =
        new HashSet<string>([.. Identity, .. Annotations, .. LowerBounds, .. UpperBounds, .. Structural], StringComparer.Ordinal);

    /// <summary>Every keyword in <paramref name="schema"/>, or any of its subschemas, the comparison does not understand.</summary>
    public static IReadOnlyList<string> UnsupportedKeywords(JsonObject schema)
    {
        var found = new List<string>();
        Walk(schema, "#", found);
        return found;

        static void Walk(JsonObject node, string path, List<string> found)
        {
            foreach (var (keyword, value) in node)
            {
                if (!Supported.Contains(keyword))
                {
                    found.Add($"{path}/{keyword}");
                    continue;
                }

                if (keyword == "additionalProperties" && value is not JsonValue)
                {
                    found.Add($"{path}/additionalProperties (only false is understood)");
                }

                foreach (var (childPath, child) in Subschemas(keyword, value, path))
                {
                    Walk(child, childPath, found);
                }
            }
        }
    }

    /// <summary>Every change from <paramref name="released"/> to <paramref name="current"/>, one schema file.</summary>
    public static IReadOnlyList<SchemaChange> Compare(JsonObject released, JsonObject current)
    {
        var changes = new List<SchemaChange>();
        CompareSchema(released, current, "#", changes);
        return changes;
    }

    /// <summary>
    /// Every change between two versions of the vocabulary's data (<c>vocabulary.json</c>): a key removed or a unit's
    /// meaning changed is breaking, a key added is additive, a word changed is editorial. <c>schemaVersion</c> is not
    /// compared: it moves with every release.
    /// </summary>
    public static IReadOnlyList<SchemaChange> CompareVocabulary(JsonObject released, JsonObject current)
    {
        var changes = new List<SchemaChange>();

        var oldLocales = Strings(released["locales"]);
        var newLocales = Strings(current["locales"]);
        changes.AddRange(oldLocales.Except(newLocales).Select(locale => new SchemaChange(SchemaChangeKind.Breaking, "locales", $"{locale} removed")));
        changes.AddRange(newLocales.Except(oldLocales).Select(locale => new SchemaChange(SchemaChangeKind.Additive, "locales", $"{locale} added")));

        foreach (var list in new[] { "units", "allergens", "diets", "aisles" })
        {
            var before = ByKey(released[list]);
            var after = ByKey(current[list]);

            foreach (var (key, term) in before)
            {
                if (!after.TryGetValue(key, out var now))
                {
                    changes.Add(new SchemaChange(SchemaChangeKind.Breaking, list, $"{key} removed"));
                    continue;
                }

                foreach (var fact in new[] { "dimension", "system", "baseAmount" })
                {
                    if (!JsonNode.DeepEquals(term[fact], now[fact]))
                    {
                        changes.Add(new SchemaChange(SchemaChangeKind.Breaking, $"{list}/{key}", $"{fact} changed"));
                    }
                }

                if (!JsonNode.DeepEquals(term["labels"], now["labels"]))
                {
                    changes.Add(new SchemaChange(SchemaChangeKind.Editorial, $"{list}/{key}", "words changed"));
                }
            }

            changes.AddRange(after.Keys.Except(before.Keys).Select(key => new SchemaChange(SchemaChangeKind.Additive, list, $"{key} added")));
        }

        return changes;

        static Dictionary<string, JsonObject> ByKey(JsonNode? list) =>
            (list as JsonArray ?? []).OfType<JsonObject>().ToDictionary(term => (string)term["key"]!, StringComparer.Ordinal);
    }

    private static void CompareSchema(JsonObject before, JsonObject after, string path, List<SchemaChange> changes)
    {
        foreach (var keyword in before.Select(pair => pair.Key).Union(after.Select(pair => pair.Key)).Where(keyword => !Supported.Contains(keyword)))
        {
            changes.Add(new SchemaChange(SchemaChangeKind.Breaking, path, $"{keyword} is not a keyword the comparison understands"));
        }

        foreach (var keyword in Identity.Where(keyword => !JsonNode.DeepEquals(before[keyword], after[keyword])))
        {
            changes.Add(new SchemaChange(SchemaChangeKind.Breaking, path, $"{keyword} changed"));
        }

        foreach (var keyword in Annotations.Where(keyword => !JsonNode.DeepEquals(before[keyword], after[keyword])))
        {
            changes.Add(new SchemaChange(SchemaChangeKind.Editorial, path, $"{keyword} changed"));
        }

        CompareTypes(before["type"], after["type"], path, changes);
        CompareProperties(before, after, path, changes);
        CompareRequired(before["required"], after["required"], path, changes);
        CompareClosed(before["additionalProperties"], after["additionalProperties"], path, changes);
        CompareEnum(before["enum"], after["enum"], path, changes);

        foreach (var keyword in new[] { "const", "pattern", "format", "$ref" })
        {
            CompareExact(keyword, before[keyword], after[keyword], path, changes);
        }

        foreach (var keyword in LowerBounds)
        {
            CompareBound(keyword, before[keyword], after[keyword], lower: true, path, changes);
        }

        foreach (var keyword in UpperBounds)
        {
            CompareBound(keyword, before[keyword], after[keyword], lower: false, path, changes);
        }

        var wasUnique = before["uniqueItems"]?.GetValue<bool>() == true;
        var isUnique = after["uniqueItems"]?.GetValue<bool>() == true;
        if (wasUnique != isUnique)
        {
            changes.Add(new SchemaChange(isUnique ? SchemaChangeKind.Breaking : SchemaChangeKind.Additive, path, isUnique ? "items must now be unique" : "items may now repeat"));
        }

        CompareSubschema("items", before["items"], after["items"], path, changes);
        CompareOneOf(before["oneOf"], after["oneOf"], path, changes);
        CompareDefinitions(before["$defs"], after["$defs"], path, changes);
    }

    private static void CompareTypes(JsonNode? before, JsonNode? after, string path, List<SchemaChange> changes)
    {
        if (JsonNode.DeepEquals(before, after))
        {
            return;
        }

        if (after is null)
        {
            changes.Add(new SchemaChange(SchemaChangeKind.Additive, path, "type no longer limited"));
            return;
        }

        if (before is null)
        {
            changes.Add(new SchemaChange(SchemaChangeKind.Breaking, path, "type now limited"));
            return;
        }

        var old = Strings(before);
        var now = Strings(after);
        changes.AddRange(old.Except(now).Select(type => new SchemaChange(SchemaChangeKind.Breaking, path, $"type {type} no longer accepted")));
        changes.AddRange(now.Except(old).Select(type => new SchemaChange(SchemaChangeKind.Additive, path, $"type {type} now accepted")));
    }

    private static void CompareProperties(JsonObject before, JsonObject after, string path, List<SchemaChange> changes)
    {
        var old = before["properties"] as JsonObject ?? [];
        var now = after["properties"] as JsonObject ?? [];

        foreach (var (name, schema) in old)
        {
            var childPath = $"{path}/properties/{name}";
            if (now[name] is not JsonObject current)
            {
                changes.Add(new SchemaChange(SchemaChangeKind.Breaking, childPath, "property removed"));
            }
            else
            {
                CompareSchema((JsonObject)schema!, current, childPath, changes);
            }
        }

        foreach (var name in now.Select(pair => pair.Key).Where(name => !old.ContainsKey(name)))
        {
            changes.Add(new SchemaChange(SchemaChangeKind.Additive, $"{path}/properties/{name}", "property added"));
        }
    }

    private static void CompareRequired(JsonNode? before, JsonNode? after, string path, List<SchemaChange> changes)
    {
        var old = Strings(before);
        var now = Strings(after);
        changes.AddRange(now.Except(old).Select(name => new SchemaChange(SchemaChangeKind.Breaking, path, $"{name} now required")));
        changes.AddRange(old.Except(now).Select(name => new SchemaChange(SchemaChangeKind.Additive, path, $"{name} no longer required")));
    }

    private static void CompareClosed(JsonNode? before, JsonNode? after, string path, List<SchemaChange> changes)
    {
        var wasClosed = before is JsonValue value && value.TryGetValue<bool>(out var open) && !open;
        var isClosed = after is JsonValue now && now.TryGetValue<bool>(out var nowOpen) && !nowOpen;
        if (wasClosed != isClosed)
        {
            changes.Add(new SchemaChange(isClosed ? SchemaChangeKind.Breaking : SchemaChangeKind.Additive, path, isClosed ? "unknown properties now refused" : "unknown properties now allowed"));
        }
    }

    private static void CompareEnum(JsonNode? before, JsonNode? after, string path, List<SchemaChange> changes)
    {
        if (before is null && after is null)
        {
            return;
        }

        if (before is null || after is null)
        {
            changes.Add(new SchemaChange(before is null ? SchemaChangeKind.Breaking : SchemaChangeKind.Additive, path, before is null ? "values now limited" : "values no longer limited"));
            return;
        }

        var old = ((JsonArray)before).ToList();
        var now = ((JsonArray)after).ToList();
        changes.AddRange(old.Where(value => !now.Any(other => JsonNode.DeepEquals(value, other)))
            .Select(value => new SchemaChange(SchemaChangeKind.Breaking, path, $"value {value?.ToJsonString()} removed")));
        changes.AddRange(now.Where(value => !old.Any(other => JsonNode.DeepEquals(value, other)))
            .Select(value => new SchemaChange(SchemaChangeKind.Additive, path, $"value {value?.ToJsonString()} added")));
    }

    private static void CompareExact(string keyword, JsonNode? before, JsonNode? after, string path, List<SchemaChange> changes)
    {
        if (JsonNode.DeepEquals(before, after))
        {
            return;
        }

        changes.Add(after is null
            ? new SchemaChange(SchemaChangeKind.Additive, path, $"{keyword} removed")
            : new SchemaChange(SchemaChangeKind.Breaking, path, $"{keyword} changed from {before?.ToJsonString() ?? "none"} to {after.ToJsonString()}"));
    }

    private static void CompareBound(string keyword, JsonNode? before, JsonNode? after, bool lower, string path, List<SchemaChange> changes)
    {
        if (JsonNode.DeepEquals(before, after))
        {
            return;
        }

        if (after is null)
        {
            changes.Add(new SchemaChange(SchemaChangeKind.Additive, path, $"{keyword} removed"));
            return;
        }

        if (before is null)
        {
            changes.Add(new SchemaChange(SchemaChangeKind.Breaking, path, $"{keyword} added"));
            return;
        }

        var old = Number(before);
        var now = Number(after);
        var tighter = lower ? now > old : now < old;
        changes.Add(new SchemaChange(tighter ? SchemaChangeKind.Breaking : SchemaChangeKind.Additive, path, $"{keyword} {old} → {now}"));
    }

    private static void CompareSubschema(string keyword, JsonNode? before, JsonNode? after, string path, List<SchemaChange> changes)
    {
        switch (before, after)
        {
            case (null, null):
                return;
            case (null, _):
                changes.Add(new SchemaChange(SchemaChangeKind.Breaking, path, $"{keyword} added"));
                return;
            case (_, null):
                changes.Add(new SchemaChange(SchemaChangeKind.Additive, path, $"{keyword} removed"));
                return;
            default:
                CompareSchema((JsonObject)before, (JsonObject)after, $"{path}/{keyword}", changes);
                return;
        }
    }

    /// <summary>
    /// Branches are matched by position: a branch is never removed or reordered, and a new one is appended. Each
    /// branch here is told apart by a distinct <c>kind</c> or <c>status</c> constant, so an appended branch never makes
    /// an old document match two.
    /// </summary>
    private static void CompareOneOf(JsonNode? before, JsonNode? after, string path, List<SchemaChange> changes)
    {
        if (before is null && after is null)
        {
            return;
        }

        if (before is null || after is null)
        {
            changes.Add(new SchemaChange(SchemaChangeKind.Breaking, path, before is null ? "oneOf added" : "oneOf removed"));
            return;
        }

        var old = (JsonArray)before;
        var now = (JsonArray)after;
        for (var index = 0; index < old.Count; index++)
        {
            if (index >= now.Count)
            {
                changes.Add(new SchemaChange(SchemaChangeKind.Breaking, $"{path}/oneOf/{index}", "branch removed"));
            }
            else
            {
                CompareSchema((JsonObject)old[index]!, (JsonObject)now[index]!, $"{path}/oneOf/{index}", changes);
            }
        }

        for (var index = old.Count; index < now.Count; index++)
        {
            changes.Add(new SchemaChange(SchemaChangeKind.Additive, $"{path}/oneOf/{index}", "branch added"));
        }
    }

    private static void CompareDefinitions(JsonNode? before, JsonNode? after, string path, List<SchemaChange> changes)
    {
        var old = before as JsonObject ?? [];
        var now = after as JsonObject ?? [];

        foreach (var (name, schema) in old)
        {
            var childPath = $"{path}/$defs/{name}";
            if (now[name] is not JsonObject current)
            {
                changes.Add(new SchemaChange(SchemaChangeKind.Breaking, childPath, "definition removed"));
            }
            else
            {
                CompareSchema((JsonObject)schema!, current, childPath, changes);
            }
        }

        // A new definition changes nothing until something refers to it, and that reference is itself a change.
        foreach (var name in now.Select(pair => pair.Key).Where(name => !old.ContainsKey(name)))
        {
            changes.Add(new SchemaChange(SchemaChangeKind.Editorial, $"{path}/$defs/{name}", "definition added"));
        }
    }

    private static IEnumerable<(string Path, JsonObject Schema)> Subschemas(string keyword, JsonNode? value, string path)
    {
        switch (keyword)
        {
            case "items" when value is JsonObject item:
                yield return ($"{path}/items", item);
                break;
            case "properties" or "$defs" when value is JsonObject map:
                foreach (var (name, child) in map)
                {
                    if (child is JsonObject schema)
                    {
                        yield return ($"{path}/{keyword}/{name}", schema);
                    }
                }

                break;
            case "oneOf" when value is JsonArray branches:
                for (var index = 0; index < branches.Count; index++)
                {
                    if (branches[index] is JsonObject branch)
                    {
                        yield return ($"{path}/oneOf/{index}", branch);
                    }
                }

                break;
        }
    }

    /// <summary>A bound as an exact number, however the node was made (parsed, or set from an int in a test).</summary>
    private static decimal Number(JsonNode node) => decimal.Parse(node.ToJsonString(), NumberStyles.Float, CultureInfo.InvariantCulture);

    private static List<string> Strings(JsonNode? node) => node switch
    {
        null => [],
        JsonArray array => [.. array.Select(item => (string)item!)],
        _ => [(string)node!],
    };
}
