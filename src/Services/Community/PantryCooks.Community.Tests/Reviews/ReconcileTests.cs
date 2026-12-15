using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PantryCooks.Community.Contracts;
using PantryCooks.Community.Domain;
using PantryCooks.Community.Domain.Data;
using PantryCooks.Community.Domain.Managers.Reviews;
using PantryCooks.Community.Tests.Support;

namespace PantryCooks.Community.Tests.Reviews;

/// <summary>
/// The nightly reconciliation (CM-03, RP.3.7) and the fill of Community's copy of the published recipes. Incremental
/// arithmetic is exact in a transaction and no proof against a row repaired by hand, a bug or a restore — and the
/// figure it would be wrong about is on every card of that recipe.
/// </summary>
public class ReconcileTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_pass_leaves_figures_that_agree_with_the_rows_alone()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();

        await host.RatedAsync(recipeId, Guid.CreateVersion7(), 4);

        var pass = await host.ReconcileAsync();

        Assert.Equal(1, pass.Read);
        Assert.Equal(0, pass.Corrected);

        // Nothing to say: a figure that was right is not news.
        Assert.Equal(
            1,
            (await host.EventsAsync()).Count(row => row.EventType == "Community.RecipeRatingChanged.v1"));
    }

    [Fact]
    public async Task A_pass_puts_a_drifted_figure_right_and_says_so_again()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();

        await host.RatedAsync(recipeId, Guid.CreateVersion7(), 5);
        await host.RatedAsync(recipeId, Guid.CreateVersion7(), 3, publishRecipe: false);

        // A figure nobody wrote through the ordinary path: a row repaired by hand, or a bug in a later change that
        // moved the summary without a rating behind it.
        await host.Host.InScopeAsync(provider =>
            provider.GetRequiredService<IReviewRepository>()
                .MoveSummaryAsync(recipeId, 100, 5, 0, host.Host.Clock.UtcNow, Cancel));

        var pass = await host.ReconcileAsync();

        Assert.Equal(1, pass.Corrected);

        var answer = await host.Reviews(reviews => reviews.ReadAsync(recipeId, null, null, Cancel));
        Assert.True(answer.Succeeded, answer.Error?.Code);
        Assert.Equal(2, answer.Value!.Rating.RatingCount);
        Assert.Equal(4m, answer.Value.Rating.Average);

        // Every consumer has been drawing the wrong figure, so the recipe says its figures again.
        var announcements = (await host.EventsAsync())
            .Where(row => row.EventType == "Community.RecipeRatingChanged.v1")
            .ToList();

        Assert.Equal(3, announcements.Count);  // two ratings, then the correction
        Assert.Contains("\"ratingCount\":2", announcements[^1].Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_pass_reads_the_recipes_it_has_looked_at_least_recently()
    {
        await using var host = await CommunityHost.CreateAsync(reviews: options => options.ReconcileBatch = 1);
        var first = Guid.CreateVersion7();
        var second = Guid.CreateVersion7();

        await host.RatedAsync(first, Guid.CreateVersion7(), 4);
        await host.RatedAsync(second, Guid.CreateVersion7(), 4);

        Assert.Equal(1, (await host.ReconcileAsync()).Read);
        host.Host.Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(1, (await host.ReconcileAsync()).Read);

        // Both have been read once each, rather than the first twice: a long-neglected table is put right in steps.
        var reconciled = await host.Host.InScopeAsync(async provider =>
        {
            var reviews = provider.GetRequiredService<IReviewRepository>();
            return (await reviews.FindSummaryAsync(first, Cancel), await reviews.FindSummaryAsync(second, Cancel));
        });

        Assert.NotNull(reconciled.Item1!.ReconciledAt);
        Assert.NotNull(reconciled.Item2!.ReconciledAt);
    }

    [Fact]
    public async Task A_recipe_whose_figures_row_was_lost_gets_one_back_when_a_review_is_decided()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();
        var cook = Guid.CreateVersion7();

        await host.RatedAsync(recipeId, cook, 4, "Good as written.");

        // A figures row removed by hand: the nightly pass walks the figures it holds, so it would never visit a
        // recipe with no row at all.
        await host.Host.InScopeAsync(async provider =>
        {
            var context = provider.GetRequiredService<CommunityDbContext>();
            await context.Set<RecipeRatingSummary>().Where(summary => summary.RecipeId == recipeId)
                .ExecuteDeleteAsync(Cancel);
            return 0;
        });

        var queued = await host.QueuedReviewAsync(recipeId, cook);
        var decided = await host.DecideAsync(queued!.Id, queued.Version, ModerationDecisions.Approved);
        Assert.True(decided.Succeeded, decided.Error?.Code);

        // Rebuilt from the rows themselves, so the figure the page reads is the figure the rows say.
        var answer = await host.Reviews(reviews => reviews.ReadAsync(recipeId, null, null, Cancel));
        Assert.Equal(4m, answer.Value!.Rating.Average);
        Assert.Equal(1, answer.Value.Rating.RatingCount);
        Assert.Equal(1, answer.Value.Rating.ReviewCount);
    }

    [Fact]
    public async Task The_copy_of_the_recipes_is_filled_from_Recipes_once_and_resumably()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipes = Enumerable.Range(0, 5).Select(_ => Guid.CreateVersion7()).ToList();

        foreach (var recipeId in recipes)
        {
            host.Recipes.Add(recipeId);
        }

        var written = await host.Projection(projection => projection.BackfillRecipesAsync(Cancel));

        Assert.Equal(5, written);
        Assert.True(host.Recipes.Reads > 1, "the fill reads Recipes a page at a time");

        // Every one of them now takes a rating.
        var rated = await host.RatedAsync(recipes[0], Guid.CreateVersion7(), 5, publishRecipe: false);
        Assert.Equal(5, rated.Stars);

        // And the fill does not run again: Recipes' outbox keeps the copy current from here (PC-179's rule).
        var reads = host.Recipes.Reads;
        Assert.Equal(0, await host.Projection(projection => projection.BackfillRecipesAsync(Cancel)));
        Assert.Equal(reads, host.Recipes.Reads);
    }

    [Fact]
    public async Task A_fill_that_failed_part_way_resumes_after_the_page_it_committed()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipes = Enumerable.Range(0, 5).Select(_ => Guid.CreateVersion7()).OrderBy(id => id).ToList();

        foreach (var recipeId in recipes)
        {
            host.Recipes.Add(recipeId);
        }

        // Recipes answers one page and then stops.
        host.Recipes.FailAfterReads = 1;

        await Assert.ThrowsAsync<HttpRequestException>(
            () => host.Projection(projection => projection.BackfillRecipesAsync(Cancel)));

        // The page it committed is in the copy, so those recipes take a rating already.
        var early = await host.RatedAsync(recipes[0], Guid.CreateVersion7(), 5, publishRecipe: false);
        Assert.Equal(5, early.Stars);

        // The rest is not, and the fill is not taken for finished.
        var late = await host.MyReviewAs(Guid.CreateVersion7(), reviews => reviews.WriteAsync(
            recipes[4], new WriteReviewViewModel(5, null), Cancel));
        Assert.False(late.Succeeded);

        host.Recipes.FailAfterReads = null;
        var written = await host.Projection(projection => projection.BackfillRecipesAsync(Cancel));

        // It resumed after the page it committed rather than reading the first one again.
        Assert.Equal(recipes.Count - FakeRecipesPublication.PageSize, written);

        var now = await host.RatedAsync(recipes[4], Guid.CreateVersion7(), 4, publishRecipe: false);
        Assert.Equal(4, now.Stars);
    }
}
