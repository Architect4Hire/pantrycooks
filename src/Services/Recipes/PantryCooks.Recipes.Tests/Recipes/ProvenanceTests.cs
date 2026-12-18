using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Recipes.Domain.Managers.Recipes;
using PantryCooks.Recipes.Tests.Support;

namespace PantryCooks.Recipes.Tests.Recipes;

/// <summary>
/// A recipe's author, source and test-kitchen status (RP.1.7, RC-10): who may set each, that an imported or
/// AI-adapted recipe is never public, and what an author's deletion does to the recipes they wrote (PC-134..PC-139).
/// </summary>
public class ProvenanceTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    // ---- Author and source ---------------------------------------------------------------------------------

    [Fact]
    public async Task A_recipe_is_written_by_the_account_that_created_it_and_comes_from_the_editorial_desk()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        var created = await CreateAsync(recipes, "dal");

        Assert.Equal(recipes.EditorAccountId, created.AuthorAccountId);
        Assert.Equal(RecipeSources.Editorial, created.Source);
        Assert.Equal(new RecipeTestKitchenServiceModel(false, null, null), created.TestKitchen);
        Assert.Equal((recipes.EditorAccountId, RecipeSources.Editorial, (DateTimeOffset?)null), Trim(await recipes.ProvenanceRowAsync(created.Id)));
    }

    [Fact]
    public async Task No_request_field_can_name_an_author_a_source_or_a_test_kitchen_mark()
    {
        // The account is the session's and nothing else's (.claude/rules/tenancy.md, "Resolution"); the source is
        // the route's; the mark is the test kitchen's own route. So none of them is a field a create or a save has.
        foreach (var model in new[] { typeof(CreateRecipeViewModel), typeof(SaveRecipeViewModel) })
        {
            Assert.DoesNotContain(model.GetProperties(), property =>
                property.Name.Contains("Author", StringComparison.Ordinal)
                || property.Name.Contains("Account", StringComparison.Ordinal)
                || property.Name.Contains("Source", StringComparison.Ordinal)
                || property.Name.Contains("Test", StringComparison.Ordinal));
        }

        await Task.CompletedTask;
    }

    [Fact]
    public async Task Another_editors_save_does_not_make_them_the_author()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var created = await CreateAsync(recipes, "soup");

        recipes.Caller.SignedIn(Guid.CreateVersion7(), PlatformRoleNames.Editor);
        var saved = await recipes.RenameAsync(created, "winter-soup");

        Assert.True(saved.Succeeded, saved.Error?.Code);
        Assert.Equal(recipes.EditorAccountId, saved.Value!.AuthorAccountId);
        Assert.Equal(RecipeSources.Editorial, saved.Value.Source);
    }

    [Fact]
    public async Task A_visitor_reads_the_source_and_the_test_kitchen_mark_and_never_the_author()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var created = await CreateAsync(recipes, "flatbread");
        await PublishAsync(recipes, created);

        var read = await recipes.Public(facade => facade.GetBySlugAsync("flatbread", None));

        Assert.True(read.Succeeded, read.Error?.Code);
        Assert.Equal(RecipeSources.Editorial, read.Value!.Source);
        Assert.False(read.Value.TestKitchen.Tested);

        // A byline is a profile's (RP.4.3, PC-139). An account id is not one, and a public page never carries one.
        Assert.DoesNotContain(typeof(RecipeServiceModel).GetProperties(), property =>
            property.Name.Contains("Author", StringComparison.Ordinal) || property.Name.Contains("Account", StringComparison.Ordinal));
    }

    // ---- The test kitchen ----------------------------------------------------------------------------------
    //
    // The mark is Editorial's verdict since RP.4.2 (ED-01): there is no route of this service that sets it, and what
    // these cover is what one verdict does to the recipe. Ordering, idempotence and the desk's own read are
    // TestKitchenTests'.

    [Fact]
    public async Task The_test_kitchens_verdict_marks_an_editorial_recipe_and_a_visitor_sees_when_and_what_it_found()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var created = await CreateAsync(recipes, "focaccia");
        var published = await PublishAsync(recipes, created);
        var markedAt = recipes.Host.Clock.UtcNow;

        Assert.Equal(
            TestKitchenApplication.Marked,
            await recipes.ApplyTestedAsync(published.Id, 1, markedAt, "Use a hot tray and do not crowd it."));

        var read = await recipes.Public(facade => facade.GetBySlugAsync("focaccia", None));
        Assert.Equal(
            new RecipeTestKitchenServiceModel(true, markedAt, "Use a hot tray and do not crowd it."),
            read.Value!.TestKitchen);

        // The recipe changed, so an editor holding the old version reads again.
        var editors = await recipes.Editor(facade => facade.GetAsync(published.Id, None));
        Assert.Equal(published.Version + 1, editors.Value!.Version);
    }

    [Fact]
    public async Task A_withdrawn_verdict_takes_the_mark_the_date_and_the_notes_off()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var created = await CreateAsync(recipes, "rye");
        await recipes.MarkTestedAsync(created.Id, notes: "Two proves, not one.");

        Assert.Equal(TestKitchenApplication.Cleared, await recipes.ApplyTestedAsync(created.Id, 2));

        var read = await recipes.Editor(facade => facade.GetAsync(created.Id, None));
        Assert.Equal(new RecipeTestKitchenServiceModel(false, null, null), read.Value!.TestKitchen);
        Assert.Equal((null, null, 2L), await recipes.TestKitchenRowAsync(created.Id));
    }

    [Fact]
    public async Task A_verdict_about_an_unknown_recipe_writes_nothing()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        Assert.Equal(TestKitchenApplication.NothingToDo, await recipes.ApplyTestedAsync(Guid.CreateVersion7()));
    }

    [Theory]
    [InlineData(RecipeSources.Community)]
    [InlineData(RecipeSources.PantryPress)]
    [InlineData(RecipeSources.CreatorPantry)]
    public async Task Only_an_editorial_recipe_is_marked_tested(string source)
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var created = await CreateAsync(recipes, "not-ours");
        await recipes.ForceSourceAsync(created.Id, source);

        // Editorial refuses this to the tester's face too, but the check that counts is the owner's: an id in a
        // message is trusted only because the producer's outbox wrote it, and is still checked here.
        Assert.Equal(TestKitchenApplication.NothingToDo, await recipes.ApplyTestedAsync(created.Id));
        Assert.Equal((null, created.Version), Pick(await recipes.ProvenanceRowAsync(created.Id)));
    }

    // ---- Never public ------------------------------------------------------------------------------------

    [Theory]
    [InlineData(RecipeSources.Imported)]
    [InlineData(RecipeSources.AiAdapted)]
    public async Task A_private_copy_is_not_staffs_to_read_list_publish_or_mark(string source)
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var created = await CreateAsync(recipes, "a-private-copy");
        await recipes.ForceSourceAsync(created.Id, source);

        // One account's own: no platform role reads it (.claude/rules/auth.md), and the answer is the one a recipe
        // that does not exist gets, so staff cannot even learn it is there.
        Assert.Equal(RecipeErrorCodes.RecipeNotFound, (await recipes.Editor(facade => facade.GetAsync(created.Id, None))).Error?.Code);
        Assert.Equal(RecipeErrorCodes.RecipeNotFound, (await recipes.Editor(facade => facade.PublishAsync(created.Id, created.Version, None))).Error?.Code);
        Assert.Equal(TestKitchenApplication.NothingToDo, await recipes.ApplyTestedAsync(created.Id));

        var list = await recipes.Editor(facade => facade.ListAsync(null, null, null, null, None));
        Assert.DoesNotContain(list.Value!.Items, item => item.Id == created.Id);

        Assert.Equal((RecipeStatuses.Draft, (DateTimeOffset?)null), (await StatusAndMarkAsync(recipes, created.Id)));
    }

    [Theory]
    [InlineData(RecipeSources.Imported)]
    [InlineData(RecipeSources.AiAdapted)]
    public async Task A_private_copy_is_not_public_even_when_its_row_claims_to_be_published(string source)
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var published = await PublishAsync(recipes, await CreateAsync(recipes, "leaked"));
        var renamed = (await recipes.RenameAsync(published, "leaked-again")).Value!;

        // What no route can do, written straight to the row: a private copy marked published. Neither the canonical
        // slug nor the retired one that redirects to it answers a visitor (PC-136).
        await recipes.ForceSourceAsync(renamed.Id, source, RecipeStatuses.Published);

        Assert.Equal(RecipeErrorCodes.RecipeNotFound, (await recipes.Public(facade => facade.GetBySlugAsync("leaked-again", None))).Error?.Code);
        Assert.Equal(RecipeErrorCodes.RecipeNotFound, (await recipes.Public(facade => facade.GetBySlugAsync("leaked", None))).Error?.Code);
    }

    [Theory]
    [InlineData(RecipeSources.Community)]
    [InlineData(RecipeSources.PantryPress)]
    [InlineData(RecipeSources.CreatorPantry)]
    public async Task An_editor_cannot_publish_a_community_or_syndicated_recipe_round_moderation(string source)
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var created = await CreateAsync(recipes, "shared");
        await recipes.ForceSourceAsync(created.Id, source);

        var refused = await recipes.Editor(facade => facade.PublishAsync(created.Id, created.Version, None));

        Assert.Equal(RecipeErrorCodes.NotPublishable, refused.Error?.Code);
        Assert.Equal(RecipeErrorCodes.RecipeNotFound, (await recipes.Public(facade => facade.GetBySlugAsync("shared", None))).Error?.Code);
    }

    [Theory]
    [InlineData(RecipeSources.Community)]
    [InlineData(RecipeSources.PantryPress)]
    [InlineData(RecipeSources.CreatorPantry)]
    public async Task A_community_or_syndicated_recipe_that_moderation_published_is_public_with_its_source(string source)
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var created = await CreateAsync(recipes, "moderated");

        // Where Community's ModerationDecided (CM-07) will put it; no route does yet.
        await recipes.ForceSourceAsync(created.Id, source, RecipeStatuses.Published);

        var read = await recipes.Public(facade => facade.GetBySlugAsync("moderated", None));
        Assert.Equal(source, read.Value!.Source);
    }

    // ---- The author's deletion -----------------------------------------------------------------------------

    [Fact]
    public async Task An_authors_deletion_keeps_every_recipe_they_wrote_and_clears_the_byline()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var draft = await CreateAsync(recipes, "their-draft");
        var published = await PublishAsync(recipes, await CreateAsync(recipes, "their-published"));
        var markedAt = recipes.Host.Clock.UtcNow;
        await recipes.MarkTestedAsync(published.Id, notes: "Rest it before slicing.");
        var marked = (await recipes.Editor(facade => facade.GetAsync(published.Id, None))).Value!;

        recipes.Caller.SignedIn(Guid.CreateVersion7(), PlatformRoleNames.Editor);
        var someoneElses = await CreateAsync(recipes, "someone-elses");

        await recipes.EraseAsync(recipes.EditorAccountId);

        var draftRow = await recipes.ProvenanceRowAsync(draft.Id);
        var publishedRow = await recipes.ProvenanceRowAsync(published.Id);

        Assert.Null(draftRow.Author);
        Assert.Null(publishedRow.Author);

        // Only who wrote it goes: the recipe, its source and the test kitchen's mark stay. Its version moves, so an
        // editor holding the old one reads again rather than saving a stale copy.
        Assert.Equal(RecipeSources.Editorial, publishedRow.Source);
        Assert.Equal(markedAt, publishedRow.TestedAt);
        Assert.Equal(draft.Version + 1, draftRow.Version);
        Assert.Equal(marked.Version + 1, publishedRow.Version);

        var read = await recipes.Public(facade => facade.GetBySlugAsync("their-published", None));
        Assert.True(read.Succeeded, read.Error?.Code);
        Assert.True(read.Value!.TestKitchen.Tested);
        Assert.Equal("Rest it before slicing.", read.Value.TestKitchen.Notes);

        // Another account's recipe is not touched.
        Assert.Equal(someoneElses.AuthorAccountId, (await recipes.ProvenanceRowAsync(someoneElses.Id)).Author);
        Assert.Equal(someoneElses.Version, (await recipes.ProvenanceRowAsync(someoneElses.Id)).Version);

        // And Recipes answered Identity, once the byline was gone.
        await recipes.PublishedErasureAnswerAsync(recipes.EditorAccountId.ToString());
    }

    [Theory]
    [InlineData(RecipeSources.Imported)]
    [InlineData(RecipeSources.AiAdapted)]
    public async Task An_authors_deletion_deletes_their_private_copies_with_everything_under_them(string source)
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var line = new RecipeIngredientLineViewModel(Text: "2 tbsp olive oil");
        var created = await recipes.Editor(facade => facade.CreateAsync(
            new CreateRecipeViewModel(
                "Copied soup",
                "copied-soup",
                IngredientGroups: [new RecipeIngredientGroupViewModel(Lines: [line])],
                StepGroups: [new RecipeStepGroupViewModel(Steps: [new RecipeStepViewModel(Text: "Warm the oil.")])]),
            None));
        Assert.True(created.Succeeded, created.Error?.Code);

        // A step that references a line, so the one table whose step side does not cascade has a row to clear.
        var lineId = created.Value!.IngredientGroups[0].Lines[0].Id;
        var saved = await recipes.SaveGroupsAsync(
            created.Value,
            stepGroups: [new RecipeStepGroupViewModel(created.Value.StepGroups[0].Id, Steps: [new RecipeStepViewModel(Text: "Warm the oil.", IngredientLineIds: [lineId])])]);
        Assert.True(saved.Succeeded, saved.Error?.Code);
        Assert.Single(await recipes.ReferenceRowsAsync());

        await recipes.ForceSourceAsync(created.Value.Id, source);
        await recipes.EraseAsync(recipes.EditorAccountId);

        // The account's own copy goes with the account (.claude/rules/tenancy.md), and nothing of it is left.
        Assert.Equal(0, await recipes.RecipeCountAsync());
        Assert.Equal(0, await recipes.LineCountAsync());
        Assert.Equal(0, await recipes.StepCountAsync());
        Assert.Empty(await recipes.ReferenceRowsAsync());
        Assert.Empty(await recipes.SlugsOfAsync(created.Value.Id));
    }

    [Fact]
    public async Task A_recipe_created_by_a_session_that_outlived_its_account_names_no_author()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        // The account is erased; its token is still valid until the gateway next revalidates the session.
        await recipes.EraseAsync(recipes.EditorAccountId);

        var created = await CreateAsync(recipes, "after-the-end");

        Assert.Null(created.AuthorAccountId);
        Assert.Null((await recipes.ProvenanceRowAsync(created.Id)).Author);
    }

    [Fact]
    public async Task A_second_delivery_of_the_deletion_changes_nothing_more()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var created = await CreateAsync(recipes, "once");

        await recipes.EraseAsync(recipes.EditorAccountId);
        var afterFirst = await recipes.ProvenanceRowAsync(created.Id);
        await recipes.EraseAsync(recipes.EditorAccountId);

        Assert.Equal(afterFirst, await recipes.ProvenanceRowAsync(created.Id));
    }

    // ---- Helpers -------------------------------------------------------------------------------------------

    private static async Task<AdminRecipeServiceModel> CreateAsync(RecipesHost recipes, string slug)
    {
        var created = await recipes.Editor(facade => facade.CreateAsync(new CreateRecipeViewModel(TestTerms.Named(slug), slug), None));
        Assert.True(created.Succeeded, created.Error?.Code);
        return created.Value!;
    }

    private static async Task<AdminRecipeServiceModel> PublishAsync(RecipesHost recipes, AdminRecipeServiceModel recipe)
    {
        var published = await recipes.Editor(facade => facade.PublishAsync(recipe.Id, recipe.Version, None));
        Assert.True(published.Succeeded, published.Error?.Code);
        return published.Value!;
    }

    private static (Guid?, string, DateTimeOffset?) Trim((Guid? Author, string Source, DateTimeOffset? TestedAt, int Version) row) =>
        (row.Author, row.Source, row.TestedAt);

    private static Task<(string Status, DateTimeOffset? TestedAt)> StatusAndMarkAsync(RecipesHost recipes, Guid recipeId) =>
        recipes.Host.QueryAsync(async context =>
        {
            var row = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.SingleAsync(
                context.Recipes, recipe => recipe.Id == recipeId);
            return (row.Status, row.TestedAt);
        });

    private static (DateTimeOffset?, int) Pick((Guid? Author, string Source, DateTimeOffset? TestedAt, int Version) row) =>
        (row.TestedAt, row.Version);
}
