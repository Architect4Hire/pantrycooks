using PantryCooks.Media.Contracts;
using PantryCooks.Recipes.Domain.Managers.Recipes;
using PantryCooks.Recipes.Tests.Support;

namespace PantryCooks.Recipes.Tests.Recipes;

/// <summary>
/// A recipe's pictures (RC-01, NF-10): they are Media's assets, named by id, and the facts a page draws them from
/// come from <c>Media.MediaReady.v1</c> into Recipes' own projection (RP.1.2).
/// </summary>
public class PictureTests
{
    [Fact]
    public async Task A_recipe_shows_a_hero_picture_and_a_gallery_in_order()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        var hero = await recipes.ReadyPictureAsync("A tray of roast chicken and lemons.");
        var first = await recipes.ReadyPictureAsync("A hand squeezing a lemon.");
        var second = await recipes.ReadyPictureAsync("The traybake on the table.");

        var recipe = await recipes.PublishedAsync(
            "Weeknight Chicken Traybake", heroPictureAssetId: hero, gallery: [second, first]);

        var read = await recipes.Public(facade => facade.GetBySlugAsync(recipe.Slug, CancellationToken.None));
        Assert.True(read.Succeeded, read.Error?.Code);

        Assert.Equal(hero, read.Value!.HeroPicture!.AssetId);
        Assert.Equal("A tray of roast chicken and lemons.", read.Value.HeroPicture.AltText);

        // The order the editor gave, not the order the pictures were uploaded in.
        Assert.Equal([second, first], read.Value.Gallery.Select(picture => picture.AssetId));
    }

    [Fact]
    public async Task A_picture_carries_the_srcset_a_page_writes_verbatim()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var hero = await recipes.ReadyPictureAsync();
        var recipe = await recipes.PublishedAsync("Weeknight Chicken Traybake", heroPictureAssetId: hero);

        var picture = (await recipes.Public(facade =>
            facade.GetBySlugAsync(recipe.Slug, CancellationToken.None))).Value!.HeroPicture!;

        // The intrinsic size a page lays out against, so the space is reserved before the bytes arrive (NF-06).
        Assert.Equal(2400, picture.Width);
        Assert.Equal(1800, picture.Height);

        // AVIF first, JPEG last: a <picture> written in this order offers each browser the best it reads.
        Assert.Equal(["avif", "webp", "jpeg"], picture.Sources.Select(source => source.Format));

        var avif = picture.Sources[0];
        Assert.Equal("image/avif", avif.MediaType);
        Assert.Equal(TestPictures.Widths, avif.Renditions.Select(rendition => rendition.Width));

        // Each URL and its width descriptor, narrowest first, and every URL is Media's own rendition route: the
        // browser does no arithmetic and builds no paths (.claude/rules/frontend.md).
        Assert.Equal(
            string.Join(", ", avif.Renditions.Select(rendition => $"{MediaRoutes.RenditionUrl(rendition.Id)} {rendition.Width}w")),
            avif.Srcset);
        Assert.All(avif.Renditions, rendition =>
            Assert.StartsWith(MediaRoutes.RenditionRoute, rendition.Url, StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_picture_the_pipeline_has_not_finished_cannot_be_attached()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        // An id Media has said nothing about: it may be a picture still rendering, one that was refused, or no
        // picture at all. A recipe can only name one the pipeline has finished (.claude/rules/media.md).
        var created = await recipes.Editor(facade => facade.CreateAsync(
            new CreateRecipeViewModel("Chicken", null, null, Guid.CreateVersion7(), null), CancellationToken.None));

        Assert.False(created.Succeeded);
        Assert.Equal(RecipeErrorCodes.PictureNotReady, created.Error!.Code);
        Assert.Contains("heroPictureAssetId", created.Error.FieldErrors.Keys, StringComparer.Ordinal);
        Assert.Equal(0, await recipes.RecipeCountAsync());
    }

    [Fact]
    public async Task A_picture_uploaded_for_something_other_than_a_recipe_cannot_be_attached()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var profilePhoto = await recipes.ReadyPictureAsync(purpose: MediaPurposes.ProfilePhoto);

        var created = await recipes.Editor(facade => facade.CreateAsync(
            new CreateRecipeViewModel("Chicken", null, null, null, [profilePhoto]), CancellationToken.None));

        Assert.False(created.Succeeded);

        // Ready, and for something else: a different answer from a picture Recipes has not been told about, because
        // waiting will never make this one into a recipe photograph.
        Assert.Equal(RecipeErrorCodes.PictureNotARecipePhoto, created.Error!.Code);
        Assert.Contains("galleryAssetIds", created.Error.FieldErrors.Keys, StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_picture_that_is_not_there_and_one_for_the_wrong_purpose_are_told_apart()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var profilePhoto = await recipes.ReadyPictureAsync(purpose: MediaPurposes.ProfilePhoto);

        // Recipes cannot tell "still rendering" from "never existed" — its projection holds ready pictures and
        // nothing else — so both are the one answer whose advice is to wait. It can tell a wrong purpose, and does.
        var unknown = await recipes.Editor(facade => facade.CreateAsync(
            new CreateRecipeViewModel("Chicken", "unknown-picture", null, Guid.CreateVersion7(), null),
            CancellationToken.None));
        Assert.Equal(RecipeErrorCodes.PictureNotReady, unknown.Error!.Code);

        var wrongPurpose = await recipes.Editor(facade => facade.CreateAsync(
            new CreateRecipeViewModel("Chicken", "wrong-purpose", null, profilePhoto, null),
            CancellationToken.None));
        Assert.Equal(RecipeErrorCodes.PictureNotARecipePhoto, wrongPurpose.Error!.Code);
        Assert.Contains("heroPictureAssetId", wrongPurpose.Error.FieldErrors.Keys, StringComparer.Ordinal);

        Assert.Equal(0, await recipes.RecipeCountAsync());
    }

    [Fact]
    public async Task One_picture_cannot_appear_in_a_gallery_twice()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var picture = await recipes.ReadyPictureAsync();

        var created = await recipes.Editor(facade => facade.CreateAsync(
            new CreateRecipeViewModel("Chicken", null, null, null, [picture, picture]), CancellationToken.None));

        Assert.False(created.Succeeded);
        Assert.Equal(RecipeErrorCodes.RecipeInvalid, created.Error!.Code);
        Assert.Contains("galleryAssetIds", created.Error.FieldErrors.Keys, StringComparer.Ordinal);
    }

    [Fact]
    public async Task Saving_a_recipe_replaces_its_gallery_in_the_order_given()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        var one = await recipes.ReadyPictureAsync();
        var two = await recipes.ReadyPictureAsync();
        var three = await recipes.ReadyPictureAsync();

        var recipe = await recipes.PublishedAsync("Chicken", gallery: [one, two]);

        var saved = await recipes.Editor(facade => facade.SaveAsync(
            recipe.Id,
            new SaveRecipeViewModel(recipe.Version, recipe.Title, GalleryAssetIds: [three, one]),
            CancellationToken.None));

        Assert.True(saved.Succeeded, saved.Error?.Code);
        Assert.Equal([three, one], saved.Value!.Gallery.Select(picture => picture.AssetId));

        var cleared = await recipes.Editor(facade => facade.SaveAsync(
            recipe.Id,
            new SaveRecipeViewModel(saved.Value.Version, recipe.Title, GalleryAssetIds: []),
            CancellationToken.None));

        Assert.True(cleared.Succeeded, cleared.Error?.Code);
        Assert.Empty(cleared.Value!.Gallery);
    }

    [Fact]
    public async Task The_same_ready_picture_delivered_twice_changes_nothing()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var assetId = Guid.CreateVersion7();
        var picture = TestPictures.Ready(assetId);

        Assert.True(await recipes.ApplyPictureAsync(picture));
        var renditions = await recipes.RenditionCountAsync(assetId);

        Assert.True(await recipes.ApplyPictureAsync(picture, recipes.Host.Clock.UtcNow.AddMinutes(1)));
        Assert.Equal(renditions, await recipes.RenditionCountAsync(assetId));
    }

    [Fact]
    public async Task A_picture_older_than_what_the_projection_holds_is_ignored()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var assetId = Guid.CreateVersion7();
        var now = recipes.Host.Clock.UtcNow;

        Assert.True(await recipes.ApplyPictureAsync(
            TestPictures.Ready(assetId, altText: "The newer description."), now));

        // A redelivery, a retry or a second instance can hand the projection an older event than it holds
        // (.claude/rules/messaging.md, "Consuming"); the inbox catches duplicates, not stale ones.
        Assert.True(await recipes.ApplyPictureAsync(
            TestPictures.Ready(assetId, altText: "The older description."), now.AddMinutes(-5)));

        var recipe = await recipes.PublishedAsync("Chicken", heroPictureAssetId: assetId);
        Assert.Equal("The newer description.", recipe.HeroPicture!.AltText);
    }

    [Fact]
    public async Task A_newer_description_of_the_same_picture_replaces_the_old_one()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var assetId = Guid.CreateVersion7();
        var now = recipes.Host.Clock.UtcNow;

        Assert.True(await recipes.ApplyPictureAsync(TestPictures.Ready(assetId, altText: "First."), now));
        Assert.True(await recipes.ApplyPictureAsync(
            TestPictures.Ready(assetId, altText: "Second."), now.AddMinutes(5)));

        var recipe = await recipes.PublishedAsync("Chicken", heroPictureAssetId: assetId);
        Assert.Equal("Second.", recipe.HeroPicture!.AltText);

        // The renditions are rewritten, not added to: a second version's are a different set of ids.
        Assert.Equal(TestPictures.Renditions(2400, 1800).Count, await recipes.RenditionCountAsync(assetId));
    }

    [Fact]
    public async Task A_ready_picture_with_no_rendition_is_not_projected()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var assetId = Guid.CreateVersion7();

        // Media publishes this event only once it has written renditions, so none is a producer defect rather than
        // a message to retry. Nothing a page could draw is kept.
        Assert.False(await recipes.ApplyPictureAsync(TestPictures.Ready(assetId, renditions: [])));
        Assert.Equal(0, await recipes.RenditionCountAsync(assetId));

        var created = await recipes.Editor(facade => facade.CreateAsync(
            new CreateRecipeViewModel("Chicken", null, null, assetId, null), CancellationToken.None));
        Assert.Equal(RecipeErrorCodes.PictureNotReady, created.Error!.Code);
    }

    [Fact]
    public async Task A_picture_for_a_purpose_this_service_does_not_know_is_ignored()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var assetId = Guid.CreateVersion7();

        // A consumer ignores what it does not know rather than refusing the message
        // (.claude/rules/messaging.md, "Versioning").
        Assert.False(await recipes.ApplyPictureAsync(TestPictures.Ready(assetId, purpose: "step-photo")));
        Assert.Equal(0, await recipes.RenditionCountAsync(assetId));
    }
}
