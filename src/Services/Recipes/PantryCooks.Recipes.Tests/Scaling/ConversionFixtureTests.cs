using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using PantryCooks.BuildingBlocks.Kitchen;
using PantryCooks.Recipes.Domain.Managers.Parsing;
using PantryCooks.Recipes.Domain.Managers.Scaling;
using PantryCooks.Recipes.Tests.Support;

namespace PantryCooks.Recipes.Tests.Scaling;

/// <summary>
/// RP.2.2's verification: every ingredient line of the seed recipes in both measuring systems, at the recipe's own
/// count and at one serving, parsed against the real starter catalogue and converted by the densities and measure
/// answers Catalog publishes from its starter files, held to <c>Fixtures/seed-recipes-converted.json</c>.
/// </summary>
/// <remarks>
/// The seed recipes are written in both systems — the page seed's three in US units, the six development samples in
/// metric — so each direction is exercised by real lines. Regenerate with <c>UPDATE_CONVERSION_FIXTURE=1</c> and read
/// the diff before committing it. Each line reads <c>amount rest</c> with notes in braces; <c>as written</c> where the
/// author's text is right for the read; <c>not converted</c> or <c>not scaled</c> for one left alone that says so.
/// </remarks>
public sealed class ConversionFixtureTests
{
    private const string FixturePath = "src/Services/Recipes/PantryCooks.Recipes.Tests/Scaling/Fixtures/seed-recipes-converted.json";

    private static readonly Lazy<StarterCatalogue> Catalogue = new(StarterCatalogue.Load);

    /// <summary>The columns: a system, and a serving count — null for the recipe's own.</summary>
    private static readonly (string Name, string System, int? Servings)[] Columns =
    [
        ("us", MeasuringSystems.Us, null),
        ("metric", MeasuringSystems.Metric, null),
        ("us, 1 serving", MeasuringSystems.Us, 1),
        ("metric, 1 serving", MeasuringSystems.Metric, 1),
    ];

    [Fact]
    public void Every_seed_line_in_both_systems_reads_as_the_fixture_says()
    {
        var actual = Render();

        if (Environment.GetEnvironmentVariable("UPDATE_CONVERSION_FIXTURE") == "1")
        {
            File.WriteAllText(
                Path.Combine(SourceTree.Root.FullName, FixturePath.Replace('/', Path.DirectorySeparatorChar)),
                actual.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping })
                    + Environment.NewLine);
            return;
        }

        var expected = JsonNode.Parse(SourceTree.Read(FixturePath))!;
        Assert.Equal(MeasureConversion.Version, expected["conversions"]!.GetValue<string>());
        Assert.Equal(KitchenRounding.Version, expected["rounding"]!.GetValue<string>());

        var differences = new List<string>();
        var expectedRecipes = expected["recipes"]!.AsArray();
        var actualRecipes = actual["recipes"]!.AsArray();
        Assert.Equal(expectedRecipes.Count, actualRecipes.Count);

        for (var r = 0; r < actualRecipes.Count; r++)
        {
            var expectedLines = expectedRecipes[r]!["lines"]!.AsArray();
            var actualLines = actualRecipes[r]!["lines"]!.AsArray();
            Assert.Equal(expectedLines.Count, actualLines.Count);

            for (var l = 0; l < actualLines.Count; l++)
            {
                foreach (var (name, _, _) in Columns)
                {
                    var want = expectedLines[l]!["in"]![name]!.GetValue<string>();
                    var got = actualLines[l]!["in"]![name]!.GetValue<string>();
                    if (want != got)
                    {
                        differences.Add($"{actualRecipes[r]!["title"]} ({name}): {actualLines[l]!["text"]} → \"{got}\", the fixture says \"{want}\"");
                    }
                }
            }
        }

        Assert.Empty(differences);
    }

    [Fact]
    public void Each_direction_is_exercised_and_a_weighed_ingredient_with_no_density_says_so()
    {
        var recipes = SeedRecipes.All();
        Assert.Contains(recipes, recipe => Written(recipe) == MeasuringSystems.Us);
        Assert.Contains(recipes, recipe => Written(recipe) == MeasuringSystems.Metric);

        // Almond flour is weighed and Catalog has no density for it: millilitres, and the line says no weight is known.
        var line = Line("1 cup almond flour", MeasuringSystems.Metric);
        Assert.Equal(("235 ml", "almond flour"), (line!.Amount, line.Rest));
        Assert.Equal([ScaledLineNotes.NoWeight], line.Notes);
    }

    [Theory]
    [InlineData("3 3/4 tbsp milk", null)] // 11 1/4 tsp: under ¼ cup, a spoon stays a spoon
    [InlineData("1 fl oz milk", "2 tbsp")] // under ¼ cup in another unit: said in spoons
    [InlineData("1/4 cup milk", "60 ml")] // ¼ cup exactly: millilitres
    [InlineData("4 tbsp milk", "60 ml")] // 12 tsp is ¼ cup, however it is written
    [InlineData("1/4 cup all-purpose flour", "30 g")] // weighed: 31.25 g
    public void A_quarter_cup_is_where_metric_stops_using_spoons(string text, string? amount) =>
        Assert.Equal(amount, Line(text, MeasuringSystems.Metric)?.Amount);

    [Fact]
    public void A_line_waiting_for_a_person_is_not_converted_and_says_so_only_when_it_is_written_in_the_other_system()
    {
        // Lemon juice is not in the starter catalogue, so these lines wait for a person (PC-145).
        Assert.Equal(ScaledLineStates.NotScaled, Line("1 cup lemon juice", MeasuringSystems.Metric)!.State);
        Assert.Null(Line("2 tbsp lemon juice", MeasuringSystems.Metric));
        Assert.Null(Line("1 cup lemon juice", MeasuringSystems.Us));
    }

    private static RecipeScaledLineServiceModel? Line(string text, string system, int from = 4, int to = 4)
    {
        var parse = Parse(text);
        return RecipeScaler.Line(text, parse, RecipeScaler.Factor(to, from), system, FactsOf(parse));
    }

    private static string Written(SeedRecipe recipe)
    {
        var systems = recipe.Lines.Select(Parse)
            .Where(parse => ParseStatuses.IsTrusted(parse.Status))
            .Select(parse => MeasureConversion.SystemOf(parse.UnitKey))
            .ToList();
        return systems.Count(system => system == MeasuringSystems.Metric) > systems.Count(system => system == MeasuringSystems.Us)
            ? MeasuringSystems.Metric
            : MeasuringSystems.Us;
    }

    private static JsonObject Render()
    {
        var recipes = new JsonArray();

        foreach (var recipe in SeedRecipes.All())
        {
            var lines = new JsonArray();
            foreach (var text in recipe.Lines)
            {
                var parse = Parse(text);
                var shown = new JsonObject();

                foreach (var (name, system, servings) in Columns)
                {
                    // A recipe with no serving count is shown at its own, whatever the column asks.
                    var factor = recipe.Servings is { } own && servings is { } count ? RecipeScaler.Factor(count, own) : Exact.One;
                    shown[name] = Words(RecipeScaler.Line(text, parse, factor, system, FactsOf(parse)), factor != Exact.One);
                }

                lines.Add(new JsonObject { ["text"] = text, ["parse"] = parse.Status, ["in"] = shown });
            }

            recipes.Add(new JsonObject
            {
                ["title"] = recipe.Title,
                ["source"] = recipe.Source,
                ["servings"] = recipe.Servings,
                ["written"] = Written(recipe),
                ["lines"] = lines,
            });
        }

        return new JsonObject
        {
            ["conversions"] = MeasureConversion.Version,
            ["rounding"] = KitchenRounding.Version,
            ["recipes"] = recipes,
        };
    }

    private static string Words(RecipeScaledLineServiceModel? line, bool scaling) => line?.State switch
    {
        null => "as written",
        ScaledLineStates.Scaled => $"{line.Amount} {line.Rest}".TrimEnd()
            + (line.Notes.Count > 0 ? $"  {{{string.Join(", ", line.Notes)}}}" : string.Empty),
        ScaledLineStates.AsWritten => "as written",
        _ => scaling ? "not scaled" : "not converted",
    };

    private static LineParse Parse(string text) =>
        IngredientLineParser.Complete(IngredientLineGrammar.Read(text), Catalogue.Value.Hits);

    private static Domain.Managers.Tags.IngredientMeasureFacts? FactsOf(LineParse parse) =>
        parse.IngredientId is { } id ? Catalogue.Value.Measures.GetValueOrDefault(id) : null;
}
