using PantryCooks.Recipes.Domain.Managers.Recipes;
using PantryCooks.Recipes.Tests.Support;

namespace PantryCooks.Recipes.Tests.Recipes;

/// <summary>
/// A recipe's slug: how one is taken from a title, what shapes are refused, and what a rename does to the old one
/// (RC-01, <c>.claude/rules/recipes.md</c>, "Model principles").
/// </summary>
public class SlugTests
{
    [Theory]
    [InlineData("Weeknight Chicken Traybake", "weeknight-chicken-traybake")]
    [InlineData("Soupe à l'oignon", "soupe-a-l-oignon")]
    [InlineData("  Spaced   Out  ", "spaced-out")]
    [InlineData("Mum's 30-Minute Dal", "mum-s-30-minute-dal")]
    [InlineData("Crème brûlée", "creme-brulee")]
    [InlineData("Jalapeño Poppers!!!", "jalapeno-poppers")]
    public void A_slug_is_taken_from_a_title_the_same_way_every_time(string title, string expected)
    {
        Assert.Equal(expected, RecipeSlugs.FromTitle(title));

        // Deterministic domain code: the web, the SSR host and the apps must never disagree about a URL.
        Assert.Equal(RecipeSlugs.FromTitle(title), RecipeSlugs.FromTitle(title));
        Assert.True(RecipeSlugs.IsWellFormed(expected));
    }

    [Theory]
    [InlineData("!!!")]
    [InlineData("   ")]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("日本語")]
    public void A_title_with_nothing_a_slug_can_be_made_of_gets_none(string? title) =>
        Assert.Null(RecipeSlugs.FromTitle(title));

    [Theory]
    [InlineData("Chicken")]
    [InlineData("-leading")]
    [InlineData("trailing-")]
    [InlineData("double--hyphen")]
    [InlineData("has space")]
    [InlineData("has_underscore")]
    [InlineData("Uppercase")]
    [InlineData("")]
    public void A_slug_that_is_not_one_is_refused(string slug) => Assert.False(RecipeSlugs.IsWellFormed(slug));

    [Fact]
    public void A_long_title_is_cut_to_the_column_at_a_word_boundary()
    {
        var slug = RecipeSlugs.FromTitle(string.Join(' ', Enumerable.Repeat("chicken", 40)));

        Assert.NotNull(slug);
        Assert.True(slug.Length <= RecipeLengths.Slug);
        Assert.True(RecipeSlugs.IsWellFormed(slug));
        Assert.EndsWith("chicken", slug, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_recipe_is_read_by_its_slug()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        await recipes.PublishedAsync("Weeknight Chicken Traybake");

        var found = await recipes.Public(facade =>
            facade.GetBySlugAsync("weeknight-chicken-traybake", CancellationToken.None));

        Assert.True(found.Succeeded, found.Error?.Code);
        Assert.Equal("Weeknight Chicken Traybake", found.Value!.Title);
        Assert.Null(found.Value.RedirectedFromSlug);
    }

    [Fact]
    public async Task A_renamed_recipe_keeps_its_old_slug_as_a_redirect()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("Weeknight Chicken Traybake");

        var renamed = await recipes.RenameAsync(recipe, "sheet-pan-chicken-traybake");
        Assert.True(renamed.Succeeded, renamed.Error?.Code);
        Assert.Equal("sheet-pan-chicken-traybake", renamed.Value!.Slug);
        Assert.Equal(["weeknight-chicken-traybake"], renamed.Value.RetiredSlugs);

        // The new slug is canonical and says so.
        var canonical = await recipes.Public(facade =>
            facade.GetBySlugAsync("sheet-pan-chicken-traybake", CancellationToken.None));
        Assert.True(canonical.Succeeded, canonical.Error?.Code);
        Assert.Null(canonical.Value!.RedirectedFromSlug);

        // The old slug still answers the same recipe, naming itself, so the page can redirect to the canonical URL.
        var old = await recipes.Public(facade =>
            facade.GetBySlugAsync("weeknight-chicken-traybake", CancellationToken.None));
        Assert.True(old.Succeeded, old.Error?.Code);
        Assert.Equal(recipe.Id, old.Value!.Id);
        Assert.Equal("sheet-pan-chicken-traybake", old.Value.Slug);
        Assert.Equal("weeknight-chicken-traybake", old.Value.RedirectedFromSlug);

        // Exactly one slug of the recipe is current, and the retired one is kept.
        var slugs = await recipes.SlugsOfAsync(recipe.Id);
        Assert.Equal([("sheet-pan-chicken-traybake", true), ("weeknight-chicken-traybake", false)], slugs);
    }

    [Fact]
    public async Task Every_slug_a_recipe_has_ever_had_keeps_redirecting_through_a_second_rename()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("One");

        var second = await recipes.RenameAsync(recipe, "two");
        Assert.True(second.Succeeded, second.Error?.Code);
        var third = await recipes.RenameAsync(second.Value!, "three");
        Assert.True(third.Succeeded, third.Error?.Code);

        foreach (var slug in new[] { "one", "two" })
        {
            var answered = await recipes.Public(facade => facade.GetBySlugAsync(slug, CancellationToken.None));
            Assert.True(answered.Succeeded, answered.Error?.Code);
            Assert.Equal("three", answered.Value!.Slug);
            Assert.Equal(slug, answered.Value.RedirectedFromSlug);
        }
    }

    [Fact]
    public async Task A_slug_another_recipe_has_ever_had_is_refused()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var first = await recipes.PublishedAsync("Weeknight Chicken Traybake");
        var renamed = await recipes.RenameAsync(first, "sheet-pan-chicken");
        Assert.True(renamed.Succeeded, renamed.Error?.Code);

        // The retired slug is not free: the old link still has to lead to the recipe that earned it.
        var taking = await recipes.Editor(facade => facade.CreateAsync(
            new CreateRecipeViewModel("Something Else", "weeknight-chicken-traybake", null, null, null),
            CancellationToken.None));

        Assert.False(taking.Succeeded);
        Assert.Equal(RecipeErrorCodes.SlugTaken, taking.Error!.Code);

        // And neither is the live one.
        var live = await recipes.Editor(facade => facade.CreateAsync(
            new CreateRecipeViewModel("Something Else", "sheet-pan-chicken", null, null, null),
            CancellationToken.None));

        Assert.False(live.Succeeded);
        Assert.Equal(RecipeErrorCodes.SlugTaken, live.Error!.Code);
        Assert.Equal(1, await recipes.RecipeCountAsync());
    }

    [Fact]
    public async Task A_recipe_may_take_back_a_slug_it_had_before()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("Weeknight Chicken Traybake");

        var renamed = await recipes.RenameAsync(recipe, "sheet-pan-chicken");
        Assert.True(renamed.Succeeded, renamed.Error?.Code);

        // The one case a slug is reused: by the recipe that owned it.
        var back = await recipes.RenameAsync(renamed.Value!, "weeknight-chicken-traybake");
        Assert.True(back.Succeeded, back.Error?.Code);
        Assert.Equal("weeknight-chicken-traybake", back.Value!.Slug);
        Assert.Equal(["sheet-pan-chicken"], back.Value.RetiredSlugs);

        var answered = await recipes.Public(facade =>
            facade.GetBySlugAsync("sheet-pan-chicken", CancellationToken.None));
        Assert.Equal("weeknight-chicken-traybake", answered.Value!.Slug);
    }

    [Fact]
    public async Task Saving_without_a_slug_keeps_the_one_the_recipe_has()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("Weeknight Chicken Traybake");

        // A rename is always deliberate, and never a side effect of retitling.
        var saved = await recipes.Editor(facade => facade.SaveAsync(
            recipe.Id,
            new SaveRecipeViewModel(recipe.Version, Title: "A Completely New Title"),
            CancellationToken.None));

        Assert.True(saved.Succeeded, saved.Error?.Code);
        Assert.Equal("weeknight-chicken-traybake", saved.Value!.Slug);
        Assert.Empty(saved.Value.RetiredSlugs);
    }

    [Fact]
    public async Task A_slug_that_is_not_one_cannot_be_read_and_cannot_be_written()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        // A visitor following a mangled link is answered as for a recipe that is not there, not as a bad request:
        // the two answers must not tell a mangled URL from a missing recipe.
        var read = await recipes.Public(facade => facade.GetBySlugAsync("Not A Slug", CancellationToken.None));
        Assert.False(read.Succeeded);
        Assert.Equal(RecipeErrorCodes.RecipeNotFound, read.Error!.Code);

        var written = await recipes.Editor(facade => facade.CreateAsync(
            new CreateRecipeViewModel("Chicken", "not a slug", null, null, null), CancellationToken.None));
        Assert.False(written.Succeeded);
        Assert.Equal(RecipeErrorCodes.RecipeInvalid, written.Error!.Code);
    }

    [Fact]
    public async Task A_slug_is_read_and_written_in_lower_case()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        var created = await recipes.Editor(facade => facade.CreateAsync(
            new CreateRecipeViewModel("Chicken", "  Weeknight-Chicken  ", null, null, null), CancellationToken.None));

        Assert.True(created.Succeeded, created.Error?.Code);
        Assert.Equal("weeknight-chicken", created.Value!.Slug);

        var published = await recipes.Editor(facade =>
            facade.PublishAsync(created.Value.Id, created.Value.Version, CancellationToken.None));
        Assert.True(published.Succeeded, published.Error?.Code);

        var found = await recipes.Public(facade => facade.GetBySlugAsync("WEEKNIGHT-CHICKEN", CancellationToken.None));
        Assert.True(found.Succeeded, found.Error?.Code);
    }
}

/// <summary>
/// Two writes choosing one slug at the same instant. The check before the write cannot settle it — both read the
/// slug as free — so the unique key does, and the loser is told what happened rather than handed a fault.
/// </summary>
public class SlugRaceTests
{
    [Fact]
    public async Task Two_creates_choosing_one_slug_leave_one_recipe_and_one_refusal()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        var attempts = await Task.WhenAll(
            Enumerable.Range(0, 2).Select(attempt => recipes.Editor(facade => facade.CreateAsync(
                new CreateRecipeViewModel($"Attempt {attempt}", "one-slug", null, null, null),
                CancellationToken.None))));

        Assert.Equal(1, attempts.Count(attempt => attempt.Succeeded));
        Assert.Equal(1, await recipes.RecipeCountAsync());

        var refused = Assert.Single(attempts, attempt => !attempt.Succeeded);

        // Not a 500. The slug is taken, which is exactly what the sequential case is told.
        Assert.Equal(RecipeErrorCodes.SlugTaken, refused.Error!.Code);
    }

    [Fact]
    public async Task Two_renames_onto_one_slug_leave_one_holding_it()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var first = await recipes.PublishedAsync("First", "first");
        var second = await recipes.PublishedAsync("Second", "second");

        var attempts = await Task.WhenAll(
            recipes.RenameAsync(first, "wanted-by-both"),
            recipes.RenameAsync(second, "wanted-by-both"));

        Assert.Equal(1, attempts.Count(attempt => attempt.Succeeded));
        Assert.Equal(
            RecipeErrorCodes.SlugTaken,
            Assert.Single(attempts, attempt => !attempt.Succeeded).Error!.Code);

        var holder = await recipes.Public(facade => facade.GetBySlugAsync("wanted-by-both", CancellationToken.None));
        Assert.True(holder.Succeeded, holder.Error?.Code);

        // The one that lost kept its own slug, and nothing of its rename was written.
        var loser = holder.Value!.Id == first.Id ? second : first;
        var untouched = await recipes.Editor(facade => facade.GetAsync(loser.Id, CancellationToken.None));
        Assert.Equal(loser.Slug, untouched.Value!.Slug);
        Assert.Empty(untouched.Value.RetiredSlugs);
    }
}
