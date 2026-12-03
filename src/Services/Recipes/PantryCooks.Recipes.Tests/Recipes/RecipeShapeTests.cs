using PantryCooks.Recipes.Domain.Managers.Recipes;
using PantryCooks.Recipes.Tests.Support;

namespace PantryCooks.Recipes.Tests.Recipes;

/// <summary>
/// What a recipe is and is not (RC-01): the fields it keeps, what it refuses, and what publishing changes. The
/// ingredients, steps, times and taxonomy are the prompts that follow (RP.1.3–RP.1.9).
/// </summary>
public class RecipeShapeTests
{
    [Fact]
    public async Task A_recipe_keeps_its_title_summary_and_slug_and_starts_as_a_draft()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        var created = await recipes.Editor(facade => facade.CreateAsync(
            new CreateRecipeViewModel(
                "  Weeknight Chicken Traybake  ", null, "  One tray, one hour, no washing up.  ", null, null),
            CancellationToken.None));

        Assert.True(created.Succeeded, created.Error?.Code);
        var recipe = created.Value!;

        Assert.Equal("Weeknight Chicken Traybake", recipe.Title);
        Assert.Equal("One tray, one hour, no washing up.", recipe.Summary);
        Assert.Equal("weeknight-chicken-traybake", recipe.Slug);

        // Nothing is public until someone publishes it, whoever created it.
        Assert.Equal(RecipeStatuses.Draft, recipe.Status);
        Assert.Null(recipe.PublishedAt);
        Assert.Null(recipe.HeroPicture);
        Assert.Empty(recipe.Gallery);
        Assert.Empty(recipe.RetiredSlugs);
    }

    [Fact]
    public async Task A_recipe_needs_a_title()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        foreach (var title in new[] { null, "", "   " })
        {
            var created = await recipes.Editor(facade => facade.CreateAsync(
                new CreateRecipeViewModel(title, "a-slug", null, null, null), CancellationToken.None));

            Assert.False(created.Succeeded);
            Assert.Equal(RecipeErrorCodes.RecipeInvalid, created.Error!.Code);
            Assert.Contains("title", created.Error.FieldErrors.Keys, StringComparer.Ordinal);
        }
    }

    [Theory]
    [InlineData("title")]
    [InlineData("summary")]
    public async Task Words_longer_than_the_column_that_holds_them_are_refused(string field)
    {
        await using var recipes = await RecipesHost.CreateAsync();

        var limit = field == "title" ? RecipeLengths.Title : RecipeLengths.Summary;
        var tooLong = new string('a', limit + 1);

        var created = await recipes.Editor(facade => facade.CreateAsync(
            new CreateRecipeViewModel(
                field == "title" ? tooLong : "Chicken",
                "a-slug",
                field == "summary" ? tooLong : null,
                null,
                null),
            CancellationToken.None));

        Assert.False(created.Succeeded);
        Assert.Equal(RecipeErrorCodes.RecipeInvalid, created.Error!.Code);
        Assert.Contains(field, created.Error.FieldErrors.Keys, StringComparer.Ordinal);
        Assert.Equal(0, await recipes.RecipeCountAsync());
    }

    [Fact]
    public async Task Publishing_records_when_the_recipe_became_public_and_a_later_change_does_not_move_it()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("Weeknight Chicken Traybake");

        Assert.Equal(RecipeStatuses.Published, recipe.Status);
        var publishedAt = recipe.PublishedAt;
        Assert.NotNull(publishedAt);

        recipes.Host.Clock.Advance(TimeSpan.FromDays(30));

        var renamed = await recipes.RenameAsync(recipe, "sheet-pan-chicken");
        Assert.True(renamed.Succeeded, renamed.Error?.Code);
        Assert.Equal(publishedAt, renamed.Value!.PublishedAt);
        Assert.True(renamed.Value.UpdatedAt > publishedAt);

        // Publishing again settles nothing new: a page shows the date it first became public.
        var again = await recipes.Editor(facade =>
            facade.PublishAsync(renamed.Value.Id, renamed.Value.Version, CancellationToken.None));
        Assert.True(again.Succeeded, again.Error?.Code);
        Assert.Equal(publishedAt, again.Value!.PublishedAt);
    }

    [Fact]
    public async Task A_save_from_an_older_version_is_refused_and_writes_nothing()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("Weeknight Chicken Traybake");

        var first = await recipes.Editor(facade => facade.SaveAsync(
            recipe.Id,
            new SaveRecipeViewModel(recipe.Version, Title: "First Editor's Title"),
            CancellationToken.None));
        Assert.True(first.Succeeded, first.Error?.Code);

        var second = await recipes.Editor(facade => facade.SaveAsync(
            recipe.Id,
            new SaveRecipeViewModel(recipe.Version, Title: "Second Editor's Title"),
            CancellationToken.None));

        Assert.False(second.Succeeded);
        Assert.Equal(RecipeErrorCodes.Stale, second.Error!.Code);

        var read = await recipes.Editor(facade => facade.GetAsync(recipe.Id, CancellationToken.None));
        Assert.Equal("First Editor's Title", read.Value!.Title);
    }

    [Fact]
    public async Task Publishing_from_an_older_version_is_refused()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        var created = await recipes.Editor(facade => facade.CreateAsync(
            new CreateRecipeViewModel("Chicken", null, null, null, null), CancellationToken.None));
        Assert.True(created.Succeeded, created.Error?.Code);

        var saved = await recipes.Editor(facade => facade.SaveAsync(
            created.Value!.Id,
            new SaveRecipeViewModel(created.Value.Version, Title: "Chicken Again"),
            CancellationToken.None));
        Assert.True(saved.Succeeded, saved.Error?.Code);

        var published = await recipes.Editor(facade =>
            facade.PublishAsync(created.Value.Id, created.Value.Version, CancellationToken.None));

        Assert.False(published.Succeeded);
        Assert.Equal(RecipeErrorCodes.Stale, published.Error!.Code);

        var read = await recipes.Editor(facade => facade.GetAsync(created.Value.Id, CancellationToken.None));
        Assert.Equal(RecipeStatuses.Draft, read.Value!.Status);
    }

    [Fact]
    public async Task A_recipe_that_is_not_there_answers_the_same_whichever_way_it_is_asked_for()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        var byId = await recipes.Editor(facade => facade.GetAsync(Guid.CreateVersion7(), CancellationToken.None));
        Assert.Equal(RecipeErrorCodes.RecipeNotFound, byId.Error!.Code);

        var bySlug = await recipes.Public(facade => facade.GetBySlugAsync("no-such-recipe", CancellationToken.None));
        Assert.Equal(RecipeErrorCodes.RecipeNotFound, bySlug.Error!.Code);

        var saved = await recipes.Editor(facade => facade.SaveAsync(
            Guid.CreateVersion7(),
            new SaveRecipeViewModel(0, Title: "Chicken"),
            CancellationToken.None));
        Assert.Equal(RecipeErrorCodes.RecipeNotFound, saved.Error!.Code);
    }

    [Fact]
    public async Task The_public_contract_has_no_video_field_until_media_can_hold_one()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("Weeknight Chicken Traybake");

        var read = await recipes.Public(facade => facade.GetBySlugAsync(recipe.Slug, CancellationToken.None));
        Assert.True(read.Succeeded, read.Error?.Code);

        // The column exists so RP.10.17 adds behaviour rather than a schema change, but the field does not: an
        // optional field added then is a compatible change, while one shipped now — necessarily typed as something,
        // and a video is not a picture — would freeze the wrong shape into the contract.
        var fields = read.Value!.GetType().GetProperties().Select(property => property.Name).ToList();
        Assert.DoesNotContain("Video", fields, StringComparer.Ordinal);
    }

    [Fact]
    public async Task The_editors_list_pages_by_slug_and_filters_by_state()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        foreach (var title in new[] { "Apple Cake", "Bread", "Chicken", "Dal" })
        {
            await recipes.PublishedAsync(title);
        }

        var draft = await recipes.Editor(facade => facade.CreateAsync(
            new CreateRecipeViewModel("Eggs", null, null, null, null), CancellationToken.None));
        Assert.True(draft.Succeeded, draft.Error?.Code);

        var firstPage = await recipes.Editor(facade => facade.ListAsync(null, null, null, 2, CancellationToken.None));
        Assert.True(firstPage.Succeeded, firstPage.Error?.Code);
        Assert.Equal(["apple-cake", "bread"], firstPage.Value!.Items.Select(item => item.Slug));
        Assert.Equal("bread", firstPage.Value.NextCursor);

        var secondPage = await recipes.Editor(facade =>
            facade.ListAsync(null, null, firstPage.Value.NextCursor, 2, CancellationToken.None));
        Assert.Equal(["chicken", "dal"], secondPage.Value!.Items.Select(item => item.Slug));

        var lastPage = await recipes.Editor(facade =>
            facade.ListAsync(null, null, secondPage.Value.NextCursor, 2, CancellationToken.None));
        Assert.Equal(["eggs"], lastPage.Value!.Items.Select(item => item.Slug));
        Assert.Null(lastPage.Value.NextCursor);

        var drafts = await recipes.Editor(facade =>
            facade.ListAsync(null, RecipeStatuses.Draft, null, null, CancellationToken.None));
        Assert.Equal(["eggs"], drafts.Value!.Items.Select(item => item.Slug));

        var matching = await recipes.Editor(facade => facade.ListAsync("read", null, null, null, CancellationToken.None));
        Assert.Equal(["bread"], matching.Value!.Items.Select(item => item.Slug));

        var unknownState = await recipes.Editor(facade =>
            facade.ListAsync(null, "nonsense", null, null, CancellationToken.None));
        Assert.False(unknownState.Succeeded);
        Assert.Equal(RecipeErrorCodes.RecipeInvalid, unknownState.Error!.Code);
    }
}

/// <summary>
/// Publishing a recipe: which states it may be published from, and what a second publish changes (RC-01, and
/// <c>.claude/rules/recipes.md</c>, "Sources and states").
/// </summary>
public class PublishTests
{
    [Fact]
    public async Task Publishing_an_already_published_recipe_changes_nothing_at_all()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("Weeknight Chicken Traybake");

        recipes.Host.Clock.Advance(TimeSpan.FromDays(1));

        var again = await recipes.Editor(facade =>
            facade.PublishAsync(recipe.Id, recipe.Version, CancellationToken.None));

        Assert.True(again.Succeeded, again.Error?.Code);

        // Not the version, and not updatedAt — which a page shows. A publish that wrote nothing must look like one.
        Assert.Equal(recipe.Version, again.Value!.Version);
        Assert.Equal(recipe.UpdatedAt, again.Value.UpdatedAt);
        Assert.Equal(recipe.PublishedAt, again.Value.PublishedAt);
    }

    [Fact]
    public async Task A_retried_publish_is_not_refused_as_stale()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        var created = await recipes.Editor(facade => facade.CreateAsync(
            new CreateRecipeViewModel("Chicken", null, null, null, null), CancellationToken.None));
        Assert.True(created.Succeeded, created.Error?.Code);

        var first = await recipes.Editor(facade =>
            facade.PublishAsync(created.Value!.Id, created.Value.Version, CancellationToken.None));
        Assert.True(first.Succeeded, first.Error?.Code);

        // The same request again, as a client that lost the first answer would send it. It names the version it
        // read, which the first publish bumped — and it is still answered, because there is nothing left to do.
        var retried = await recipes.Editor(facade =>
            facade.PublishAsync(created.Value!.Id, created.Value.Version, CancellationToken.None));

        Assert.True(retried.Succeeded, retried.Error?.Code);
        Assert.Equal(RecipeStatuses.Published, retried.Value!.Status);
    }

    [Theory]
    [InlineData(RecipeStatuses.Hidden)]
    [InlineData(RecipeStatuses.Retired)]
    [InlineData(RecipeStatuses.Submitted)]
    [InlineData(RecipeStatuses.InReview)]
    public async Task A_recipe_in_any_other_state_is_not_published_from_here(string status)
    {
        await using var recipes = await RecipesHost.CreateAsync();

        var created = await recipes.Editor(facade => facade.CreateAsync(
            new CreateRecipeViewModel("Chicken", null, null, null, null), CancellationToken.None));
        Assert.True(created.Succeeded, created.Error?.Code);

        await recipes.ForceStatusAsync(created.Value!.Id, status);

        var read = await recipes.Editor(facade => facade.GetAsync(created.Value.Id, CancellationToken.None));
        var published = await recipes.Editor(facade =>
            facade.PublishAsync(created.Value.Id, read.Value!.Version, CancellationToken.None));

        // Moderation hides and an editor retires; neither is undone by this route, and a submitted or in-review
        // recipe becomes public on Community's decision. None of those states is reachable yet — the gate is here
        // so the prompt that makes one reachable cannot hand this route a way around moderation.
        Assert.False(published.Succeeded);
        Assert.Equal(RecipeErrorCodes.NotPublishable, published.Error!.Code);

        var after = await recipes.Editor(facade => facade.GetAsync(created.Value.Id, CancellationToken.None));
        Assert.Equal(status, after.Value!.Status);
    }

    [Fact]
    public async Task A_stale_save_is_refused_as_stale_even_when_its_body_is_also_wrong()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("Weeknight Chicken Traybake");

        var first = await recipes.Editor(facade => facade.SaveAsync(
            recipe.Id, new SaveRecipeViewModel(recipe.Version, Title: "Taken"), CancellationToken.None));
        Assert.True(first.Succeeded, first.Error?.Code);

        // Both wrong: an old version and a picture that is not there. The version is answered first, because
        // "read it again" is the only advice that helps — being told to wait for a picture would send the editor
        // off on the wrong errand.
        var stale = await recipes.Editor(facade => facade.SaveAsync(
            recipe.Id,
            new SaveRecipeViewModel(recipe.Version, Title: "Second", HeroPictureAssetId: Guid.CreateVersion7()),
            CancellationToken.None));

        Assert.False(stale.Succeeded);
        Assert.Equal(RecipeErrorCodes.Stale, stale.Error!.Code);
    }

    [Fact]
    public async Task A_save_that_omits_the_gallery_clears_it_because_a_put_replaces()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var picture = await recipes.ReadyPictureAsync();
        var recipe = await recipes.PublishedAsync("Chicken", gallery: [picture]);

        Assert.Single(recipe.Gallery);

        var saved = await recipes.Editor(facade => facade.SaveAsync(
            recipe.Id, new SaveRecipeViewModel(recipe.Version, recipe.Title), CancellationToken.None));

        // A PUT replaces: an omitted gallery is a gallery set to nothing, and the same is true of the summary and
        // the hero picture. The slug is the one exception, and the SlugTests say so.
        Assert.True(saved.Succeeded, saved.Error?.Code);
        Assert.Empty(saved.Value!.Gallery);
        Assert.Null(saved.Value.Summary);
        Assert.Equal("chicken", saved.Value.Slug);
    }
}
