using Microsoft.Extensions.DependencyInjection;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Recipes.Contracts;
using PantryCooks.Recipes.Domain.Facade;
using PantryCooks.Recipes.Domain.Managers.Recipes;
using PantryCooks.Recipes.Tests.Support;

namespace PantryCooks.Recipes.Tests.Recipes;

/// <summary>
/// A recipe's lines as a shopping list takes them (SL-01, RP.5.2): what the cook's page showed, at its serving count and
/// in its system, and never a name without the amount the page gave it.
/// </summary>
public sealed class ShoppingReadTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    private static async Task<AdminRecipeServiceModel> PublishedAsync(RecipesHost recipes, string slug, params string[] lines)
    {
        var created = await recipes.Editor(facade => facade.CreateAsync(
            new CreateRecipeViewModel(
                Title: "Weeknight traybake",
                Slug: slug,
                Yield: new RecipeYieldViewModel("Serves 4", 4),
                IngredientGroups: [new RecipeIngredientGroupViewModel(Lines: [.. lines.Select(text => new RecipeIngredientLineViewModel(Text: text))])],
                StepGroups: [new RecipeStepGroupViewModel(Steps: [new RecipeStepViewModel(Text: "Roast it.")])]),
            None));
        Assert.True(created.Succeeded, created.Error?.Code);
        var published = await recipes.Editor(facade => facade.PublishAsync(created.Value!.Id, created.Value.Version, None));
        Assert.True(published.Succeeded, published.Error?.Code);
        return published.Value!;
    }

    private static Task<OperationResult<RecipeShoppingV1>> ShoppingAsync(
        RecipesHost recipes, Guid recipeId, int? servings = null, string? units = null) =>
        recipes.Host.InScopeAsync(provider => provider.GetRequiredService<IRecipeShoppingFacade>()
            .ForShoppingAsync(recipeId, servings, units, None));

    [Fact]
    public async Task As_written_each_line_says_its_own_measure_and_what_it_is()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        await recipes.StarterIngredientsAsync();
        var recipe = await PublishedAsync(recipes, "traybake", "2 tbsp olive oil", "1 large onion, finely chopped", "Salt, to taste");

        var read = (await ShoppingAsync(recipes, recipe.Id)).Value!;

        Assert.Equal(("traybake", "Weeknight traybake", 4), (read.Slug, read.Title, read.Servings));
        var oil = read.Lines[0];
        Assert.Equal(("2 tbsp olive oil", "2 tbsp", "olive-oil"), (oil.Shown, oil.Amount, oil.IngredientKey));
        Assert.Equal(new RecipeShoppingQuantityV1("amount", 2, 1, null, null), oil.Quantity);
        Assert.Equal("1", read.Lines[1].Amount);

        // "To taste" is not an amount to buy, and the line says it in its own words.
        Assert.Equal(("Salt, to taste", (string?)null, (RecipeShoppingQuantityV1?)null),
            (read.Lines[2].Shown, read.Lines[2].Amount, read.Lines[2].Quantity));
        Assert.Equal(recipe.IngredientGroups[0].Lines.Select(line => line.Id), read.Lines.Select(line => line.LineId));
    }

    [Fact]
    public async Task Scaled_and_in_metric_it_is_what_the_page_showed_at_that_count()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        await recipes.StarterIngredientsAsync();
        var recipe = await PublishedAsync(recipes, "doubled", "2 tbsp olive oil", "1 large onion, finely chopped");

        var read = (await ShoppingAsync(recipes, recipe.Id, servings: 8)).Value!;
        var page = (await recipes.Public(facade => facade.GetBySlugAsync("doubled", 8, None))).Value!.IngredientGroups[0].Lines;

        Assert.Equal(8, read.Servings);
        Assert.Equal(("1/4 cup olive oil", "1/4 cup", "cup"), (read.Lines[0].Shown, read.Lines[0].Amount, read.Lines[0].Unit));
        Assert.Equal(("2 large onions, finely chopped", "2"), (read.Lines[1].Shown, read.Lines[1].Amount));
        Assert.Equal(page.Select(line => line.Scaled!.Amount), read.Lines.Select(line => line.Amount));

        // In metric, spoons stay spoons, as the page shows them.
        var metric = (await ShoppingAsync(recipes, recipe.Id, units: "metric")).Value!;
        Assert.Equal(("2 tbsp", "1"), (metric.Lines[0].Amount, metric.Lines[1].Amount));
    }

    [Fact]
    public async Task A_line_whose_amount_was_left_as_written_keeps_its_amount_in_its_words()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        await recipes.StarterIngredientsAsync();
        var recipe = await PublishedAsync(recipes, "left-alone", "1 cup plus 2 tbsp olive oil", "1 Tbsp lemon juice", "A pinch of salt");

        var read = (await ShoppingAsync(recipes, recipe.Id, servings: 8)).Value!;

        // Two measures, a line waiting for a person, a pinch: none is scaled, so none has an amount on its own, and the
        // whole of what the author wrote is what the list shows.
        Assert.All(read.Lines, line =>
        {
            Assert.Null(line.Amount);
            Assert.Null(line.Quantity);
        });
        Assert.Equal(["1 cup plus 2 tbsp olive oil", "1 Tbsp lemon juice", "A pinch of salt"], read.Lines.Select(line => line.Shown));
    }

    [Fact]
    public async Task A_plain_count_says_what_it_counts_so_a_list_can_add_two_up()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        await recipes.StarterIngredientsAsync();
        var recipe = await PublishedAsync(
            recipes, "counted", "2 cloves garlic, minced", "3 eggs", "1 (14 oz) can diced tomatoes", "2 tbsp olive oil");

        foreach (var servings in new int?[] { null, 8 })
        {
            var lines = (await ShoppingAsync(recipes, recipe.Id, servings)).Value!.Lines;

            // Cloves count in a word, said in the singular whatever the figure; eggs count themselves.
            Assert.Equal((true, "clove"), (lines[0].PlainCount, lines[0].CountWord));
            Assert.Equal((true, (string?)null), (lines[1].PlainCount, lines[1].CountWord));

            // A can of a size is more than a count, and a tablespoon is a measure: neither is a plain count.
            Assert.False(lines[2].PlainCount);
            Assert.Equal((false, (string?)null), (lines[3].PlainCount, lines[3].CountWord));
        }
    }

    [Fact]
    public async Task An_amount_that_says_more_than_its_figure_and_its_unit_is_kept_in_the_whole_line()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        await recipes.StarterIngredientsAsync();
        var recipe = await PublishedAsync(
            recipes, "sized", "1 (14 oz) can diced tomatoes", "1½ cups all-purpose flour", "1 can (14 oz) diced tomatoes");

        var lines = (await ShoppingAsync(recipes, recipe.Id)).Value!.Lines;

        // The can's size is in the author's words and nowhere in the parse, so "1 can" alone would lose it (RP.5.3): the
        // list is given no amount and shows the whole line, whichever side of the unit the size is written. A figure
        // written another way loses nothing.
        Assert.Equal(("1 (14 oz) can diced tomatoes", (string?)null), (lines[0].Shown, lines[0].Amount));
        Assert.Equal("1 1/2 cups", lines[1].Amount);
        Assert.Equal(("1 can (14 oz) diced tomatoes", (string?)null, false), (lines[2].Shown, lines[2].Amount, lines[2].PlainCount));

        // Scaled, the size stays with the amount or in the whole line, and is never a plain count either way.
        foreach (var scaled in (await ShoppingAsync(recipes, recipe.Id, servings: 8)).Value!.Lines.Where((_, index) => index != 1))
        {
            Assert.False(scaled.PlainCount);
            Assert.Contains("(14 oz)", scaled.Amount ?? scaled.Shown, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task An_unpublished_recipe_is_not_there_and_a_count_out_of_bounds_is_refused()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var draft = await recipes.WithLinesAsync("draft", "2 tbsp olive oil");
        var published = await PublishedAsync(recipes, "bounded", "2 tbsp olive oil");

        Assert.Equal(RecipeErrorCodes.RecipeNotFound, (await ShoppingAsync(recipes, draft.Id)).Error!.Code);
        Assert.Equal(RecipeErrorCodes.RecipeNotFound, (await ShoppingAsync(recipes, Guid.NewGuid())).Error!.Code);
        Assert.Equal(["servings"], (await ShoppingAsync(recipes, published.Id, servings: 0)).Error!.FieldErrors.Keys);
        Assert.Equal(["units"], (await ShoppingAsync(recipes, published.Id, units: "imperial")).Error!.FieldErrors.Keys);
    }
}
