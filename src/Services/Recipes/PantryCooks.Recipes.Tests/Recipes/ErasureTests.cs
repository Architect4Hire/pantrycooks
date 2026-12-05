using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Recipes.Domain.Managers.Recipes;
using PantryCooks.Recipes.Tests.Support;

namespace PantryCooks.Recipes.Tests.Recipes;

/// <summary>
/// Recipes' part of an account's deletion (PC-53, PC-101). The projection of a picture carries the uploader's own
/// description of it and the credit they asked for, and a recipe page serves both — so when the account goes, they
/// go, and the recipes that showed the picture stop showing it.
/// </summary>
public class ErasureTests
{
    private static readonly Guid Ada = Guid.Parse("0193a6c0-0000-7000-8000-00000000aaaa");
    private static readonly Guid Sam = Guid.Parse("0193a6c0-0000-7000-8000-00000000bbbb");

    [Fact]
    public async Task Erasing_an_account_takes_its_pictures_and_their_words()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var picture = await recipes.ReadyPictureAsync("A tray of roast chicken.", ownerAccountId: Ada);

        Assert.Equal(1, await recipes.PictureCountAsync());
        Assert.True(await recipes.RenditionCountAsync(picture) > 0);

        Assert.Equal(1, await recipes.EraseAsync(Ada));

        Assert.Equal(0, await recipes.PictureCountAsync());
        Assert.Equal(0, await recipes.RenditionCountAsync(picture));
    }

    [Fact]
    public async Task A_published_recipe_stops_showing_a_deleted_accounts_photograph()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        var hero = await recipes.ReadyPictureAsync("A tray of roast chicken.", ownerAccountId: Ada);
        var gallery = await recipes.ReadyPictureAsync("The traybake on the table.", ownerAccountId: Ada);
        var someoneElses = await recipes.ReadyPictureAsync("A bowl of dal.", ownerAccountId: Sam);

        var recipe = await recipes.PublishedAsync(
            "Weeknight Chicken Traybake", heroPictureAssetId: hero, gallery: [gallery, someoneElses]);

        recipes.Host.Clock.Advance(TimeSpan.FromDays(1));
        Assert.Equal(2, await recipes.EraseAsync(Ada));

        var read = await recipes.Public(facade => facade.GetBySlugAsync(recipe.Slug, CancellationToken.None));
        Assert.True(read.Succeeded, read.Error?.Code);

        // The recipe is still published — it is public content, and a photographer's deletion is not its retraction.
        // What it shows is what is left.
        Assert.Null(read.Value!.HeroPicture);
        Assert.Equal([someoneElses], read.Value.Gallery.Select(picture => picture.AssetId));

        // And the page says so: what a recipe shows has changed, so a cache and a sitemap can see that it has.
        Assert.True(read.Value.UpdatedAt > recipe.UpdatedAt);
    }

    [Fact]
    public async Task An_editor_holding_the_old_version_is_told_to_read_again_rather_than_saving_the_picture_back()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var hero = await recipes.ReadyPictureAsync(ownerAccountId: Ada);
        var recipe = await recipes.PublishedAsync("Chicken", heroPictureAssetId: hero);

        await recipes.EraseAsync(Ada);

        var saved = await recipes.Editor(facade => facade.SaveAsync(
            recipe.Id,
            new SaveRecipeViewModel(recipe.Version, recipe.Title, HeroPictureAssetId: hero),
            CancellationToken.None));

        Assert.False(saved.Succeeded);
        Assert.Equal(RecipeErrorCodes.Stale, saved.Error!.Code);

        // And even from the current version it cannot come back: the picture is not in the projection any more.
        var current = await recipes.Editor(facade => facade.GetAsync(recipe.Id, CancellationToken.None));
        var again = await recipes.Editor(facade => facade.SaveAsync(
            recipe.Id,
            new SaveRecipeViewModel(current.Value!.Version, recipe.Title, HeroPictureAssetId: hero),
            CancellationToken.None));

        Assert.Equal(RecipeErrorCodes.PictureNotReady, again.Error!.Code);
    }

    [Fact]
    public async Task Another_accounts_pictures_are_untouched()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        var adas = await recipes.ReadyPictureAsync("Ada's photograph.", ownerAccountId: Ada);
        var sams = await recipes.ReadyPictureAsync("Sam's photograph.", ownerAccountId: Sam);

        var adasRecipe = await recipes.PublishedAsync("Ada's", "adas-recipe", heroPictureAssetId: adas);
        var samsRecipe = await recipes.PublishedAsync("Sam's", "sams-recipe", heroPictureAssetId: sams);

        Assert.Equal(1, await recipes.EraseAsync(Ada));

        var ada = await recipes.Public(facade => facade.GetBySlugAsync(adasRecipe.Slug, CancellationToken.None));
        var sam = await recipes.Public(facade => facade.GetBySlugAsync(samsRecipe.Slug, CancellationToken.None));

        Assert.Null(ada.Value!.HeroPicture);
        Assert.Equal(sams, sam.Value!.HeroPicture!.AssetId);
        Assert.Equal("Sam's photograph.", sam.Value.HeroPicture.AltText);
        Assert.Equal(1, await recipes.PictureCountAsync());
    }

    [Fact]
    public async Task An_account_with_no_pictures_still_answers()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        // Identity is owed a reply from every participating service, and "nothing to erase" is a complete answer.
        Assert.Equal(0, await recipes.EraseAsync(Ada));

        var answer = await recipes.PublishedErasureAnswerAsync(Ada.ToString());
        Assert.Equal(Ada.ToString(), answer.AccountId);
    }

    [Fact]
    public async Task The_answer_names_the_account_and_when_it_was_erased()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        await recipes.ReadyPictureAsync(ownerAccountId: Ada);

        await recipes.EraseAsync(Ada);

        var answer = await recipes.PublishedErasureAnswerAsync(Ada.ToString());

        Assert.Equal(Ada.ToString(), answer.AccountId);
        Assert.Equal(recipes.Host.Clock.UtcNow, answer.ErasedAt);
    }

    [Fact]
    public async Task A_picture_that_arrives_after_the_erasure_is_not_projected()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        await recipes.EraseAsync(Ada);

        // Identity's deletion reaches Recipes and Media independently, and Media publishes a picture from its
        // worker, so one of the erased account's can still be delivered afterwards. The tombstone refuses it.
        var late = TestPictures.Ready(Guid.CreateVersion7(), ownerAccountId: Ada);
        Assert.False(await recipes.ApplyPictureAsync(late));

        Assert.Equal(0, await recipes.PictureCountAsync());
        Assert.Equal(0, await recipes.RenditionCountAsync(late.AssetId));

        // Delivered through the consumer host it is completed, not retried for ever: there is nothing to do.
        var delivered = await recipes.DeliverPictureAsync(TestPictures.Ready(Guid.CreateVersion7(), ownerAccountId: Ada));
        Assert.Equal(DeliveryKind.Completed, delivered.Kind);
        Assert.Equal(0, await recipes.PictureCountAsync());
    }

    [Fact]
    public async Task A_picture_that_arrives_during_the_erasure_is_swept_before_recipes_answers()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        await recipes.ReadyPictureAsync(ownerAccountId: Ada);

        // A picture that passed its own tombstone check a moment before the erasure began, written behind the check
        // as that request would have written it. The erasure sweeps again before answering, so it goes too.
        await recipes.ProjectBehindTheTombstoneAsync(Ada);
        Assert.Equal(2, await recipes.PictureCountAsync());

        Assert.Equal(2, await recipes.EraseAsync(Ada));
        Assert.Equal(0, await recipes.PictureCountAsync());

        _ = await recipes.PublishedErasureAnswerAsync(Ada.ToString());
    }

    [Fact]
    public async Task Erasing_twice_answers_twice_and_leaves_one_tombstone()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        await recipes.ReadyPictureAsync(ownerAccountId: Ada);

        Assert.Equal(1, await recipes.EraseAsync(Ada));
        Assert.Equal(0, await recipes.EraseAsync(Ada));

        Assert.Equal(1, await recipes.TombstoneCountAsync());
    }

    [Fact]
    public async Task An_account_id_that_is_not_one_is_refused()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        await Assert.ThrowsAsync<ArgumentException>(() => recipes.EraseAsync("not-an-account"));
    }

    [Fact]
    public async Task An_erasure_leaves_a_recipes_groups_alone_and_makes_an_editors_group_save_stale()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var hero = await recipes.ReadyPictureAsync("A tray of roast chicken.", ownerAccountId: Ada);

        var recipe = await recipes.PublishedAsync(
            "Weeknight Chicken Traybake",
            heroPictureAssetId: hero,
            ingredientGroups: ["For the traybake", "For the dressing"]);

        var before = await recipes.IngredientGroupRowsAsync(recipe.Id);

        Assert.Equal(1, await recipes.EraseAsync(Ada));

        // A photographer's deletion is about the photograph. The grouping of the recipe's ingredients is the
        // recipe's own (RecipesAccountData lists both group tables as not account data), so not a row of it moves.
        Assert.Equal(before, await recipes.IngredientGroupRowsAsync(recipe.Id));

        // But the recipe's version did move, because what the page shows changed — so an editor who was part way
        // through regrouping it is told to read again rather than saving the picture back with the groups.
        var saved = await recipes.SaveGroupsAsync(
            recipe,
            ingredientGroups: [new RecipeIngredientGroupViewModel(before[0].Id, "For the traybake")],
            version: recipe.Version);

        Assert.False(saved.Succeeded);
        Assert.Equal(RecipeErrorCodes.Stale, saved.Error!.Code);
        Assert.Equal(before, await recipes.IngredientGroupRowsAsync(recipe.Id));
    }

    [Fact]
    public async Task One_erased_picture_comes_off_every_place_it_was_shown_in_every_recipe()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var picture = await recipes.ReadyPictureAsync("A tray of roast chicken.", ownerAccountId: Ada);

        // The same photograph as one recipe's hero, in another's gallery, and on a step of each: one picture, four
        // places, two recipes (PC-119).
        var first = await recipes.PublishedAsync("Traybake", "traybake", heroPictureAssetId: picture);
        var second = await recipes.PublishedAsync("Lasagne", "lasagne", gallery: [picture]);

        foreach (var recipe in new[] { first, second })
        {
            var saved = await recipes.SaveGroupsAsync(recipe, stepGroups:
            [
                new RecipeStepGroupViewModel(recipe.StepGroups[0].Id, Steps:
                    [new RecipeStepViewModel(Text: "Into the oven.", PictureAssetId: picture)]),
            ]);

            Assert.True(saved.Succeeded, saved.Error?.Code);
        }

        var versionsBefore = await Task.WhenAll(new[] { first, second }.Select(VersionOfAsync));

        // One picture erased, however many rows named it.
        Assert.Equal(1, await recipes.EraseAsync(Ada));
        Assert.Equal(0, await recipes.PictureCountAsync());

        Assert.Null(Assert.Single(await recipes.StepRowsAsync(first.Id)).PictureAssetId);
        Assert.Null(Assert.Single(await recipes.StepRowsAsync(second.Id)).PictureAssetId);
        Assert.Equal(0, await recipes.GalleryCountAsync());

        var read = await recipes.Public(facade => facade.GetBySlugAsync("traybake", CancellationToken.None));
        Assert.True(read.Succeeded, read.Error?.Code);
        Assert.Null(read.Value!.HeroPicture);
        Assert.Null(Assert.Single(read.Value.StepGroups[0].Steps).Picture);

        // Both recipes moved on, because what each of them shows changed.
        var versionsAfter = await Task.WhenAll(new[] { first, second }.Select(VersionOfAsync));
        Assert.True(versionsAfter[0] > versionsBefore[0]);
        Assert.True(versionsAfter[1] > versionsBefore[1]);

        // And a step cannot be given it back: the projection no longer holds it, so it is a picture PantryCooks
        // has not finished, as any other unknown asset is.
        var again = await recipes.SaveGroupsAsync(
            first with { Version = versionsAfter[0] },
            stepGroups:
            [
                new RecipeStepGroupViewModel(first.StepGroups[0].Id, Steps:
                    [new RecipeStepViewModel(Text: "Into the oven.", PictureAssetId: picture)]),
            ]);

        Assert.False(again.Succeeded);
        Assert.Equal(RecipeErrorCodes.PictureNotReady, again.Error!.Code);

        async Task<int> VersionOfAsync(AdminRecipeServiceModel recipe) =>
            (await recipes.Editor(facade => facade.GetAsync(recipe.Id, CancellationToken.None))).Value!.Version;
    }
}
