using System.Text.Json;
using PantryCooks.Recipes.Domain.Managers.Recipes;
using PantryCooks.Recipes.Domain.Managers.Scaling;
using PantryCooks.Recipes.Tests.Support;

namespace PantryCooks.Recipes.Tests.Recipes;

/// <summary>
/// The public read scaled to a serving count (RP.2.1, CK-01): the lines carry what a cook reads at that count, and
/// nothing else about the recipe moves (PC-231, PC-232).
/// </summary>
public sealed class ScalingReadTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    private static string Json<T>(T value) => JsonSerializer.Serialize(value);

    private static async Task<AdminRecipeServiceModel> PublishedAsync(
        RecipesHost recipes, string slug, int? servings, params string[] lines)
    {
        var created = await recipes.Editor(facade => facade.CreateAsync(
            new CreateRecipeViewModel(
                Title: $"Recipe {slug}",
                Slug: slug,
                Times: new RecipeTimesViewModel(PrepMinutes: 10, CookMinutes: 20),
                Yield: new RecipeYieldViewModel("Serves 4", servings),
                IngredientGroups: [new RecipeIngredientGroupViewModel(Lines: [.. lines.Select(text => new RecipeIngredientLineViewModel(Text: text))])],
                StepGroups: [new RecipeStepGroupViewModel(Steps: [new RecipeStepViewModel(Text: "Cook it all with the 2 tablespoons of oil.", TimerSeconds: 600)])]),
            None));
        Assert.True(created.Succeeded, created.Error?.Code);

        var published = await recipes.Editor(facade => facade.PublishAsync(created.Value!.Id, created.Value.Version, None));
        Assert.True(published.Succeeded, published.Error?.Code);
        return published.Value!;
    }

    [Fact]
    public async Task A_read_at_another_serving_count_scales_every_line_and_leaves_the_author_s_text_and_the_rest_of_the_recipe_alone()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        await recipes.StarterIngredientsAsync();
        await PublishedAsync(recipes, "traybake", 4, "2 tbsp olive oil", "1 large onion, finely chopped", "Salt, to taste", "1 Tbsp lemon juice");

        var asWritten = (await recipes.Public(facade => facade.GetBySlugAsync("traybake", None))).Value!;
        var read = await recipes.Public(facade => facade.GetBySlugAsync("traybake", 8, None));
        Assert.True(read.Succeeded, read.Error?.Code);
        var scaled = read.Value!;

        Assert.Equal(new RecipeScalingServiceModel(8, 4, new RecipeRationalServiceModel(2, 1), "kitchen-v2"), scaled.Scaling);

        var lines = scaled.IngredientGroups[0].Lines;
        Assert.Equal(("1/4 cup", "olive oil"), (lines[0].Scaled!.Amount, lines[0].Scaled!.Rest));
        Assert.Equal(("2", "large onions, finely chopped"), (lines[1].Scaled!.Amount, lines[1].Scaled!.Rest));
        Assert.Equal(ScaledLineStates.AsWritten, lines[2].Scaled!.State);
        Assert.Equal(ScaledLineStates.NotScaled, lines[3].Scaled!.State); // waiting for a person (PC-145)

        // The author's text and the parse's structure are the recipe as written, at any count.
        Assert.Equal(
            asWritten.IngredientGroups[0].Lines.Select(line => (line.Text, line.Structure)),
            lines.Select(line => (line.Text, line.Structure)));

        // Only the lines move: the method, the times and the yield are as written, and so is everything else.
        Assert.Equal(Json(asWritten.StepGroups), Json(scaled.StepGroups));
        Assert.Equal(Json(asWritten.Times), Json(scaled.Times));
        Assert.Equal(Json(asWritten.Yield), Json(scaled.Yield));
        Assert.Equal(Json(asWritten.Tags), Json(scaled.Tags));
        Assert.Null(asWritten.Scaling);
        Assert.All(asWritten.IngredientGroups[0].Lines, line => Assert.Null(line.Scaled));
    }

    [Fact]
    public async Task The_count_the_recipe_already_serves_is_not_rounded_at_all()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        await recipes.StarterIngredientsAsync();
        await PublishedAsync(recipes, "as-is", 4, "1 1/2 lb chicken thighs", "2 tbsp olive oil");

        var read = (await recipes.Public(facade => facade.GetBySlugAsync("as-is", 4, None))).Value!;

        Assert.Equal(new RecipeScalingServiceModel(4, 4, new RecipeRationalServiceModel(1, 1), "kitchen-v2"), read.Scaling);
        Assert.All(read.IngredientGroups[0].Lines, line => Assert.Null(line.Scaled));
    }

    [Fact]
    public async Task A_recipe_that_does_not_say_how_many_it_serves_is_answered_as_written()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        await recipes.StarterIngredientsAsync();
        await PublishedAsync(recipes, "cookies", servings: null, "1/2 cup unsalted butter", "1 large egg");

        var read = await recipes.Public(facade => facade.GetBySlugAsync("cookies", 12, None));

        Assert.True(read.Succeeded, read.Error?.Code);
        Assert.Null(read.Value!.Scaling);
        Assert.All(read.Value.IngredientGroups[0].Lines, line => Assert.Null(line.Scaled));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-4)]
    [InlineData(101)]
    [InlineData(int.MaxValue)]
    public async Task A_count_outside_one_to_a_hundred_is_refused_under_servings(int servings)
    {
        await using var recipes = await RecipesHost.CreateAsync();
        await PublishedAsync(recipes, "bounded", 4, "2 tbsp olive oil");

        var read = await recipes.Public(facade => facade.GetBySlugAsync("bounded", servings, None));

        Assert.False(read.Succeeded);
        Assert.Equal(RecipeErrorCodes.RecipeInvalid, read.Error!.Code);
        Assert.Equal(["servings"], read.Error.FieldErrors.Keys);
    }

    [Theory]
    [InlineData(ScalingLimits.MinServings)]
    [InlineData(ScalingLimits.MaxServings)]
    public async Task The_bounds_themselves_are_allowed(int servings)
    {
        await using var recipes = await RecipesHost.CreateAsync();
        await recipes.StarterIngredientsAsync();
        await PublishedAsync(recipes, "edges", 4, "2 tbsp olive oil");

        var read = await recipes.Public(facade => facade.GetBySlugAsync("edges", servings, None));

        Assert.True(read.Succeeded, read.Error?.Code);
        Assert.Equal(servings, read.Value!.Scaling!.Servings);
        Assert.Equal(ScaledLineStates.Scaled, read.Value.IngredientGroups[0].Lines[0].Scaled!.State);
    }

    [Fact]
    public async Task A_draft_scaled_answers_exactly_as_a_recipe_that_does_not_exist()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        await recipes.WithLinesAsync("being-written", "2 tbsp olive oil");

        var draft = await recipes.Public(facade => facade.GetBySlugAsync("being-written", 8, None));
        var missing = await recipes.Public(facade => facade.GetBySlugAsync("no-such-recipe", 8, None));

        Assert.Equal(RecipeErrorCodes.RecipeNotFound, draft.Error?.Code);
        Assert.Equal(missing.Error, draft.Error);
    }

    [Fact]
    public async Task A_retired_slug_read_scaled_is_scaled_and_still_names_the_slug_it_was_asked_by()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        await recipes.StarterIngredientsAsync();
        var recipe = await PublishedAsync(recipes, "old-name", 4, "2 tbsp olive oil");
        var renamed = await recipes.Editor(facade => facade.SaveAsync(
            recipe.Id,
            new SaveRecipeViewModel(
                recipe.Version,
                recipe.Title,
                "new-name",
                Times: new RecipeTimesViewModel(PrepMinutes: 10, CookMinutes: 20),
                Yield: new RecipeYieldViewModel("Serves 4", 4)),
            None));
        Assert.True(renamed.Succeeded, renamed.Error?.Code);

        var read = (await recipes.Public(facade => facade.GetBySlugAsync("old-name", 2, None))).Value!;

        Assert.Equal(("new-name", "old-name"), (read.Slug, read.RedirectedFromSlug));
        Assert.Equal("1 tbsp", read.IngredientGroups[0].Lines[0].Scaled!.Amount);
    }

    [Fact]
    public async Task A_read_at_the_recipe_s_own_count_is_not_a_view_either()
    {
        // The stepper asks for the recipe's own count when it comes back to it, rather than reading as written, so
        // that press is not counted; the page drops `?servings=` at that count, so no link of its own carries it.
        await using var recipes = await RecipesHost.CreateAsync();
        await PublishedAsync(recipes, "own-count", 4, "2 tbsp olive oil");

        Assert.True((await recipes.Public(facade => facade.GetBySlugAsync("own-count", 4, None))).Succeeded);

        Assert.Equal(0, await recipes.Host.WriteAnalyticsAsync());
    }

    [Fact]
    public async Task A_scaled_read_is_not_another_view_of_the_recipe()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        await PublishedAsync(recipes, "viewed", 4, "2 tbsp olive oil");

        Assert.True((await recipes.Public(facade => facade.GetBySlugAsync("viewed", None))).Succeeded);
        foreach (var servings in new[] { 5, 6, 7, 8 })
        {
            Assert.True((await recipes.Public(facade => facade.GetBySlugAsync("viewed", servings, None))).Succeeded);
        }

        // One page served; four presses of the stepper on it (PC-232).
        Assert.Equal(1, await recipes.Host.WriteAnalyticsAsync());
    }

    [Fact]
    public void The_page_s_serving_bounds_are_the_server_s()
    {
        // The web page keeps a count the server would refuse out of the address (`servingsParam`); the two must agree.
        var service = SourceTree.Read("src/web/src/app/services/recipes-api.service.ts");

        Assert.Contains($"export const MIN_SERVINGS = {ScalingLimits.MinServings};", service, StringComparison.Ordinal);
        Assert.Contains($"export const MAX_SERVINGS = {ScalingLimits.MaxServings};", service, StringComparison.Ordinal);
    }
}
