using System.Globalization;
using System.Text.Json.Nodes;
using PantryCooks.Catalog.Domain.Managers.Ingredients;
using PantryCooks.Catalog.Domain.Managers.Reference;
using PantryCooks.Catalog.Domain.Managers.Starter;
using static PantryCooks.Catalog.Tests.FamilySchema.FamilySchemaFiles;

namespace PantryCooks.Catalog.Tests.FamilySchema;

/// <summary>
/// The shared schema agrees with the catalogue it describes (PC-68, PC-69): its vocabulary is Catalog's, its key rule
/// is Catalog's, every state and allergen answer Catalog can hold is one the schema can say, and every starter
/// ingredient, put through the editors' own rules, is a valid ingredient document.
/// </summary>
public class FamilySchemaCatalogueTests
{
    private static readonly ContractVersion Current = FamilySchemaFiles.Version;

    [Fact]
    public void The_vocabulary_file_is_the_catalogues_vocabulary()
    {
        var expected = Write(FamilyVocabulary.From(Current.DocumentVersion));
        var path = Path.Combine(MajorDirectory(Current.Major), Vocabulary);

        if (Environment.GetEnvironmentVariable(VocabularyUpdateVariable) == "1")
        {
            File.WriteAllText(path, expected);
            return;
        }

        Assert.True(
            JsonNode.DeepEquals(Parse(expected), Parse(File.ReadAllText(path))),
            $"{Vocabulary} is not the catalogue's vocabulary. Regenerate it with {VocabularyUpdateVariable}=1 and read the diff: "
            + "a key added is a minor version, a key removed or a unit's size changed is a new major.");
    }

    [Fact]
    public void Every_starter_ingredient_is_a_valid_ingredient_document()
    {
        var schema = Compile(Current.Major, FamilySchemaFiles.Ingredient);
        var failures = new List<string>();

        foreach (var entry in StarterCatalogue.Load().Ingredients)
        {
            var errors = new List<(string Field, string Message)>();
            var draft = IngredientRules.Check(entry.ToInput(), CatalogVocabulary.LocalesWithWords, errors);
            Assert.True(draft is not null, $"{entry.Key}: {string.Join("; ", errors)}");

            var found = Errors(schema, Write(Document(entry.Key, draft)));
            failures.AddRange(found.Select(error => $"{entry.Key} {error}"));
        }

        Assert.Empty(failures);
    }

    [Fact]
    public void The_schema_says_every_state_and_allergen_answer_the_catalogue_holds()
    {
        var schema = Parse(Read(Current.Major, FamilySchemaFiles.Ingredient));

        Assert.Equal(IngredientStatuses.All, Strings(schema["properties"]!["status"]!["enum"]));

        var branches = schema["$defs"]!["allergenStatus"]!["oneOf"]!.AsArray().Select(branch => branch!["properties"]!.AsObject()).ToList();
        Assert.Equal(
            [AllergenStatuses.Contains, AllergenStatuses.DoesNotContain, AllergenStatuses.NotConfirmed],
            branches.Select(branch => (string)branch["status"]!["const"]!));

        // contains may rest on either source; does-not-contain on an editor's review alone (PC-61).
        Assert.Equal(AllergenSources.All, Strings(branches[0]["source"]!["enum"]));
        Assert.Equal(AllergenSources.EditorReview, (string?)branches[1]["source"]!["const"]);
    }

    [Theory]
    [InlineData("red-onion")]
    [InlineData("00")]
    [InlineData("a")]
    [InlineData("Red-onion")]
    [InlineData("red--onion")]
    [InlineData("-onion")]
    [InlineData("onion-")]
    [InlineData("red onion")]
    [InlineData("jalapeño")]
    [InlineData("a-very-long-ingredient-key-that-goes-on-and-on-past-sixty-chars")]
    public void The_schema_takes_exactly_the_keys_the_catalogue_takes(string key)
    {
        var schema = Compile(Current.Major, FamilySchemaFiles.Ingredient);
        var document = Parse(File.ReadAllText(Path.Combine(ExamplesDirectory(Current.Major), "ingredient.json")));
        document["key"] = key;

        Assert.Equal(IngredientRules.IsValidKey(key), Errors(schema, Write(document)).Count == 0);
    }

    [Fact]
    public void The_examples_use_only_keys_the_vocabulary_and_the_starter_catalogue_have()
    {
        var units = CatalogVocabulary.Units.Select(unit => unit.Key).ToHashSet(StringComparer.Ordinal);
        var allergens = CatalogVocabulary.Allergens.Select(term => term.Key).ToHashSet(StringComparer.Ordinal);
        var aisles = CatalogVocabulary.Aisles.Select(term => term.Key).ToHashSet(StringComparer.Ordinal);
        var ingredients = StarterCatalogue.Load().Ingredients.Select(entry => entry.Key).ToHashSet(StringComparer.Ordinal);
        var unknown = new List<string>();

        foreach (var file in new[] { "recipe.pantrypress-style.json", "recipe.creatorpantry-style.json" })
        {
            var recipe = Parse(File.ReadAllText(Path.Combine(ExamplesDirectory(Current.Major), file)));
            foreach (var line in recipe["ingredientGroups"]!.AsArray().SelectMany(group => group!["lines"]!.AsArray()))
            {
                Check(file, "unit", (string?)line!["unit"], units);
                Check(file, "ingredient", (string?)line["ingredient"], ingredients);
            }

            foreach (var allergen in recipe["allergenDeclaration"]?["contains"]?.AsArray() ?? [])
            {
                Check(file, "allergen", (string?)allergen, allergens);
            }
        }

        var example = Parse(File.ReadAllText(Path.Combine(ExamplesDirectory(Current.Major), "ingredient.json")));
        Check("ingredient.json", "ingredient", (string?)example["key"], ingredients);
        Check("ingredient.json", "aisle", (string?)example["aisle"], aisles);
        Assert.Equal(
            CatalogVocabulary.Allergens.Select(term => term.Key),
            example["allergens"]!.AsArray().Select(node => (string)node!["allergen"]!));

        Assert.Empty(unknown);

        void Check(string file, string kind, string? key, HashSet<string> known)
        {
            if (key is not null && !known.Contains(key))
            {
                unknown.Add($"{file}: {kind} {key}");
            }
        }
    }

    /// <summary>
    /// The ingredient as a shared document: what the catalogue holds about it, with each of the nine allergens it has
    /// no answer for said as not confirmed.
    /// </summary>
    private static JsonObject Document(string key, IngredientDraft draft)
    {
        var document = new JsonObject
        {
            ["schemaVersion"] = Current.DocumentVersion,
            ["key"] = key,
            ["status"] = IngredientStatuses.Active,
            ["names"] = Terms(draft.Names),
            ["synonyms"] = Terms(draft.Synonyms),
        };

        if (draft.AisleKey is { } aisle)
        {
            document["aisle"] = aisle;
        }

        if (draft.Density is { } density)
        {
            document["density"] = new JsonObject { ["gramsPerMillilitre"] = density.GramsPerMillilitre.ToString("0.######", CultureInfo.InvariantCulture), ["citation"] = density.Citation };
        }

        document["allergens"] = new JsonArray([.. CatalogVocabulary.Allergens.Select(allergen =>
            draft.Allergens.FirstOrDefault(flag => flag.AllergenKey == allergen.Key) is { } flag
                ? (JsonNode)new JsonObject { ["allergen"] = flag.AllergenKey, ["status"] = flag.Status, ["source"] = flag.Source, ["citation"] = flag.Citation }
                : new JsonObject { ["allergen"] = allergen.Key, ["status"] = AllergenStatuses.NotConfirmed })]);

        return document;

        static JsonArray Terms(IEnumerable<TermRecord> terms) =>
            new([.. terms.Select(term =>
            {
                var node = new JsonObject { ["locale"] = term.Locale, ["singular"] = term.Singular };
                if (term.Plural is { } plural)
                {
                    node["plural"] = plural;
                }

                return (JsonNode)node;
            })]);
    }

    private static List<string> Strings(JsonNode? node) => [.. node!.AsArray().Select(item => (string)item!)];
}
