using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using PantryCooks.BuildingBlocks.Kitchen;
using PantryCooks.Recipes.Domain.Managers.Parsing;
using PantryCooks.Recipes.Domain.Managers.Scaling;
using PantryCooks.Recipes.Tests.Support;

namespace PantryCooks.Recipes.Tests.Scaling;

/// <summary>
/// RP.2.1's verification: every ingredient line of the seed recipes — the three the recipe page's seed publishes
/// (<c>tools/recipe-seed/recipes.mjs</c>, PC-163) and the six a developer's machine is filled with
/// (<see cref="SampleRecipes"/>) — scaled to 1, 2, 3, 4, 6 and 12 servings, parsed against the real starter catalogue
/// as a published recipe's lines are, and held to <c>Fixtures/seed-recipes-scaled.json</c>.
/// </summary>
/// <remarks>
/// <para>
/// The fixture is every figure a cook would read, written out, so a change to the rounding table or the grammar shows
/// as a diff a person reads rather than as a number that quietly moved. Regenerate it with
/// <c>UPDATE_SCALING_FIXTURE=1</c> and read the diff before committing it, as the OpenAPI snapshot is.
/// </para>
/// <para>
/// Each line reads <c>amount rest</c>, with any notes after it in braces; <c>as written</c> for a line with nothing to
/// scale or at the count the recipe already serves; <c>not scaled</c> for one whose amount was left alone, which the
/// page says.
/// </para>
/// </remarks>
public sealed class ScalingFixtureTests
{
    private const string FixturePath = "src/Services/Recipes/PantryCooks.Recipes.Tests/Scaling/Fixtures/seed-recipes-scaled.json";

    private static readonly int[] Counts = [1, 2, 3, 4, 6, 12];

    private static readonly Lazy<StarterCatalogue> Catalogue = new(StarterCatalogue.Load);

    [Fact]
    public void Every_seed_line_at_1_2_3_4_6_and_12_servings_reads_as_the_fixture_says()
    {
        var actual = Render();

        if (Environment.GetEnvironmentVariable("UPDATE_SCALING_FIXTURE") == "1")
        {
            File.WriteAllText(
                Path.Combine(SourceTree.Root.FullName, FixturePath.Replace('/', Path.DirectorySeparatorChar)),
                actual.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping })
                    + Environment.NewLine);
            return;
        }

        var expected = JsonNode.Parse(SourceTree.Read(FixturePath))!;
        Assert.Equal(KitchenRounding.Version, expected["rounding"]!.GetValue<string>());

        var differences = new List<string>();
        var expectedRecipes = expected["recipes"]!.AsArray();
        var actualRecipes = actual["recipes"]!.AsArray();
        Assert.Equal(expectedRecipes.Count, actualRecipes.Count);

        for (var r = 0; r < actualRecipes.Count; r++)
        {
            var title = actualRecipes[r]!["title"]!.GetValue<string>();
            var expectedLines = expectedRecipes[r]!["lines"]!.AsArray();
            var actualLines = actualRecipes[r]!["lines"]!.AsArray();
            Assert.Equal(expectedLines.Count, actualLines.Count);

            for (var l = 0; l < actualLines.Count; l++)
            {
                foreach (var count in Counts.Select(count => count.ToString(System.Globalization.CultureInfo.InvariantCulture)))
                {
                    var want = expectedLines[l]!["at"]![count]!.GetValue<string>();
                    var got = actualLines[l]!["at"]![count]!.GetValue<string>();
                    if (want != got)
                    {
                        differences.Add($"{title} × {count}: {actualLines[l]!["text"]} → \"{got}\", the fixture says \"{want}\"");
                    }
                }
            }
        }

        Assert.Empty(differences);
    }

    [Fact]
    public void The_fixture_holds_every_seed_recipe_and_a_recipe_with_no_serving_count_is_never_scaled()
    {
        var recipes = SeedRecipes.All();

        Assert.Equal(9, recipes.Count);
        Assert.True(recipes.Sum(recipe => recipe.Lines.Count) >= 60, "the seed recipes' lines");

        // The cookies say how many they make, not how many they serve: no stepper, nothing scaled (PC-226).
        var cookies = Assert.Single(recipes, recipe => recipe.Servings is null);
        Assert.Equal("Brown Butter Oat Cookies", cookies.Title);
    }

    [Fact]
    public void No_scaled_seed_line_reads_a_fraction_of_a_count_below_one_half_or_a_unit_below_its_smallest_step()
    {
        foreach (var recipe in SeedRecipes.All().Where(recipe => recipe.Servings is not null))
        {
            foreach (var text in recipe.Lines)
            {
                var parse = Parse(text);
                foreach (var count in Counts.Where(count => count != recipe.Servings))
                {
                    var scaled = RecipeScaler.Scale(text, parse, RecipeScaler.Factor(count, recipe.Servings!.Value));
                    if (scaled.Quantity is not { } quantity)
                    {
                        continue;
                    }

                    var low = quantity.Value ?? quantity.Low!;
                    var value = (decimal)low.Numerator / low.Denominator;
                    var least = scaled.Unit switch
                    {
                        "tsp" => 0.125m,
                        "tbsp" or "fl-oz" => 0.5m,
                        "g" or "ml" => 1m,
                        "kg" or "l" => 0.05m,
                        "cup" or "oz" or "lb" or "pint" or "quart" or "gallon" => 0.25m,
                        _ => 0.5m,
                    };

                    Assert.True(value >= least, $"{text} × {count} servings → {scaled.Amount}");

                    // Counts are halves under three and whole from three: never "0.33 eggs" (CK-01).
                    if (scaled.Unit is null)
                    {
                        Assert.True(low.Denominator is 1 or 2, $"{text} × {count} servings → {scaled.Amount}");
                    }
                }
            }
        }
    }

    /// <summary>What every seed line reads at every count, as the fixture holds it.</summary>
    private static JsonObject Render()
    {
        var recipes = new JsonArray();

        foreach (var recipe in SeedRecipes.All())
        {
            var lines = new JsonArray();
            foreach (var text in recipe.Lines)
            {
                var parse = Parse(text);
                var at = new JsonObject();

                foreach (var count in Counts)
                {
                    at[count.ToString(System.Globalization.CultureInfo.InvariantCulture)] = recipe.Servings is not { } servings || servings == count
                        ? "as written"
                        : Words(RecipeScaler.Scale(text, parse, RecipeScaler.Factor(count, servings)));
                }

                lines.Add(new JsonObject { ["text"] = text, ["parse"] = parse.Status, ["at"] = at });
            }

            recipes.Add(new JsonObject
            {
                ["title"] = recipe.Title,
                ["source"] = recipe.Source,
                ["servings"] = recipe.Servings,
                ["lines"] = lines,
            });
        }

        return new JsonObject { ["rounding"] = KitchenRounding.Version, ["recipes"] = recipes };
    }

    private static string Words(RecipeScaledLineServiceModel line) => line.State switch
    {
        ScaledLineStates.Scaled => $"{line.Amount} {line.Rest}".TrimEnd()
            + (line.Notes.Count > 0 ? $"  {{{string.Join(", ", line.Notes)}}}" : string.Empty),
        ScaledLineStates.AsWritten => "as written",
        _ => "not scaled",
    };

    private static LineParse Parse(string text) =>
        IngredientLineParser.Complete(IngredientLineGrammar.Read(text), Catalogue.Value.Hits);

}
