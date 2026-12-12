using Microsoft.EntityFrameworkCore;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Recipes.Domain.Managers.Ingredients;
using PantryCooks.Recipes.Domain.Managers.Recipes;
using PantryCooks.Recipes.Domain.Managers.Scaling;
using PantryCooks.Recipes.Tests.Support;
using static PantryCooks.Recipes.Tests.Support.TestIngredients;

namespace PantryCooks.Recipes.Tests.Recipes;

/// <summary>
/// The public read in the other measuring system (RP.2.2, CK-02): Catalog's measures reach the projection, by event and
/// by catch-up at the same version, and a read asked for in a system converts each line by them (PC-234..PC-236).
/// </summary>
public sealed class ConversionReadTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    private static readonly IngredientMeasuresV1 FlourMeasures = new(new IngredientDensityV1(125, 1, "cup", 0.528344m), IngredientMeasures.Weighed);

    private static IngredientChangedV1 Measured(string key, string singular, IngredientMeasuresV1? measures, int version = 1, Guid? id = null) =>
        Ingredient(key, singular, version: version, id: id) with { Measures = measures };

    private static async Task MeasuredIngredientsAsync(RecipesHost recipes)
    {
        foreach (var ingredient in new[]
        {
            Measured("all-purpose-flour", "all-purpose flour", FlourMeasures),
            Measured("milk", "milk", new IngredientMeasuresV1(new IngredientDensityV1(244, 1, "cup", 1.031324m), IngredientMeasures.Poured)),
            Measured("butter", "butter", new IngredientMeasuresV1(new IngredientDensityV1(227, 1, "cup", 0.959473m), IngredientMeasures.ByVolume)),
            Measured("almond-flour", "almond flour", new IngredientMeasuresV1(null, IngredientMeasures.Weighed)),
            Measured("chicken-thigh", "chicken thigh", new IngredientMeasuresV1(null, null)),
            Measured("olive-oil", "olive oil", new IngredientMeasuresV1(null, IngredientMeasures.Poured)),
        })
        {
            Assert.Equal(IngredientApplication.Applied, await recipes.ApplyIngredientAsync(ingredient));
        }
    }

    private static async Task PublishedAsync(RecipesHost recipes, string slug, params string[] lines)
    {
        var created = await recipes.Editor(facade => facade.CreateAsync(
            new CreateRecipeViewModel(
                Title: $"Recipe {slug}",
                Slug: slug,
                Yield: new RecipeYieldViewModel(Servings: 4),
                IngredientGroups: [new RecipeIngredientGroupViewModel(Lines: [.. lines.Select(text => new RecipeIngredientLineViewModel(Text: text))])]),
            None));
        Assert.True(created.Succeeded, created.Error?.Code);
        Assert.True((await recipes.Editor(facade => facade.PublishAsync(created.Value!.Id, created.Value.Version, None))).Succeeded);
    }

    [Fact]
    public async Task A_read_in_metric_weighs_a_weighed_ingredient_and_measures_the_rest_by_volume()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        await MeasuredIngredientsAsync(recipes);
        await PublishedAsync(recipes, "cake", "1 cup all-purpose flour", "1 cup milk", "1/2 cup butter", "1 cup almond flour", "2 tbsp olive oil", "1 lb chicken thigh");

        var read = (await recipes.Public(facade => facade.GetBySlugAsync("cake", null, MeasuringSystems.Metric, None))).Value!;
        var lines = read.IngredientGroups[0].Lines;

        Assert.Equal(new RecipeUnitsServiceModel(MeasuringSystems.Us, MeasuringSystems.Metric, "units-v1"), read.Units);
        Assert.Null(read.Scaling);
        Assert.Equal(("125 g", "all-purpose flour"), (lines[0].Scaled!.Amount, lines[0].Scaled!.Rest));
        Assert.Equal("g", lines[0].Scaled!.Unit);
        Assert.Equal("235 ml", lines[1].Scaled!.Amount); // 236.6 ml: poured, volume to volume
        Assert.Equal("120 ml", lines[2].Scaled!.Amount); // butter is measured by volume (the owner's answer)
        Assert.Equal("235 ml", lines[3].Scaled!.Amount); // weighed, with no density: by volume, and it says so
        Assert.Equal([ScaledLineNotes.NoWeight], lines[3].Scaled!.Notes);
        Assert.Null(lines[4].Scaled); // spoons stay spoons: the author's text is right
        Assert.Equal("455 g", lines[5].Scaled!.Amount); // 453.6 g

        // The author's text and the parse are the recipe as written, in any system.
        Assert.Equal("1 cup all-purpose flour", lines[0].Text);
        Assert.Equal("cup", lines[0].Structure!.Unit);
    }

    [Fact]
    public async Task A_read_in_US_units_turns_a_weight_into_cups_only_for_an_ingredient_a_recipe_measures_by_the_cup()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        await MeasuredIngredientsAsync(recipes);
        await PublishedAsync(recipes, "metric-cake", "250 g all-purpose flour", "500 g chicken thigh", "250 ml milk", "100 g almond flour");

        var read = (await recipes.Public(facade => facade.GetBySlugAsync("metric-cake", null, MeasuringSystems.Us, None))).Value!;
        var lines = read.IngredientGroups[0].Lines;

        Assert.Equal(MeasuringSystems.Metric, read.Units!.Written);
        Assert.Equal("2 cups", lines[0].Scaled!.Amount); // weighed, with a density: cups
        Assert.Equal("1 lb", lines[1].Scaled!.Amount); // unanswered: a weight stays a weight (17.6 oz)
        Assert.Equal("1 cup", lines[2].Scaled!.Amount);
        Assert.Equal("3 1/2 oz", lines[3].Scaled!.Amount); // weighed, no density: a weight stays a weight…
        Assert.Equal([ScaledLineNotes.NoVolume], lines[3].Scaled!.Notes); // …and it says so
        Assert.Empty(lines[1].Scaled!.Notes); // unanswered: a weight is simply a weight
    }

    [Fact]
    public async Task A_read_in_the_written_system_changes_nothing_and_scaling_and_converting_together_do_both()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        await MeasuredIngredientsAsync(recipes);
        await PublishedAsync(recipes, "both", "1 cup all-purpose flour", "1 cup milk");

        var same = (await recipes.Public(facade => facade.GetBySlugAsync("both", null, MeasuringSystems.Us, None))).Value!;
        Assert.All(same.IngredientGroups[0].Lines, line => Assert.Null(line.Scaled));
        Assert.Equal(MeasuringSystems.Us, same.Units!.Asked);

        var doubled = (await recipes.Public(facade => facade.GetBySlugAsync("both", 8, MeasuringSystems.Metric, None))).Value!;
        Assert.Equal(["250 g", "475 ml"], doubled.IngredientGroups[0].Lines.Select(line => line.Scaled!.Amount));

        var asWritten = (await recipes.Public(facade => facade.GetBySlugAsync("both", None))).Value!;
        Assert.Equal(new RecipeUnitsServiceModel(MeasuringSystems.Us, null, "units-v1"), asWritten.Units);
    }

    [Theory]
    [InlineData("Metric")]
    [InlineData("imperial")]
    [InlineData("")]
    public async Task A_system_that_is_not_one_is_refused_under_units(string units)
    {
        await using var recipes = await RecipesHost.CreateAsync();
        await PublishedAsync(recipes, "refused", "1 cup milk");

        var read = await recipes.Public(facade => facade.GetBySlugAsync("refused", null, units, None));

        Assert.Equal(RecipeErrorCodes.RecipeInvalid, read.Error?.Code);
        Assert.Equal(["units"], read.Error!.FieldErrors.Keys);
    }

    [Fact]
    public async Task A_read_in_another_system_is_not_another_view()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        await PublishedAsync(recipes, "viewed", "1 cup milk");

        Assert.True((await recipes.Public(facade => facade.GetBySlugAsync("viewed", None))).Succeeded);
        Assert.True((await recipes.Public(facade => facade.GetBySlugAsync("viewed", null, MeasuringSystems.Metric, None))).Succeeded);

        Assert.Equal(1, await recipes.Host.WriteAnalyticsAsync());
    }

    // ---- The projection ------------------------------------------------------------------------------------

    [Fact]
    public async Task A_row_written_before_measures_takes_them_from_a_later_copy_of_the_same_version()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var id = Guid.CreateVersion7();

        // An older producer's message: no measures at all, so nothing is known.
        Assert.Equal(IngredientApplication.Applied, await recipes.ApplyIngredientAsync(Measured("all-purpose-flour", "flour", null, version: 3, id: id)));
        var before = await recipes.Host.QueryAsync(context => context.Ingredients.SingleAsync(row => row.Id == id));
        Assert.False(before.HasMeasures);

        // The same version with them — the backfill after Catalog learned to publish them — is applied.
        Assert.Equal(IngredientApplication.Applied, await recipes.ApplyIngredientAsync(Measured("all-purpose-flour", "flour", FlourMeasures, version: 3, id: id)));
        var after = await recipes.Host.QueryAsync(context => context.Ingredients.SingleAsync(row => row.Id == id));
        Assert.Equal((true, 125m, 1m, "cup", IngredientMeasures.Weighed), (after.HasMeasures, after.DensityGrams, after.DensityAmount, after.DensityUnit, after.Measure));

        // And once it has them, the same version again is only a repeat.
        Assert.Equal(IngredientApplication.AlreadyCurrent, await recipes.ApplyIngredientAsync(Measured("all-purpose-flour", "flour", FlourMeasures, version: 3, id: id)));
    }

    [Fact]
    public async Task A_measure_or_a_density_that_cannot_be_used_reads_as_unknown_and_never_stops_the_ingredient()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var id = Guid.CreateVersion7();

        var odd = new IngredientMeasuresV1(new IngredientDensityV1(50, 1, "each", 0m), "heavy");
        Assert.Equal(IngredientApplication.Applied, await recipes.ApplyIngredientAsync(Measured("egg", "egg", odd, id: id)));

        var row = await recipes.Host.QueryAsync(context => context.Ingredients.SingleAsync(ingredient => ingredient.Id == id));
        Assert.Equal((true, null, null, null, null), (row.HasMeasures, row.DensityGrams, row.DensityAmount, row.DensityUnit, row.Measure));
    }
}
