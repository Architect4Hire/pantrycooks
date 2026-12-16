using Microsoft.Extensions.DependencyInjection;
using PantryCooks.Community.Contracts;
using PantryCooks.Community.Domain.Data;
using PantryCooks.Community.Tests.Support;

namespace PantryCooks.Community.Tests.MadeIts;

/// <summary>
/// The made-it figures are reconciled by the pass that reconciles the ratings (CM-04, RP.3.8): they are on the same
/// row, moved by the same incremental arithmetic, and open to the same drift.
/// </summary>
public class MadeItReconcileTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_pass_puts_a_drifted_made_it_count_right()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();

        await host.CheckedInAsync(recipeId, Guid.CreateVersion7(), "One.");
        await host.CheckedInAsync(recipeId, Guid.CreateVersion7(), "Two.", publishRecipe: false);

        // A figure nobody wrote through the ordinary path: a row repaired by hand, or a bug in a later change that
        // moved the summary without a check-in behind it.
        await host.Host.InScopeAsync(provider =>
            provider.GetRequiredService<IMadeItRepository>()
                .MoveMadeItSummaryAsync(recipeId, 40, 7, host.Host.Clock.UtcNow, Cancel));

        var pass = await host.ReconcileAsync();

        Assert.Equal(1, pass.Corrected);

        var gallery = await host.GalleryAsync(recipeId);
        Assert.Equal(2, gallery.Figures.MadeItCount);
        Assert.Equal(0, gallery.Figures.GalleryCount);
    }

    [Fact]
    public async Task A_made_it_moves_no_figure_any_other_service_holds()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();
        var cook = Guid.CreateVersion7();

        await host.CheckedInAsync(recipeId, cook, "Lovely.");
        var item = await host.QueuedMadeItAsync(cook);
        await host.DecideAsync(item!.Id, item.Version, ModerationDecisions.Approved);

        // Search draws a card's stars from Community.RecipeRatingChanged and holds no made-it count, and the recipe
        // page reads Community's own answer when it renders. Announcing a rating that did not move would be noise
        // with identical figures in it; the "Most made" sort is the change that gives this figure a consumer.
        Assert.DoesNotContain(
            await host.EventsAsync(), row => row.EventType == "Community.RecipeRatingChanged.v1");
    }

    [Fact]
    public async Task A_pass_whose_only_drift_is_a_made_it_count_announces_nothing()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();

        await host.RatedAsync(recipeId, Guid.CreateVersion7(), 4);
        await host.CheckedInAsync(recipeId, Guid.CreateVersion7(), "Made it.", publishRecipe: false);

        var before = (await host.EventsAsync())
            .Count(row => row.EventType == "Community.RecipeRatingChanged.v1");

        await host.Host.InScopeAsync(provider =>
            provider.GetRequiredService<IMadeItRepository>()
                .MoveMadeItSummaryAsync(recipeId, 12, 0, host.Host.Clock.UtcNow, Cancel));

        Assert.Equal(1, (await host.ReconcileAsync()).Corrected);

        // The figure was put right, and nobody was told: the rating figures did not move.
        Assert.Equal(1, (await host.GalleryAsync(recipeId)).Figures.MadeItCount);
        Assert.Equal(
            before,
            (await host.EventsAsync()).Count(row => row.EventType == "Community.RecipeRatingChanged.v1"));
    }
}
