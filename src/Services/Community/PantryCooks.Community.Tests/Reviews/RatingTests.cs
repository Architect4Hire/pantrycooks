using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Community.Contracts;
using PantryCooks.Community.Domain.Data;
using PantryCooks.Community.Domain.Managers.Moderation;
using PantryCooks.Community.Domain.Managers.Reviews;
using PantryCooks.Community.Tests.Support;

namespace PantryCooks.Community.Tests.Reviews;

/// <summary>
/// Ratings (CM-03, RP.3.7): one per account per recipe, editable, and in the recipe's average from the moment they
/// are written. The words they may carry are <see cref="ReviewModerationTests"/>'s.
/// </summary>
public class RatingTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_rating_is_in_the_average_at_once()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();
        var cook = Guid.CreateVersion7();

        var mine = await host.RatedAsync(recipeId, cook, 4);

        Assert.Equal(4, mine.Stars);
        Assert.Equal(4m, mine.Rating.Average);
        Assert.Equal(1, mine.Rating.RatingCount);

        // And every visitor reads the same figure, because it is the same figure.
        var public_ = await host.Reviews(reviews => reviews.ReadAsync(recipeId, null, null, Cancel));
        Assert.True(public_.Succeeded, public_.Error?.Code);
        Assert.Equal(4m, public_.Value!.Rating.Average);
        Assert.Equal(1, public_.Value.Rating.RatingCount);
        Assert.Equal(0, public_.Value.Rating.ReviewCount);
    }

    [Fact]
    public async Task A_recipe_nobody_has_rated_has_no_average_rather_than_nought()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();
        await host.PublishRecipeAsync(recipeId);

        var answer = await host.Reviews(reviews => reviews.ReadAsync(recipeId, null, null, Cancel));

        Assert.True(answer.Succeeded, answer.Error?.Code);

        // Null, never 0: nobody rated it nought, and a page draws no stars rather than five empty ones.
        Assert.Null(answer.Value!.Rating.Average);
        Assert.Equal(0, answer.Value.Rating.RatingCount);
        Assert.Empty(answer.Value.Reviews);
    }

    [Fact]
    public async Task An_edit_replaces_the_account_rating_and_moves_the_average_by_the_difference()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();
        var cook = Guid.CreateVersion7();

        await host.RatedAsync(recipeId, cook, 5);
        var changed = await host.RatedAsync(recipeId, cook, 2, publishRecipe: false);

        // One row per account per recipe: the edit replaced the rating rather than adding a second one.
        Assert.Equal(2, changed.Stars);
        Assert.Equal(1, changed.Rating.RatingCount);
        Assert.Equal(2m, changed.Rating.Average);
    }

    [Fact]
    public async Task Two_accounts_rate_one_recipe_and_neither_reads_or_changes_the_other()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();
        var a = Guid.CreateVersion7();
        var b = Guid.CreateVersion7();

        await host.RatedAsync(recipeId, a, 5, "A's words");
        var mineB = await host.RatedAsync(recipeId, b, 3, publishRecipe: false);

        // B's own read answers B's rating, never A's, and the average is both.
        Assert.Equal(3, mineB.Stars);
        Assert.Null(mineB.Body);
        Assert.Equal(2, mineB.Rating.RatingCount);
        Assert.Equal(4m, mineB.Rating.Average);

        // And A's rating is untouched by B's write.
        var mineA = await host.MyReviewAs(a, reviews => reviews.ReadAsync(recipeId, Cancel));
        Assert.True(mineA.Succeeded, mineA.Error?.Code);
        Assert.Equal(5, mineA.Value!.Stars);
        Assert.Equal("A's words", mineA.Value.Body);

        // B's read of its own rating says nothing about A's words, published or not.
        Assert.Null(mineB.PublishedBody);
    }

    [Fact]
    public async Task An_account_that_has_not_rated_a_recipe_reads_an_empty_answer_rather_than_a_refusal()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();
        await host.PublishRecipeAsync(recipeId);

        var mine = await host.MyReviewAs(
            Guid.CreateVersion7(), reviews => reviews.ReadAsync(recipeId, Cancel));

        Assert.True(mine.Succeeded, mine.Error?.Code);
        Assert.Null(mine.Value!.Stars);
        Assert.Equal(ReviewBodyStates.None, mine.Value.BodyState);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    [InlineData(-1)]
    public async Task A_rating_outside_one_to_five_is_refused(int stars)
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();
        await host.PublishRecipeAsync(recipeId);

        var written = await host.MyReviewAs(Guid.CreateVersion7(), reviews => reviews.WriteAsync(
            recipeId, new WriteReviewViewModel(stars, null), Cancel));

        Assert.False(written.Succeeded);
        Assert.Equal(CommunityErrorCodes.ReviewInvalid, written.Error!.Code);
    }

    [Fact]
    public async Task A_recipe_Community_does_not_hold_as_public_takes_no_rating()
    {
        await using var host = await CommunityHost.CreateAsync();

        // Never published, so Community's copy has never heard of it. The same answer a hidden recipe gives, and the
        // reason anyone cannot put words about any id at all into the moderators' queue.
        var written = await host.MyReviewAs(Guid.CreateVersion7(), reviews => reviews.WriteAsync(
            Guid.CreateVersion7(), new WriteReviewViewModel(5, "Lovely"), Cancel));

        Assert.False(written.Succeeded);
        Assert.Equal(CommunityErrorCodes.ReviewRecipeNotFound, written.Error!.Code);
    }

    [Fact]
    public async Task A_recipe_that_has_left_the_public_takes_no_new_rating()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();

        await host.PublishRecipeAsync(recipeId);
        Assert.Equal(DeliveryKind.Completed, (await host.HideRecipeAsync(recipeId)).Kind);

        var written = await host.MyReviewAs(Guid.CreateVersion7(), reviews => reviews.WriteAsync(
            recipeId, new WriteReviewViewModel(5, null), Cancel));

        Assert.False(written.Succeeded);
        Assert.Equal(CommunityErrorCodes.ReviewRecipeNotFound, written.Error!.Code);
    }

    [Fact]
    public async Task A_publication_already_in_flight_cannot_put_a_hidden_recipe_back()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();

        await host.PublishRecipeAsync(recipeId, revision: 2);
        await host.HideRecipeAsync(recipeId, revision: 3);

        // An older publication, delivered late. The copy holds a newer revision, so it changes nothing.
        Assert.Equal(DeliveryKind.Completed, (await host.PublishRecipeAsync(recipeId, revision: 1)).Kind);

        var written = await host.MyReviewAs(Guid.CreateVersion7(), reviews => reviews.WriteAsync(
            recipeId, new WriteReviewViewModel(4, null), Cancel));

        Assert.False(written.Succeeded);
        Assert.Equal(CommunityErrorCodes.ReviewRecipeNotFound, written.Error!.Code);
    }

    [Fact]
    public async Task A_hidden_recipe_answers_no_reviews_and_no_figures_to_the_public()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();
        var cook = Guid.CreateVersion7();

        await host.RatedAsync(recipeId, cook, 5, "Worth the oven time.");
        var queued = await host.QueuedReviewAsync(recipeId, cook);
        await host.DecideAsync(queued!.Id, queued.Version, ModerationDecisions.Approved);

        Assert.Equal(DeliveryKind.Completed, (await host.HideRecipeAsync(recipeId, revision: 3)).Kind);

        // Hidden content answers nothing publicly (.claude/rules/community.md): the recipe's own page is a 404, and
        // its reviews are not a way round that.
        var answer = await host.Reviews(reviews => reviews.ReadAsync(recipeId, null, null, Cancel));
        Assert.True(answer.Succeeded, answer.Error?.Code);
        Assert.Empty(answer.Value!.Reviews);
        Assert.Null(answer.Value.Rating.Average);
        Assert.Equal(0, answer.Value.Rating.RatingCount);

        // Nothing was deleted: a recipe published again has its reviews rather than having lost them.
        await host.PublishRecipeAsync(recipeId, revision: 4);
        var back = await host.Reviews(reviews => reviews.ReadAsync(recipeId, null, null, Cancel));
        Assert.Equal("Worth the oven time.", Assert.Single(back.Value!.Reviews).Body);
        Assert.Equal(5m, back.Value.Rating.Average);
    }

    [Fact]
    public async Task An_account_erased_keeps_its_published_words_and_loses_the_ones_nobody_passed()
    {
        await using var host = await CommunityHost.CreateAsync();
        var published = Guid.CreateVersion7();
        var waiting = Guid.CreateVersion7();
        var cook = Guid.CreateVersion7();

        await host.RatedAsync(published, cook, 5, "Words a moderator passed.");
        var queued = await host.QueuedReviewAsync(published, cook);
        await host.DecideAsync(queued!.Id, queued.Version, ModerationDecisions.Approved);

        await host.RatedAsync(waiting, cook, 2, "Words nobody has read yet.");

        Assert.Equal(DeliveryKind.Completed, (await host.DeliverDeletionAsync(cook.ToString())).Kind);

        var rows = await host.Host.QueryAsync(context =>
            context.Set<RecipeReview>().AsNoTracking().OrderBy(review => review.Stars).ToListAsync());

        var unpublished = rows[0];
        var kept = rows[1];

        // Words nobody passed go with the account, as an unpublished draft goes with its author (PC-308's rule):
        // a review whose author is gone is one nobody can fix or publish.
        Assert.Null(unpublished.Body);
        Assert.Null(unpublished.PublishedBody);
        Assert.Equal(ReviewBodyStates.None, unpublished.BodyState);
        Assert.Null(unpublished.AuthorAccountId);

        // The words a moderator did pass stay: they are public content, and the page they are on outlives its author.
        Assert.Equal("Words a moderator passed.", kept.PublishedBody);
        Assert.Equal(ReviewBodyStates.Published, kept.BodyState);
        Assert.Null(kept.AuthorAccountId);

        // And both ratings still count, because nobody changed their mind about the recipe.
        var answer = await host.Reviews(reviews => reviews.ReadAsync(published, null, null, Cancel));
        Assert.Equal(5m, answer.Value!.Rating.Average);
        Assert.Equal(1, answer.Value.Rating.ReviewCount);
    }

    [Theory]
    [InlineData(5, 8, 0.63)]
    [InlineData(1, 8, 0.13)]
    [InlineData(7, 8, 0.88)]
    [InlineData(10, 3, 3.33)]
    [InlineData(10, 4, 2.5)]
    public void An_average_is_rounded_in_one_place_and_one_way(long sum, int count, decimal expected)
    {
        // Two decimals, away from zero, worked out here and nowhere else: the page, the card, the event, the sort and
        // the structured data all read this figure (PC-323).
        Assert.Equal(expected, RatingAverage.Of(sum, count));
    }

    [Fact]
    public void A_recipe_with_no_ratings_has_no_average_rather_than_nought()
    {
        Assert.Null(RatingAverage.Of(0, 0));
    }

    [Fact]
    public async Task A_rating_announces_the_recipe_figures_and_nothing_about_anyone()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();
        var cook = Guid.CreateVersion7();

        await host.RatedAsync(recipeId, cook, 5, "Made it twice");

        var announced = Assert.Single(
            await host.EventsAsync(), row => row.EventType == "Community.RecipeRatingChanged.v1");

        Assert.Contains("\"ratingCount\":1", announced.Body, StringComparison.Ordinal);
        Assert.Contains("\"average\":5", announced.Body, StringComparison.Ordinal);

        // Nobody's account and nobody's words travel with a recipe's figures.
        Assert.DoesNotContain(cook.ToString(), announced.Body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Made it twice", announced.Body, StringComparison.Ordinal);
        Assert.Null(announced.AccountId);
    }

    [Fact]
    public async Task A_rating_that_moves_nothing_announces_nothing()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();
        var cook = Guid.CreateVersion7();

        await host.RatedAsync(recipeId, cook, 4);
        await host.RatedAsync(recipeId, cook, 4, publishRecipe: false);

        // The same stars again: the figures did not move, so there is nothing to tell anyone.
        var announcements = (await host.EventsAsync())
            .Count(row => row.EventType == "Community.RecipeRatingChanged.v1");

        Assert.Equal(1, announcements);
    }

    [Fact]
    public async Task A_rating_is_counted_in_the_funnel_without_its_words()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();

        await host.RatedAsync(recipeId, Guid.CreateVersion7(), 5, "Best soup of the winter");
        await host.Host.WriteAnalyticsAsync();

        var row = Assert.Single(await host.Host.AnalyticsAsync());

        Assert.Equal("review_submitted", row.EventName);
        Assert.Contains("\"rating\":5", row.Fields, StringComparison.Ordinal);
        Assert.Contains("\"hasText\":true", row.Fields, StringComparison.Ordinal);

        // No text kind exists, so the words cannot be recorded however the call is written; and Community has not
        // declared that it erases its funnel rows, so the row names nobody (PC-82).
        Assert.DoesNotContain("soup", row.Fields, StringComparison.OrdinalIgnoreCase);
        Assert.Null(row.AccountId);
    }

    [Fact]
    public async Task A_refused_rating_is_not_counted()
    {
        await using var host = await CommunityHost.CreateAsync();

        var written = await host.MyReviewAs(Guid.CreateVersion7(), reviews => reviews.WriteAsync(
            Guid.CreateVersion7(), new WriteReviewViewModel(5, null), Cancel));

        Assert.False(written.Succeeded);
        await host.Host.WriteAnalyticsAsync();

        // A refused request did nothing worth measuring (.claude/rules/analytics.md).
        Assert.Empty(await host.Host.AnalyticsAsync());
    }

    [Fact]
    public async Task An_account_erased_keeps_its_rating_in_the_average_and_loses_its_name()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();
        var cook = Guid.CreateVersion7();

        await host.RatedAsync(recipeId, cook, 5, "Lovely with lemon");

        Assert.Equal(DeliveryKind.Completed, (await host.DeliverDeletionAsync(cook.ToString())).Kind);

        // The row stays and the figure does not move: taking a rating out of an average because its author left would
        // move a figure nobody changed their mind about (PC-137's rule).
        var answer = await host.Reviews(reviews => reviews.ReadAsync(recipeId, null, null, Cancel));
        Assert.True(answer.Succeeded, answer.Error?.Code);
        Assert.Equal(5m, answer.Value!.Rating.Average);
        Assert.Equal(1, answer.Value.Rating.RatingCount);

        // And the account's own read of it finds nothing, because the row is nobody's now.
        var mine = await host.MyReviewAs(cook, reviews => reviews.ReadAsync(recipeId, Cancel));
        Assert.True(mine.Succeeded, mine.Error?.Code);
        Assert.Null(mine.Value!.Stars);
    }

    [Fact]
    public async Task The_figures_are_moved_by_an_arithmetic_update_so_a_stale_reading_loses_no_star()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();

        await host.RatedAsync(recipeId, Guid.CreateVersion7(), 2);

        // Two writers that have each read the figures before either has written: the shape of the race two cooks
        // rating one recipe at the same instant make. Each moves the summary by its own delta, and the arithmetic is
        // the database's (`SET Sum = Sum + n`), so neither overwrites the other's star with a figure it read first.
        //
        // What this cannot do is run them at the same moment: the test host is one SQLite connection, so a real
        // parallel race needs a server database. What it does prove is the property that makes the race safe — that a
        // mover's own stale reading of the figures is never what gets written back.
        var before = await host.Host.InScopeAsync(provider =>
            provider.GetRequiredService<IReviewRepository>().FindSummaryAsync(recipeId, Cancel));

        var alsoBefore = await host.Host.InScopeAsync(provider =>
            provider.GetRequiredService<IReviewRepository>().FindSummaryAsync(recipeId, Cancel));

        Assert.Equal(2L, before!.RatingSum);
        Assert.Equal(2L, alsoBefore!.RatingSum);

        await host.Host.InScopeAsync(provider =>
            provider.GetRequiredService<IReviewRepository>()
                .MoveSummaryAsync(recipeId, 5, 1, 0, host.Host.Clock.UtcNow, Cancel));

        await host.Host.InScopeAsync(provider =>
            provider.GetRequiredService<IReviewRepository>()
                .MoveSummaryAsync(recipeId, 3, 1, 0, host.Host.Clock.UtcNow, Cancel));

        var after = await host.Host.InScopeAsync(provider =>
            provider.GetRequiredService<IReviewRepository>().FindSummaryAsync(recipeId, Cancel));

        Assert.Equal(10L, after!.RatingSum);
        Assert.Equal(3, after.RatingCount);
        Assert.Equal(3.33m, RatingAverage.Of(after.RatingSum, after.RatingCount));

        // And every move is a new revision, so a consumer can tell which figure is newer.
        Assert.True(after.Revision > before.Revision);
    }
}
