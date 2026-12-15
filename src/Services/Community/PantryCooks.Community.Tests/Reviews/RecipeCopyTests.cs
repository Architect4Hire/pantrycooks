using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Community.Contracts;
using PantryCooks.Community.Domain.Managers.Moderation;
using PantryCooks.Community.Domain.Managers.Reviews;
using PantryCooks.Community.Tests.Support;

namespace PantryCooks.Community.Tests.Reviews;

/// <summary>
/// Community's copy of the published recipes (CM-03, RP.3.7): what makes "you may rate a recipe that is public" a
/// question Community answers without calling Recipes. Every message is applied once, newer than what is held or not
/// at all (<c>.claude/rules/messaging.md</c>, "Consuming").
/// </summary>
public class RecipeCopyTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_same_publication_delivered_twice_is_applied_once()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();
        var delivered = Guid.CreateVersion7();

        Assert.Equal(
            DeliveryKind.Completed,
            (await host.PublishRecipeAsync(recipeId, envelope: envelope => envelope.MessageId = delivered)).Kind);

        // The inbox completes the second without running the handler.
        Assert.Equal(
            DeliveryKind.Completed,
            (await host.PublishRecipeAsync(recipeId, envelope: envelope => envelope.MessageId = delivered)).Kind);

        Assert.Equal(1, await host.Host.InboxCountAsync());

        var rated = await host.RatedAsync(recipeId, Guid.CreateVersion7(), 5, publishRecipe: false);
        Assert.Equal(5, rated.Stars);
    }

    [Fact]
    public async Task An_older_revision_changes_nothing_and_a_newer_one_replaces_the_copy()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();
        var cook = Guid.CreateVersion7();

        await host.PublishRecipeAsync(recipeId, revision: 2, title: "Second title");
        Assert.Equal(DeliveryKind.Completed, (await host.PublishRecipeAsync(recipeId, revision: 1, title: "First title")).Kind);

        await host.RatedAsync(recipeId, cook, 3, "Words about it.", publishRecipe: false);
        var queued = await host.QueuedReviewAsync(recipeId, cook);
        var detail = await host.Moderation(moderation => moderation.GetAsync(queued!.Id, Cancel));

        // The copy holds what the newest message said, whichever order the deliveries arrived in.
        Assert.Equal("Second title", detail.Value!.Review!.RecipeTitle);
    }

    [Theory]
    [InlineData("", "a-slug")]
    [InlineData("A title", "")]
    public async Task A_publication_Community_cannot_hold_is_dead_lettered_with_its_reason(string title, string slug)
    {
        await using var host = await CommunityHost.CreateAsync();

        var delivered = await host.PublishRecipeAsync(Guid.CreateVersion7(), title: title, slug: slug);

        // A producer defect no retry will cure, dead-lettered where the monitoring sees it.
        Assert.Equal(DeliveryKind.DeadLettered, delivered.Kind);
    }

    [Fact]
    public async Task A_removal_for_a_recipe_the_copy_never_held_is_its_own_tombstone()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();

        // The removal arrives before the publication it is about — the ordinary race.
        Assert.Equal(DeliveryKind.Completed, (await host.HideRecipeAsync(recipeId, revision: 5)).Kind);
        Assert.Equal(DeliveryKind.Completed, (await host.PublishRecipeAsync(recipeId, revision: 4)).Kind);

        var written = await host.MyReviewAs(Guid.CreateVersion7(), reviews => reviews.WriteAsync(
            recipeId, new WriteReviewViewModel(5, null), Cancel));

        Assert.False(written.Succeeded);
        Assert.Equal(CommunityErrorCodes.ReviewRecipeNotFound, written.Error!.Code);
    }
}
