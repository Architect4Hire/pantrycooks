using System.Text.Json.Nodes;
using static PantryCooks.Catalog.Tests.FamilySchema.FamilySchemaFiles;

namespace PantryCooks.Catalog.Tests.FamilySchema;

/// <summary>
/// The compatibility check the versioning rests on (PC-70), tried on the real schemas: each change is called what it
/// is, so a break cannot be released as a minor and an addition cannot be released as a patch.
/// </summary>
public class SchemaCompatibilityTests
{
    private static readonly int Major = FamilySchemaFiles.Version.Major;

    public static TheoryData<string> Changes => [.. RecipeChanges.Keys];

    private static readonly Dictionary<string, (SchemaChangeKind Kind, Action<JsonObject> Change)> RecipeChanges = new(StringComparer.Ordinal)
    {
        ["a property removed"] = (SchemaChangeKind.Breaking, schema => Properties(schema).Remove("notes")),
        ["a property made required"] = (SchemaChangeKind.Breaking, schema => schema["required"]!.AsArray().Add("notes")),
        ["a nested property made required"] = (SchemaChangeKind.Breaking, schema => Line(schema)["required"]!.AsArray().Add("unit")),
        ["a value no longer accepted"] = (SchemaChangeKind.Breaking, schema => Properties(schema)["source"]!["properties"]!["product"]!["enum"]!.AsArray().RemoveAt(0)),
        ["a type changed"] = (SchemaChangeKind.Breaking, schema => Properties(schema)["title"] = new JsonObject { ["type"] = "integer" }),
        ["a pattern changed"] = (SchemaChangeKind.Breaking, schema => Definitions(schema)["key"]!["pattern"] = "^[a-z]+$"),
        ["a maximum lowered"] = (SchemaChangeKind.Breaking, schema => Definitions(schema)["shortText"]!["maxLength"] = 100),
        ["a minimum raised"] = (SchemaChangeKind.Breaking, schema => Definitions(schema)["minutes"]!["minimum"] = 1),
        ["a new limit"] = (SchemaChangeKind.Breaking, schema => Properties(schema)["notes"]!["items"]!["pattern"] = "^[A-Z]"),
        ["a kind of quantity dropped"] = (SchemaChangeKind.Breaking, schema => Definitions(schema)["quantity"]!["oneOf"]!.AsArray().RemoveAt(2)),
        ["items made unique"] = (SchemaChangeKind.Breaking, schema => Properties(schema)["notes"]!["uniqueItems"] = true),
        ["a definition removed"] = (SchemaChangeKind.Breaking, schema => Definitions(schema).Remove("nutrient")),
        ["the schema renamed"] = (SchemaChangeKind.Breaking, schema => schema["$id"] = "urn:pantrycooks:schema:v1:dish"),
        ["a reference pointed elsewhere"] = (SchemaChangeKind.Breaking, schema => Line(schema)["properties"]!["item"]!["$ref"] = "#/$defs/opaqueId"),
        ["a keyword the check does not judge"] = (SchemaChangeKind.Breaking, schema => Properties(schema)["notes"]!["contains"] = new JsonObject()),
        ["an optional property added"] = (SchemaChangeKind.Additive, schema => Properties(schema)["cuisine"] = new JsonObject { ["$ref"] = "#/$defs/key" }),
        ["a value now accepted"] = (SchemaChangeKind.Additive, schema => Properties(schema)["nutrition"]!["properties"]!["method"]!["enum"]!.AsArray().Add("lab-tested")),
        ["a maximum raised"] = (SchemaChangeKind.Additive, schema => Definitions(schema)["shortText"]!["maxLength"] = 300),
        ["a property no longer required"] = (SchemaChangeKind.Additive, schema => Line(schema)["required"]!.AsArray().RemoveAt(0)),
        ["a kind of quantity added"] = (SchemaChangeKind.Additive, schema => Definitions(schema)["quantity"]!["oneOf"]!.AsArray()
            .Add(JsonNode.Parse("""{ "type": "object", "additionalProperties": false, "required": ["kind"], "properties": { "kind": { "const": "as-needed" } } }"""))),
        ["a kind of quantity added that overlaps another"] = (SchemaChangeKind.Breaking, schema => Definitions(schema)["quantity"]!["oneOf"]!.AsArray()
            .Add(JsonNode.Parse("""{ "type": "object", "required": ["kind"], "properties": { "kind": { "const": "amount" } } }"""))),
        ["a kind of quantity added with no kind"] = (SchemaChangeKind.Breaking, schema => Definitions(schema)["quantity"]!["oneOf"]!.AsArray()
            .Add(JsonNode.Parse("""{ "type": "object", "additionalProperties": false, "required": ["note"], "properties": { "note": { "type": "string" } } }"""))),
        ["unknown properties allowed by a schema"] = (SchemaChangeKind.Breaking, schema => Properties(schema)["times"]!["additionalProperties"] = new JsonObject { ["type"] = "integer" }),
        ["items as a tuple"] = (SchemaChangeKind.Breaking, schema => Properties(schema)["notes"]!["items"] = new JsonArray(new JsonObject { ["type"] = "string" })),
        ["a description reworded"] = (SchemaChangeKind.Editorial, schema => schema["description"] = "Reworded."),
    };

    [Theory]
    [MemberData(nameof(Changes))]
    public void A_change_to_the_recipe_schema_is_called_what_it_is(string change)
    {
        var released = Parse(Read(Major, Recipe));
        var current = Parse(Read(Major, Recipe));
        var (expected, apply) = RecipeChanges[change];

        apply(current);
        var found = SchemaCompatibility.Compare(released, current);

        Assert.NotEmpty(found);
        Assert.Equal(expected, found.Max(item => item.Kind));
    }

    [Fact]
    public void The_same_schema_is_no_change() =>
        Assert.Empty(SchemaCompatibility.Compare(Parse(Read(Major, Recipe)), Parse(Read(Major, Recipe))));

    [Fact]
    public void An_unsupported_keyword_is_found_wherever_it_is()
    {
        var schema = Parse(Read(Major, Recipe));
        Line(schema)["properties"]!["originalText"]!["if"] = new JsonObject();

        Assert.Single(SchemaCompatibility.UnsupportedKeywords(schema));
    }

    [Theory]
    [InlineData("a key removed", SchemaChangeKind.Breaking)]
    [InlineData("a unit's size changed", SchemaChangeKind.Breaking)]
    [InlineData("a unit's dimension changed", SchemaChangeKind.Breaking)]
    [InlineData("a locale removed", SchemaChangeKind.Breaking)]
    [InlineData("a key listed twice", SchemaChangeKind.Breaking)]
    [InlineData("a term's words in a locale removed", SchemaChangeKind.Breaking)]
    [InlineData("a key added", SchemaChangeKind.Additive)]
    [InlineData("a term's words in a locale added", SchemaChangeKind.Additive)]
    [InlineData("a word corrected", SchemaChangeKind.Editorial)]
    public void A_change_to_the_vocabulary_is_called_what_it_is(string change, SchemaChangeKind expected)
    {
        var released = Parse(Read(Major, Vocabulary));
        var current = Parse(Read(Major, Vocabulary));
        var units = current["units"]!.AsArray();
        var cup = units.Single(unit => (string?)unit!["key"] == "cup")!;

        switch (change)
        {
            case "a key removed": current["allergens"]!.AsArray().RemoveAt(0); break;
            case "a unit's size changed": cup["baseAmount"] = "240"; break;
            case "a unit's dimension changed": cup["dimension"] = "mass"; break;
            case "a locale removed": current["locales"] = new JsonArray("fr-CA"); break;
            case "a key listed twice": current["aisles"]!.AsArray().Add(current["aisles"]![0]!.DeepClone()); break;
            case "a term's words in a locale removed": cup["labels"] = new JsonArray(); break;
            case "a term's words in a locale added": cup["labels"]!.AsArray().Add(JsonNode.Parse("""{ "locale": "en-GB", "name": "cup", "plural": "cups", "abbreviation": "c" }""")); break;
            case "a key added": current["diets"]!.AsArray().Add(JsonNode.Parse("""{ "key": "halal", "labels": [{ "locale": "en-US", "name": "Halal" }] }""")); break;
            case "a word corrected": cup["labels"]![0]!["abbreviation"] = "C"; break;
        }

        var found = SchemaCompatibility.CompareVocabulary(released, current);

        Assert.NotEmpty(found);
        Assert.Equal(expected, found.Max(item => item.Kind));
    }

    [Theory]
    [InlineData("1.0.0", "unchanged", true)]
    [InlineData("1.0.0", "a description reworded", false)]
    [InlineData("1.0.1", "a description reworded", true)]
    [InlineData("1.0.1", "an optional property added", false)]
    [InlineData("1.1.0", "an optional property added", true)]
    [InlineData("1.1.0", "a property removed", false)]
    [InlineData("0.9.0", "unchanged", false)]
    public void The_version_follows_what_changed_since_the_release(string version, string change, bool keepsTheRules)
    {
        var released = Current(Major);
        var shipped = Current(Major).ToDictionary(pair => pair.Key, pair => pair.Value.DeepClone().AsObject(), StringComparer.Ordinal);
        if (change != "unchanged")
        {
            RecipeChanges[change].Change(shipped[Recipe]);
        }

        var at = ContractVersion.Parse(version);
        var problems = ContractReleases.Problems(
            at,
            new Dictionary<int, IReadOnlyDictionary<string, JsonObject>> { [at.Major] = shipped },
            new Dictionary<ContractVersion, IReadOnlyDictionary<string, JsonObject>> { [new ContractVersion(1, 0, 0)] = released });

        Assert.Equal(keepsTheRules, problems.Count == 0);
    }

    [Theory]
    [InlineData("a property removed", false)]
    [InlineData("an optional property added", true)]
    public void Freezing_a_version_never_makes_a_break_acceptable(string change, bool keepsTheRules)
    {
        // RELEASE_FAMILY_SCHEMA=1 freezes the version under test before the rules run: the rules still compare it
        // with the release before it.
        var released = Current(Major);
        var next = Current(Major).ToDictionary(pair => pair.Key, pair => pair.Value.DeepClone().AsObject(), StringComparer.Ordinal);
        RecipeChanges[change].Change(next[Recipe]);

        var problems = ContractReleases.Problems(
            new ContractVersion(1, 1, 0),
            new Dictionary<int, IReadOnlyDictionary<string, JsonObject>> { [1] = next },
            new Dictionary<ContractVersion, IReadOnlyDictionary<string, JsonObject>>
            {
                [new ContractVersion(1, 0, 0)] = released,
                [new ContractVersion(1, 1, 0)] = next,
            });

        Assert.Equal(keepsTheRules, problems.Count == 0);
    }

    [Fact]
    public void A_new_major_keeps_the_old_one_beside_it_unchanged()
    {
        var v1 = Current(Major);
        var releases = new Dictionary<ContractVersion, IReadOnlyDictionary<string, JsonObject>> { [new ContractVersion(1, 0, 0)] = v1 };
        var v2 = Current(Major).ToDictionary(pair => pair.Key, pair => pair.Value.DeepClone().AsObject(), StringComparer.Ordinal);
        RecipeChanges["a property removed"].Change(v2[Recipe]);

        var alongside = ContractReleases.Problems(
            new ContractVersion(2, 0, 0),
            new Dictionary<int, IReadOnlyDictionary<string, JsonObject>> { [1] = v1, [2] = v2 },
            releases);
        var dropped = ContractReleases.Problems(
            new ContractVersion(2, 0, 0),
            new Dictionary<int, IReadOnlyDictionary<string, JsonObject>> { [2] = v2 },
            releases);

        Assert.Empty(alongside);
        Assert.NotEmpty(dropped);
    }

    private static JsonObject Properties(JsonObject schema) => schema["properties"]!.AsObject();

    private static JsonObject Definitions(JsonObject schema) => schema["$defs"]!.AsObject();

    private static JsonObject Line(JsonObject schema) => Definitions(schema)["ingredientLine"]!.AsObject();
}
