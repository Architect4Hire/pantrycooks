using Microsoft.EntityFrameworkCore;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Community.Contracts;
using PantryCooks.Community.Domain.Managers.Moderation;
using PantryCooks.Community.Domain.Managers.Profiles;
using PantryCooks.Community.Domain.Managers.Reviews;
using PantryCooks.Community.Tests.Support;

namespace PantryCooks.Community.Tests.Profiles;

/// <summary>
/// What a profile shows (CM-08, RP.3.9): the recipes its owner wrote, the reviews a moderator passed, the check-ins
/// the gallery holds — and nothing else of theirs.
/// </summary>
public class ProfileSectionTests
{
    private static CancellationToken None => CancellationToken.None;

    [Fact]
    public async Task A_profile_lists_the_recipes_its_owner_wrote_and_nobody_elses()
    {
        await using var host = await CommunityHost.CreateAsync();
        var cook = Guid.CreateVersion7();
        var stranger = Guid.CreateVersion7();
        await host.PublishedProfileAsync(cook, "sam-cooks", "Sam");

        var mine = Guid.CreateVersion7();
        var theirs = Guid.CreateVersion7();
        var nobodys = Guid.CreateVersion7();

        await host.PublishRecipeAsync(mine, title: "Sam's soup", slug: "sams-soup", authorAccountId: cook);
        await host.PublishRecipeAsync(theirs, title: "Their soup", slug: "their-soup", authorAccountId: stranger);

        // A recipe published before Recipes carried the author, or one whose author has been deleted: named for
        // nobody, so it is on nobody's profile.
        await host.PublishRecipeAsync(nobodys, title: "A soup", slug: "a-soup");

        var read = await host.ProfileAsync("sam-cooks");

        var listed = Assert.Single(read.Recipes.Recipes);
        Assert.Equal(("Sam's soup", "sams-soup"), (listed.Title, listed.Slug));
        Assert.Equal(1, read.Figures.RecipeCount);
    }

    [Fact]
    public async Task A_recipe_that_has_left_the_public_leaves_the_profile_with_its_reviews_and_its_check_ins()
    {
        await using var host = await CommunityHost.CreateAsync();
        var cook = Guid.CreateVersion7();
        await host.PublishedProfileAsync(cook, "sam-cooks", "Sam");

        var recipeId = Guid.CreateVersion7();
        await host.PublishRecipeAsync(recipeId, title: "Sam's soup", slug: "sams-soup", authorAccountId: cook);

        await host.RatedAsync(recipeId, cook, 5, "It went well.", publishRecipe: false);
        var reviewItem = await host.QueuedReviewAsync(recipeId, cook);
        await host.DecideAsync(reviewItem!.Id, reviewItem.Version, ModerationDecisions.Approved);

        await host.CheckedInAsync(recipeId, cook, "Made it twice.", publishRecipe: false);
        var madeItItem = await host.QueuedMadeItAsync(cook);
        await host.DecideAsync(madeItItem!.Id, madeItItem.Version, ModerationDecisions.Approved);

        var before = await host.ProfileAsync("sam-cooks");
        Assert.Equal((1, 1, 1), (
            before.Figures.RecipeCount, before.Figures.ReviewCount, before.Figures.MadeItCount));

        await host.HideRecipeAsync(recipeId);

        // A recipe that has left the public takes everything about it with it, here as on its own page (PC-333's
        // rule): a profile is not a way round a recipe being taken down.
        var after = await host.ProfileAsync("sam-cooks");
        Assert.Equal((0, 0, 0), (
            after.Figures.RecipeCount, after.Figures.ReviewCount, after.Figures.MadeItCount));
        Assert.Empty(after.Recipes.Recipes);
        Assert.Empty(after.Reviews.Reviews);
        Assert.Empty(after.MadeIts.MadeIts);
    }

    [Fact]
    public async Task A_profile_shows_only_the_reviews_and_check_ins_a_moderator_passed()
    {
        await using var host = await CommunityHost.CreateAsync();
        var cook = Guid.CreateVersion7();
        await host.PublishedProfileAsync(cook, "sam-cooks", "Sam");

        var passed = Guid.CreateVersion7();
        var waiting = Guid.CreateVersion7();
        await host.PublishRecipeAsync(passed, title: "Passed", slug: "passed");
        await host.PublishRecipeAsync(waiting, title: "Waiting", slug: "waiting");

        await host.RatedAsync(passed, cook, 5, "Words a person read.", publishRecipe: false);
        var item = await host.QueuedReviewAsync(passed, cook);
        await host.DecideAsync(item!.Id, item.Version, ModerationDecisions.Approved);

        await host.RatedAsync(waiting, cook, 4, "Words nobody has read yet.", publishRecipe: false);
        await host.CheckedInAsync(waiting, cook, "A note nobody has read yet.", publishRecipe: false);

        var read = await host.ProfileAsync("sam-cooks");

        var review = Assert.Single(read.Reviews.Reviews);
        Assert.Equal(("Words a person read.", "Passed"), (review.Body, review.RecipeTitle));
        Assert.Empty(read.MadeIts.MadeIts);
        Assert.Equal(1, read.Figures.ReviewCount);
    }

    [Fact]
    public async Task Each_section_pages_from_its_own_cursor()
    {
        await using var host = await CommunityHost.CreateAsync();
        var cook = Guid.CreateVersion7();
        await host.PublishedProfileAsync(cook, "sam-cooks", "Sam");

        for (var at = 0; at < 3; at++)
        {
            await host.PublishRecipeAsync(
                Guid.CreateVersion7(), title: $"Soup {at}", slug: $"soup-{at}", authorAccountId: cook);
        }

        var first = await host.Profiles(profiles => profiles.ReadRecipesAsync("sam-cooks", null, 2, None));
        Assert.True(first.Succeeded, first.Error?.Code);
        Assert.Equal(2, first.Value!.Recipes.Count);
        Assert.NotNull(first.Value.NextCursor);

        var next = await host.Profiles(profiles =>
            profiles.ReadRecipesAsync("sam-cooks", first.Value.NextCursor, 2, None));

        Assert.True(next.Succeeded, next.Error?.Code);
        Assert.Single(next.Value!.Recipes);
        Assert.Null(next.Value.NextCursor);

        // Three recipes read once each, in one order.
        Assert.Equal(
            3,
            first.Value.Recipes.Concat(next.Value.Recipes).Select(recipe => recipe.RecipeId).Distinct().Count());
    }

    [Fact]
    public async Task A_section_of_a_profile_that_is_not_public_answers_as_one_that_does_not_exist()
    {
        await using var host = await CommunityHost.CreateAsync();
        var cook = Guid.CreateVersion7();
        await host.WroteProfileAsync(cook, "sam-cooks", "Sam");

        foreach (var read in new[]
        {
            await host.Profiles(profiles => profiles.ReadRecipesAsync("sam-cooks", null, null, None)).ErrorCode(),
            await host.Profiles(profiles => profiles.ReadReviewsAsync("sam-cooks", null, null, None)).ErrorCode(),
            await host.Profiles(profiles => profiles.ReadMadeItsAsync("sam-cooks", null, null, None)).ErrorCode(),
        })
        {
            Assert.Equal(CommunityErrorCodes.ProfileNotFound, read);
        }
    }

    [Fact]
    public async Task A_review_and_a_check_in_carry_a_byline_only_where_their_author_published_a_profile()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();
        var named = Guid.CreateVersion7();
        var nameless = Guid.CreateVersion7();
        await host.PublishRecipeAsync(recipeId);

        await host.PublishedProfileAsync(named, "sam-cooks", "Sam");

        foreach (var account in new[] { named, nameless })
        {
            await host.RatedAsync(recipeId, account, 5, $"Words from {account:N}.", publishRecipe: false);
            var item = await host.QueuedReviewAsync(recipeId, account);
            await host.DecideAsync(item!.Id, item.Version, ModerationDecisions.Approved);

            await host.CheckedInAsync(recipeId, account, $"A note from {account:N}.", publishRecipe: false);
            var checkIn = await host.QueuedMadeItAsync(account);
            await host.DecideAsync(checkIn!.Id, checkIn.Version, ModerationDecisions.Approved);
        }

        var reviews = await host.Reviews(read => read.ReadAsync(recipeId, null, null, None));
        Assert.True(reviews.Succeeded, reviews.Error?.Code);

        var bylines = reviews.Value!.Reviews
            .Select(review => review.Author?.DisplayName)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToList();

        // One name, one nothing: a byline is read from the profile its owner chose to publish, and an account
        // without one is as nameless as every review was before profiles existed (PC-329).
        Assert.Equal([null, "Sam"], bylines);
        Assert.Equal("sam-cooks", reviews.Value.Reviews.Single(review => review.Author is not null).Author!.Handle);

        var gallery = await host.GalleryAsync(recipeId);
        Assert.Equal(
            [null, "Sam"],
            gallery.MadeIts.Select(madeIt => madeIt.Author?.DisplayName).OrderBy(name => name, StringComparer.Ordinal));
    }

    [Fact]
    public async Task A_waiting_or_refused_profile_puts_no_name_on_a_review()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();
        var cook = Guid.CreateVersion7();
        await host.PublishRecipeAsync(recipeId);

        // A profile nobody has passed names nobody: the byline waits for the same person the page does.
        await host.WroteProfileAsync(cook, "sam-cooks", "Sam");

        await host.RatedAsync(recipeId, cook, 5, "Some words.", publishRecipe: false);
        var item = await host.QueuedReviewAsync(recipeId, cook);
        await host.DecideAsync(item!.Id, item.Version, ModerationDecisions.Approved);

        var reviews = await host.Reviews(read => read.ReadAsync(recipeId, null, null, None));
        Assert.Null(Assert.Single(reviews.Value!.Reviews).Author);
    }

    [Fact]
    public async Task A_deletion_takes_the_profile_and_every_byline_with_it_and_keeps_the_recipes_public()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();
        var cook = Guid.CreateVersion7();
        await host.PublishedProfileAsync(cook, "sam-cooks", "Sam");
        await host.PublishRecipeAsync(recipeId, title: "Sam's soup", slug: "sams-soup", authorAccountId: cook);

        await host.RatedAsync(recipeId, cook, 5, "Words a person read.", publishRecipe: false);
        var item = await host.QueuedReviewAsync(recipeId, cook);
        await host.DecideAsync(item!.Id, item.Version, ModerationDecisions.Approved);

        Assert.Equal(DeliveryKind.Completed, (await host.DeliverDeletionAsync(cook.ToString())).Kind);

        // The profile is gone outright: it *is* the person, and nobody is left to correct it or take it down.
        var read = await host.Profiles(profiles => profiles.ReadAsync("sam-cooks", None));
        Assert.False(read.Succeeded);
        Assert.Equal(CommunityErrorCodes.ProfileNotFound, read.Error!.Code);

        Assert.Equal(0, await host.Host.QueryAsync(context => context.Set<CommunityProfile>().CountAsync()));
        Assert.Equal(0, await host.Host.QueryAsync(context => context.Set<ProfileEdit>().CountAsync()));

        // The review stays on the recipe and loses its name, and the recipe stays public with no author named.
        var reviews = await host.Reviews(review => review.ReadAsync(recipeId, null, null, None));
        Assert.Equal("Words a person read.", Assert.Single(reviews.Value!.Reviews).Body);
        Assert.Null(reviews.Value.Reviews[0].Author);

        var recipe = await host.Host.QueryAsync(context => context.Set<CommunityRecipe>().AsNoTracking()
            .SingleAsync(row => row.RecipeId == recipeId));

        Assert.False(recipe.Hidden);
        Assert.Null(recipe.AuthorAccountId);
    }

    [Fact]
    public async Task A_moderator_reads_the_name_the_bio_and_the_picture_being_judged()
    {
        await using var host = await CommunityHost.CreateAsync();
        var cook = Guid.CreateVersion7();
        var picture = await host.PictureAsync(cook, Media.Contracts.MediaPurposes.ProfilePhoto);
        await host.WroteProfileAsync(cook, "sam-cooks", "Sam", "I cook on weeknights.", picture);

        var item = await host.QueuedProfileAsync(cook);
        var detail = await host.Moderation(moderation => moderation.GetAsync(item!.Id, None));

        Assert.True(detail.Succeeded, detail.Error?.Code);

        // A moderator deciding whether a stranger may read this name and see this face has to read and see them
        // (PC-339's rule).
        var profile = detail.Value!.Profile;
        Assert.NotNull(profile);
        Assert.Equal(("sam-cooks", "Sam", "I cook on weeknights."), (
            profile.Handle, profile.DisplayName, profile.Bio));
        Assert.Equal(picture, profile.Picture!.AssetId);
        Assert.NotEmpty(profile.Picture.Sources);
    }
}

/// <summary>Reads an outcome's error code, for a test that asserts the same answer several ways over.</summary>
internal static class OutcomeCodes
{
    public static async Task<string?> ErrorCode<T>(this Task<BuildingBlocks.Results.OperationResult<T>> result) =>
        (await result).Error?.Code;
}
