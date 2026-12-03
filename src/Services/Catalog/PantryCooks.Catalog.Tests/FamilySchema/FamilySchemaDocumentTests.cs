using System.Text.Json.Nodes;
using Corvus.Text.Json.Validator;
using static PantryCooks.Catalog.Tests.FamilySchema.FamilySchemaFiles;

namespace PantryCooks.Catalog.Tests.FamilySchema;

/// <summary>
/// The shared schema itself (RP.0.10, PF-04): every file is JSON Schema 2020-12, the published examples are valid, and
/// a document that breaks one of the contract's rules is refused by an independent validator, as a writer validating
/// what it sends would refuse it. (A reader is tolerant instead: README.md, "Reading a document".)
/// </summary>
public class FamilySchemaDocumentTests
{
    private static readonly int Major = FamilySchemaFiles.Version.Major;

    public static TheoryData<string> Schemas => [Recipe, Ingredient, VocabularySchema];

    [Theory]
    [MemberData(nameof(Schemas))]
    public void Every_schema_is_valid_JSON_Schema_2020_12_and_named_for_its_major(string file)
    {
        // The validator carries the 2020-12 meta-schema itself; nothing is fetched (no file system, no HTTP).
        var metaschema = JsonSchema.FromUri(
            "https://json-schema.org/draft/2020-12/schema", new JsonSchema.Options(allowFileSystemAndHttpResolution: false));
        var text = Read(Major, file);

        Assert.Empty(Errors(metaschema, text));

        var schema = Parse(text);
        Assert.Equal("https://json-schema.org/draft/2020-12/schema", (string?)schema["$schema"]);
        Assert.Equal($"urn:pantrycooks:schema:v{Major}:{file.Replace(".schema.json", string.Empty, StringComparison.Ordinal)}", (string?)schema["$id"]);
    }

    [Theory]
    [InlineData("recipe.pantrypress-style.json", Recipe)]
    [InlineData("recipe.creatorpantry-style.json", Recipe)]
    [InlineData("ingredient.json", Ingredient)]
    public void Each_published_example_is_valid(string example, string schema) =>
        Assert.Empty(Errors(Compile(Major, schema), File.ReadAllText(Path.Combine(ExamplesDirectory(Major), example))));

    [Fact]
    public void Every_published_example_is_tested()
    {
        var tested = new[] { "recipe.pantrypress-style.json", "recipe.creatorpantry-style.json", "ingredient.json" };

        Assert.Equal(tested.Order(StringComparer.Ordinal), Directory.GetFiles(ExamplesDirectory(Major)).Select(Path.GetFileName).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void The_vocabulary_is_valid_against_its_schema() =>
        Assert.Empty(Errors(Compile(Major, VocabularySchema), Read(Major, Vocabulary)));

    /// <summary>Each case breaks one rule of a valid recipe; the unbroken recipe is checked valid first.</summary>
    public static TheoryData<string> BrokenRecipes => [.. RecipeBreaks.Keys];

    private static readonly Dictionary<string, Action<JsonObject>> RecipeBreaks = new(StringComparer.Ordinal)
    {
        ["a line with no original text"] = recipe => Line(recipe).Remove("originalText"),
        ["an empty original text"] = recipe => Line(recipe)["originalText"] = string.Empty,
        ["a denominator of 0"] = recipe => Line(recipe)["quantity"] = Amount(1, 0),
        ["a fraction as a decimal"] = recipe => Line(recipe)["quantity"] = JsonNode.Parse("""{ "kind": "amount", "value": 0.5 }"""),
        ["a range without its high"] = recipe => Line(recipe)["quantity"] = JsonNode.Parse("""{ "kind": "range", "low": { "numerator": 1, "denominator": 1 } }"""),
        ["an unknown kind of quantity"] = recipe => Line(recipe)["quantity"] = JsonNode.Parse("""{ "kind": "about" }"""),
        ["an ingredient key that is not a key"] = recipe => Line(recipe)["ingredient"] = "Red Onion",
        ["a unit key that is not a key"] = recipe => Line(recipe)["unit"] = "Cups",
        ["an account id on the recipe"] = recipe => recipe["authorAccountId"] = "0193a6f2-6c4e-7d1a-9b8e-2f4c1a7d5e90",
        ["an email address on a line"] = recipe => Line(recipe)["email"] = "cook@example.com",
        ["a household on the source"] = recipe => recipe["source"]!["householdId"] = "h1",
        ["AI help left unsaid"] = recipe => recipe["provenance"]!.AsObject().Remove("aiAssisted"),
        ["no provenance at all"] = recipe => recipe.Remove("provenance"),
        ["a version of another major"] = recipe => recipe["schemaVersion"] = "2.0",
        ["a version with a patch"] = recipe => recipe["schemaVersion"] = "1.0.0",
        ["an unknown product"] = recipe => recipe["source"]!["product"] = "elsewhere",
        ["a canonical URL over http"] = recipe => recipe["source"]!["canonicalUrl"] = "http://example.com/r",
        ["a canonical URL that is not a URI"] = recipe => recipe["source"]!["canonicalUrl"] = "https://exa mple.com/r",
        ["a canonical URL with a password in it"] = recipe => recipe["source"]!["canonicalUrl"] = "https://cook:secret@example.com/r",
        ["a picture URL with a user in it"] = recipe => recipe["images"] = JsonNode.Parse("""[{ "url": "https://cook@cdn.example.com/a.jpg", "width": 10, "height": 10, "role": "hero" }]"""),
        ["a change time that is not UTC"] = recipe => recipe["source"]!["updatedAt"] = "2026-11-30T09:15:00+01:00",
        ["a one-letter ingredient key"] = recipe => Line(recipe)["ingredient"] = "a",
        ["a total time"] = recipe => recipe["times"]!["totalMinutes"] = 62,
        ["negative minutes"] = recipe => recipe["times"]!["prepMinutes"] = -5,
        ["a timer in words"] = recipe => Step(recipe)["timers"] = JsonNode.Parse("""[{ "duration": "15 minutes" }]"""),
        ["a timer of no time"] = recipe => Step(recipe)["timers"] = JsonNode.Parse("""[{ "duration": "PT" }]"""),
        ["a negative nutrient"] = recipe => recipe["nutrition"]!["perServing"]!["calories"] = -1,
        ["a nutrient as text"] = recipe => recipe["nutrition"]!["perServing"]!["calories"] = "180 kcal",
        ["nutrition with no figures"] = recipe => recipe["nutrition"]!["perServing"] = new JsonObject(),
        ["an empty allergen declaration"] = recipe => recipe["allergenDeclaration"]!["contains"] = new JsonArray(),
        ["a free-of declaration"] = recipe => recipe["allergenDeclaration"]!["freeOf"] = new JsonArray("peanuts"),
        ["an allergen named twice"] = recipe => recipe["allergenDeclaration"]!["contains"] = new JsonArray("milk", "milk"),
        ["no ingredients"] = recipe => recipe["ingredientGroups"] = new JsonArray(),
        ["a group with no lines"] = recipe => recipe["ingredientGroups"]![0]!["lines"] = new JsonArray(),
        ["no method"] = recipe => recipe["stepGroups"] = new JsonArray(),
        ["a step with no id"] = recipe => Step(recipe).Remove("id"),
        ["an empty yield"] = recipe => recipe["yield"] = new JsonObject(),
        ["no servings"] = recipe => recipe["yield"]!["servings"] = 0,
        ["no title"] = recipe => recipe.Remove("title"),
        ["a locale that is not a language tag"] = recipe => recipe["locale"] = "english",
    };

    [Theory]
    [MemberData(nameof(BrokenRecipes))]
    public void A_recipe_that_breaks_a_rule_is_refused(string rule)
    {
        var schema = Compile(Major, Recipe);
        var recipe = Parse(File.ReadAllText(Path.Combine(ExamplesDirectory(Major), "recipe.pantrypress-style.json")));
        Assert.Empty(Errors(schema, Write(recipe)));

        RecipeBreaks[rule](recipe);

        Assert.NotEmpty(Errors(schema, Write(recipe)));
    }

    public static TheoryData<string> BrokenIngredients => [.. IngredientBreaks.Keys];

    private static readonly Dictionary<string, Action<JsonObject>> IngredientBreaks = new(StringComparer.Ordinal)
    {
        ["does-not-contain resting on the regulatory list"] = ingredient => Allergen(ingredient, "milk", """{ "allergen": "milk", "status": "does-not-contain", "source": "regulatory-list", "citation": "x" }"""),
        ["does-not-contain with no citation"] = ingredient => Allergen(ingredient, "milk", """{ "allergen": "milk", "status": "does-not-contain", "source": "editor-review" }"""),
        ["contains with no source"] = ingredient => Allergen(ingredient, "milk", """{ "allergen": "milk", "status": "contains", "citation": "x" }"""),
        ["not-confirmed claiming a source"] = ingredient => Allergen(ingredient, "milk", """{ "allergen": "milk", "status": "not-confirmed", "source": "editor-review", "citation": "x" }"""),
        ["free of an allergen"] = ingredient => Allergen(ingredient, "milk", """{ "allergen": "milk", "status": "free-of" }"""),
        ["a one-letter key"] = ingredient => ingredient["key"] = "a",
        ["a key with a space"] = ingredient => ingredient["key"] = "soy sauce",
        ["an unknown state"] = ingredient => ingredient["status"] = "deleted",
        ["no name"] = ingredient => ingredient["names"] = new JsonArray(),
        ["a density no food has"] = ingredient => ingredient["density"] = JsonNode.Parse("""{ "gramsPerMillilitre": "9", "citation": "x" }"""),
        ["a density too light"] = ingredient => ingredient["density"] = JsonNode.Parse("""{ "gramsPerMillilitre": "0.005", "citation": "x" }"""),
        ["a density as a floating-point number"] = ingredient => ingredient["density"] = JsonNode.Parse("""{ "gramsPerMillilitre": 1.08, "citation": "x" }"""),
        ["a density with a trailing zero"] = ingredient => ingredient["density"] = JsonNode.Parse("""{ "gramsPerMillilitre": "1.080", "citation": "x" }"""),
        ["a density with no source"] = ingredient => ingredient["density"] = JsonNode.Parse("""{ "gramsPerMillilitre": "1.08" }"""),
        ["who edited it"] = ingredient => ingredient["editedBy"] = "editor@example.com",
    };

    [Theory]
    [MemberData(nameof(BrokenIngredients))]
    public void An_ingredient_that_breaks_a_rule_is_refused(string rule)
    {
        var schema = Compile(Major, Ingredient);
        var ingredient = Parse(File.ReadAllText(Path.Combine(ExamplesDirectory(Major), "ingredient.json")));
        Assert.Empty(Errors(schema, Write(ingredient)));

        IngredientBreaks[rule](ingredient);

        Assert.NotEmpty(Errors(schema, Write(ingredient)));
    }

    [Fact]
    public void A_measured_batch_takes_exactly_a_lines_amount_and_range()
    {
        // Two definitions of one thing: measuredQuantity is quantity without to-taste, and they may never drift.
        var definitions = Parse(Read(Major, Recipe))["$defs"]!;
        var quantity = definitions["quantity"]!["oneOf"]!.AsArray();
        var measured = definitions["measuredQuantity"]!["oneOf"]!.AsArray();

        Assert.Equal(2, measured.Count);
        Assert.True(JsonNode.DeepEquals(quantity[0], measured[0]));
        Assert.True(JsonNode.DeepEquals(quantity[1], measured[1]));
    }

    private static JsonObject Line(JsonObject recipe) => recipe["ingredientGroups"]![0]!["lines"]![0]!.AsObject();

    private static JsonObject Step(JsonObject recipe) => recipe["stepGroups"]![0]!["steps"]![0]!.AsObject();

    private static JsonNode Amount(int numerator, int denominator) =>
        new JsonObject { ["kind"] = "amount", ["value"] = new JsonObject { ["numerator"] = numerator, ["denominator"] = denominator } };

    private static void Allergen(JsonObject ingredient, string key, string replacement)
    {
        var allergens = ingredient["allergens"]!.AsArray();
        var index = allergens.Select((node, at) => (node, at)).Single(pair => (string?)pair.node!["allergen"] == key).at;
        allergens[index] = JsonNode.Parse(replacement);
    }
}
