using System.Text.Json.Nodes;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Recipes.Domain.Managers.Recipes;
using PantryCooks.Recipes.Tests.Support;

namespace PantryCooks.Recipes.Tests.Recipes;

/// <summary>
/// A recipe's times, yield, servings and difficulty (RP.1.5, RC-05): what is kept, what is refused, and the one
/// figure the server works out — total time, which is computed and never entered (PC-122, PC-123).
/// </summary>
public class TimesAndYieldTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public async Task A_recipe_keeps_its_times_yield_servings_and_difficulty_and_both_reads_carry_them()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        var created = await CreateAsync(
            recipes,
            "traybake",
            new RecipeTimesViewModel(PrepMinutes: 15, CookMinutes: 45, RestMinutes: 10),
            new RecipeYieldViewModel("One large tray", 4),
            RecipeDifficulties.Medium);

        Assert.True(created.Succeeded, created.Error?.Code);
        var recipe = created.Value!;

        Assert.Equal(new RecipeTimesServiceModel(15, 45, 10, 70), recipe.Times);
        Assert.Equal(new RecipeYieldServiceModel("One large tray", 4), recipe.Yield);
        Assert.Equal(RecipeDifficulties.Medium, recipe.Difficulty);

        // The row holds the three parts and nothing else: there is no total to drift from them.
        Assert.Equal((15, 45, 10, "One large tray", 4, RecipeDifficulties.Medium), await recipes.FactsRowAsync(recipe.Id));

        var published = await recipes.Editor(facade => facade.PublishAsync(recipe.Id, recipe.Version, None));
        Assert.True(published.Succeeded, published.Error?.Code);

        var read = await recipes.Public(facade => facade.GetBySlugAsync("traybake", None));
        Assert.True(read.Succeeded, read.Error?.Code);

        Assert.Equal(new RecipeTimesServiceModel(15, 45, 10, 70), read.Value!.Times);
        Assert.Equal(new RecipeYieldServiceModel("One large tray", 4), read.Value.Yield);
        Assert.Equal(RecipeDifficulties.Medium, read.Value.Difficulty);
    }

    [Fact]
    public async Task A_recipe_that_says_none_of_it_answers_null_rather_than_zeros()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        var created = await CreateAsync(recipes, "plain", times: null, yield: null, difficulty: null);

        Assert.True(created.Succeeded, created.Error?.Code);
        Assert.Null(created.Value!.Times);
        Assert.Null(created.Value.Yield);
        Assert.Null(created.Value.Difficulty);
        Assert.Equal((null, null, null, null, null, null), await recipes.FactsRowAsync(created.Value.Id));
    }

    /// <summary>
    /// Total time is the sum of the parts the author entered, and null only when they entered none (PC-122). A part
    /// left out adds nothing; 0 is an answer and is kept as one.
    /// </summary>
    [Theory]
    [InlineData(20, null, null, 20)]
    [InlineData(null, 30, null, 30)]
    [InlineData(null, null, 480, 480)]
    [InlineData(15, 30, null, 45)]
    [InlineData(10, null, 60, 70)]
    [InlineData(15, 0, null, 15)]
    [InlineData(null, 0, null, 0)]
    [InlineData(0, 0, 0, 0)]
    [InlineData(20, 35, 240, 295)]
    public async Task Total_time_is_the_sum_of_the_parts_entered(int? prep, int? cook, int? rest, int total)
    {
        await using var recipes = await RecipesHost.CreateAsync();

        var created = await CreateAsync(
            recipes, "timed", new RecipeTimesViewModel(prep, cook, rest), yield: null, difficulty: null);

        Assert.True(created.Succeeded, created.Error?.Code);
        Assert.Equal(new RecipeTimesServiceModel(prep, cook, rest, total), created.Value!.Times);
    }

    [Fact]
    public async Task Times_given_as_an_object_with_no_parts_are_no_times()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        var created = await CreateAsync(recipes, "empty-times", new RecipeTimesViewModel(), new RecipeYieldViewModel(), null);

        Assert.True(created.Succeeded, created.Error?.Code);
        Assert.Null(created.Value!.Times);
        Assert.Null(created.Value.Yield);
    }

    [Fact]
    public async Task A_cook_time_of_zero_is_kept_apart_from_one_not_given()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        var noCook = await CreateAsync(recipes, "salad", new RecipeTimesViewModel(PrepMinutes: 10, CookMinutes: 0), null, null);
        var notSaid = await CreateAsync(recipes, "stew", new RecipeTimesViewModel(PrepMinutes: 10), null, null);

        Assert.Equal(0, noCook.Value!.Times!.CookMinutes);
        Assert.Null(notSaid.Value!.Times!.CookMinutes);

        // The same total, and two different recipes: one says it needs no cooking, the other does not say.
        Assert.Equal(10, noCook.Value.Times.TotalMinutes);
        Assert.Equal(10, notSaid.Value.Times.TotalMinutes);
    }

    [Fact]
    public async Task A_total_time_sent_by_the_editor_is_refused_and_nothing_is_written()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        var created = await CreateAsync(
            recipes, "told-total", new RecipeTimesViewModel(PrepMinutes: 10, CookMinutes: 20, TotalMinutes: 30), null, null);

        AssertRefused(created, "times.totalMinutes");
        Assert.Equal(0, await recipes.RecipeCountAsync());

        // Refused even alone, with no parts beside it: total is never entered, whatever else is.
        var alone = await CreateAsync(recipes, "only-total", new RecipeTimesViewModel(TotalMinutes: 30), null, null);
        AssertRefused(alone, "times.totalMinutes");
        Assert.Equal(0, await recipes.RecipeCountAsync());
    }

    [Theory]
    [InlineData("times.prepMinutes", -1)]
    [InlineData("times.cookMinutes", -1)]
    [InlineData("times.restMinutes", -1)]
    [InlineData("times.prepMinutes", RecipeFactLimits.MaxMinutes + 1)]
    [InlineData("times.cookMinutes", RecipeFactLimits.MaxMinutes + 1)]
    [InlineData("times.restMinutes", RecipeFactLimits.MaxMinutes + 1)]
    [InlineData("times.restMinutes", int.MaxValue)]
    public async Task Minutes_outside_their_bounds_are_refused_under_their_own_field(string field, int minutes)
    {
        await using var recipes = await RecipesHost.CreateAsync();

        var times = field switch
        {
            "times.prepMinutes" => new RecipeTimesViewModel(PrepMinutes: minutes),
            "times.cookMinutes" => new RecipeTimesViewModel(CookMinutes: minutes),
            _ => new RecipeTimesViewModel(RestMinutes: minutes),
        };

        var created = await CreateAsync(recipes, "bounded", times, null, null);

        AssertRefused(created, field);
        Assert.Equal(0, await recipes.RecipeCountAsync());
    }

    [Fact]
    public async Task The_bounds_themselves_are_allowed_and_three_parts_at_the_ceiling_still_add_up()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        const int max = RecipeFactLimits.MaxMinutes;

        var created = await CreateAsync(
            recipes,
            "ceiling",
            new RecipeTimesViewModel(max, max, max),
            new RecipeYieldViewModel(new string('a', RecipeFactLimits.YieldText), RecipeFactLimits.MaxServings),
            null);

        Assert.True(created.Succeeded, created.Error?.Code);
        Assert.Equal(new RecipeTimesServiceModel(max, max, max, 3 * max), created.Value!.Times);
        Assert.Equal(RecipeFactLimits.MaxServings, created.Value.Yield!.Servings);

        var floor = await CreateAsync(
            recipes, "floor", new RecipeTimesViewModel(0, 0, 0), new RecipeYieldViewModel(Servings: RecipeFactLimits.MinServings), null);

        Assert.True(floor.Succeeded, floor.Error?.Code);
        Assert.Equal(1, floor.Value!.Yield!.Servings);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(-4)]
    [InlineData(RecipeFactLimits.MaxServings + 1)]
    [InlineData(int.MinValue)]
    public async Task Servings_are_a_positive_whole_number_within_bounds(int servings)
    {
        await using var recipes = await RecipesHost.CreateAsync();

        var created = await CreateAsync(recipes, "servings", null, new RecipeYieldViewModel(Servings: servings), null);

        AssertRefused(created, "yield.servings");
        Assert.Equal(0, await recipes.RecipeCountAsync());
    }

    [Fact]
    public async Task The_yield_wording_is_trimmed_blank_is_none_and_too_long_is_refused()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        var trimmed = await CreateAsync(recipes, "trimmed", null, new RecipeYieldViewModel("  About 24 cookies  ", null), null);
        Assert.Equal(new RecipeYieldServiceModel("About 24 cookies", null), trimmed.Value!.Yield);

        // Blank wording with a count is a count alone; blank wording and no count is no yield at all.
        var countOnly = await CreateAsync(recipes, "count-only", null, new RecipeYieldViewModel("   ", 6), null);
        Assert.Equal(new RecipeYieldServiceModel(null, 6), countOnly.Value!.Yield);

        var blank = await CreateAsync(recipes, "blank", null, new RecipeYieldViewModel("   ", null), null);
        Assert.Null(blank.Value!.Yield);

        // Measured after trimming, as every other text column is.
        var padded = await CreateAsync(
            recipes, "padded", null, new RecipeYieldViewModel("  " + new string('a', RecipeFactLimits.YieldText) + "  "), null);
        Assert.True(padded.Succeeded, padded.Error?.Code);

        var tooLong = await CreateAsync(
            recipes, "too-long", null, new RecipeYieldViewModel(new string('a', RecipeFactLimits.YieldText + 1)), null);
        AssertRefused(tooLong, "yield.text");
    }

    [Theory]
    [InlineData("easy", "easy")]
    [InlineData("medium", "medium")]
    [InlineData("hard", "hard")]
    [InlineData("  hard  ", "hard")]
    [InlineData("   ", null)]
    [InlineData("", null)]
    public async Task Difficulty_is_one_of_the_list_trimmed_and_blank_is_none(string given, string? kept)
    {
        await using var recipes = await RecipesHost.CreateAsync();

        var created = await CreateAsync(recipes, "levelled", null, null, given);

        Assert.True(created.Succeeded, created.Error?.Code);
        Assert.Equal(kept, created.Value!.Difficulty);
    }

    [Theory]
    [InlineData("Easy")]
    [InlineData("EASY")]
    [InlineData("very hard")]
    [InlineData("beginner")]
    [InlineData("3")]
    public async Task A_difficulty_not_on_the_list_is_refused(string given)
    {
        await using var recipes = await RecipesHost.CreateAsync();

        var created = await CreateAsync(recipes, "levelled", null, null, given);

        AssertRefused(created, "difficulty");
        Assert.Equal(0, await recipes.RecipeCountAsync());
    }

    [Fact]
    public async Task Every_problem_with_the_times_yield_difficulty_and_groups_is_answered_at_once()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        var created = await recipes.Editor(facade => facade.CreateAsync(
            new CreateRecipeViewModel(
                "Everything wrong",
                "everything-wrong",
                IngredientGroups: [new RecipeIngredientGroupViewModel(Name: "Sauce"), new RecipeIngredientGroupViewModel(Name: "sauce")],
                Times: new RecipeTimesViewModel(PrepMinutes: -5, TotalMinutes: 40),
                Yield: new RecipeYieldViewModel(Servings: 0),
                Difficulty: "impossible"),
            None));

        Assert.False(created.Succeeded);
        Assert.Equal(RecipeErrorCodes.RecipeInvalid, created.Error!.Code);

        foreach (var field in new[] { "times.prepMinutes", "times.totalMinutes", "yield.servings", "difficulty" })
        {
            Assert.Contains(field, created.Error.FieldErrors.Keys, StringComparer.Ordinal);
        }

        // And the group problem beside them, in the same answer.
        Assert.Contains(created.Error.FieldErrors.Keys, key => key.StartsWith("ingredientGroups", StringComparison.Ordinal));
        Assert.Equal(0, await recipes.RecipeCountAsync());
    }

    [Fact]
    public async Task A_save_replaces_them_and_one_left_out_is_cleared()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        var created = await CreateAsync(
            recipes,
            "replaced",
            new RecipeTimesViewModel(10, 20, 30),
            new RecipeYieldViewModel("Two loaves", 8),
            RecipeDifficulties.Hard);
        var recipe = created.Value!;

        var changed = await recipes.Editor(facade => facade.SaveAsync(
            recipe.Id,
            new SaveRecipeViewModel(
                recipe.Version,
                recipe.Title,
                Times: new RecipeTimesViewModel(PrepMinutes: 5),
                Yield: new RecipeYieldViewModel(Servings: 2),
                Difficulty: RecipeDifficulties.Easy),
            None));

        Assert.True(changed.Succeeded, changed.Error?.Code);

        // Each part the save left out is gone, not kept from before: this is a PUT (PC-126).
        Assert.Equal(new RecipeTimesServiceModel(5, null, null, 5), changed.Value!.Times);
        Assert.Equal(new RecipeYieldServiceModel(null, 2), changed.Value.Yield);
        Assert.Equal(RecipeDifficulties.Easy, changed.Value.Difficulty);

        var cleared = await recipes.Editor(facade => facade.SaveAsync(
            recipe.Id, new SaveRecipeViewModel(changed.Value.Version, recipe.Title), None));

        Assert.True(cleared.Succeeded, cleared.Error?.Code);
        Assert.Null(cleared.Value!.Times);
        Assert.Null(cleared.Value.Yield);
        Assert.Null(cleared.Value.Difficulty);
        Assert.Equal((null, null, null, null, null, null), await recipes.FactsRowAsync(recipe.Id));
    }

    [Fact]
    public async Task A_save_that_sends_back_what_it_was_answered_with_changes_nothing()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        var created = await CreateAsync(
            recipes, "round-trip", new RecipeTimesViewModel(10, 0, null), new RecipeYieldViewModel("A dozen", 12), RecipeDifficulties.Easy);
        var recipe = created.Value!;

        // The answer carries a total; sending the answer's parts back must not carry it, and must not need to.
        var saved = await recipes.SaveGroupsAsync(recipe);

        Assert.True(saved.Succeeded, saved.Error?.Code);
        Assert.Equal(recipe.Times, saved.Value!.Times);
        Assert.Equal(recipe.Yield, saved.Value.Yield);
        Assert.Equal(recipe.Difficulty, saved.Value.Difficulty);
    }

    [Fact]
    public async Task A_refused_save_writes_none_of_it()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        var created = await CreateAsync(
            recipes, "kept", new RecipeTimesViewModel(10, 20, null), new RecipeYieldViewModel("Serves four", 4), RecipeDifficulties.Easy);
        var recipe = created.Value!;
        var before = await recipes.FactsRowAsync(recipe.Id);

        // A good cook time beside a bad serving count: the good one is not written either.
        var refused = await recipes.Editor(facade => facade.SaveAsync(
            recipe.Id,
            new SaveRecipeViewModel(
                recipe.Version,
                recipe.Title,
                Times: new RecipeTimesViewModel(10, 90, null),
                Yield: new RecipeYieldViewModel("Serves four", 0)),
            None));

        AssertRefused(refused, "yield.servings");
        Assert.Equal(before, await recipes.FactsRowAsync(recipe.Id));

        // And a save from an older version writes nothing, however good its figures.
        var first = await recipes.Editor(facade => facade.SaveAsync(
            recipe.Id, new SaveRecipeViewModel(recipe.Version, recipe.Title, Times: new RecipeTimesViewModel(1)), None));
        Assert.True(first.Succeeded, first.Error?.Code);

        var stale = await recipes.Editor(facade => facade.SaveAsync(
            recipe.Id, new SaveRecipeViewModel(recipe.Version, recipe.Title, Times: new RecipeTimesViewModel(99)), None));

        Assert.Equal(RecipeErrorCodes.Stale, stale.Error!.Code);
        Assert.Equal(1, (await recipes.FactsRowAsync(recipe.Id)).Prep);
    }

    [Fact]
    public async Task A_read_through_a_retired_slug_carries_the_same_times_and_yield()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        var created = await CreateAsync(
            recipes, "old-name", new RecipeTimesViewModel(5, 25, null), new RecipeYieldViewModel(Servings: 3), RecipeDifficulties.Easy);
        var published = await recipes.Editor(facade => facade.PublishAsync(created.Value!.Id, created.Value.Version, None));

        // The rename keeps the times, yield and difficulty because it sends them back (RecipesHost.RenameAsync).
        var renamed = await recipes.RenameAsync(published.Value!, "new-name");
        Assert.True(renamed.Succeeded, renamed.Error?.Code);

        var read = await recipes.Public(facade => facade.GetBySlugAsync("old-name", None));

        Assert.Equal("old-name", read.Value!.RedirectedFromSlug);
        Assert.Equal(new RecipeTimesServiceModel(5, 25, null, 30), read.Value.Times);
        Assert.Equal(new RecipeYieldServiceModel(null, 3), read.Value.Yield);
        Assert.Equal(RecipeDifficulties.Easy, read.Value.Difficulty);
    }

    [Fact]
    public async Task A_draft_s_times_are_not_read_publicly()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        await CreateAsync(recipes, "unpublished", new RecipeTimesViewModel(5), new RecipeYieldViewModel(Servings: 2), RecipeDifficulties.Easy);

        var read = await recipes.Public(facade => facade.GetBySlugAsync("unpublished", None));

        Assert.False(read.Succeeded);
        Assert.Equal(RecipeErrorCodes.RecipeNotFound, read.Error!.Code);
    }

    /// <summary>
    /// The limits are the family schema's (PC-121): a recipe PantryCooks keeps always makes a valid
    /// <c>urn:pantrycooks:schema:v1:recipe</c> document. Read from the schema file itself rather than copied, so a
    /// change on either side fails here and is decided in one place.
    /// </summary>
    [Fact]
    public void The_limits_are_the_family_schema_s()
    {
        var schema = JsonNode.Parse(SourceTree.Read(
            "src/Services/Catalog/PantryCooks.Catalog.Schema.Contracts/schemas/v1/recipe.schema.json"))!;

        var minutes = schema["$defs"]!["minutes"]!;
        Assert.Equal(0, (int)minutes["minimum"]!);
        Assert.Equal(RecipeFactLimits.MaxMinutes, (int)minutes["maximum"]!);

        var yield = schema["properties"]!["yield"]!["properties"]!;
        Assert.Equal(RecipeFactLimits.YieldText, (int)yield["text"]!["maxLength"]!);
        Assert.Equal(RecipeFactLimits.MinServings, (int)yield["servings"]!["minimum"]!);
        Assert.Equal(RecipeFactLimits.MaxServings, (int)yield["servings"]!["maximum"]!);

        // The family document carries no total, for the reason this service stores none.
        Assert.Null(schema["properties"]!["times"]!["properties"]!["totalMinutes"]);
    }

    private static Task<OperationResult<AdminRecipeServiceModel>> CreateAsync(
        RecipesHost recipes,
        string slug,
        RecipeTimesViewModel? times,
        RecipeYieldViewModel? yield,
        string? difficulty) =>
        recipes.Editor(facade => facade.CreateAsync(
            new CreateRecipeViewModel(
                "Recipe " + slug, slug, Times: times, Yield: yield, Difficulty: difficulty),
            None));

    private static void AssertRefused<T>(OperationResult<T> result, string field)
    {
        Assert.False(result.Succeeded);
        Assert.Equal(RecipeErrorCodes.RecipeInvalid, result.Error!.Code);
        Assert.Contains(field, result.Error.FieldErrors.Keys, StringComparer.Ordinal);
    }
}
