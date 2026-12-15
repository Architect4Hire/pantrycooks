using Microsoft.Extensions.DependencyInjection;
using PantryCooks.BuildingBlocks.Audit;
using PantryCooks.Community.Contracts;
using PantryCooks.Community.Domain.Data;
using PantryCooks.Community.Domain.Managers.Moderation;
using PantryCooks.Community.Domain.Managers.Reviews;
using PantryCooks.Community.Tests.Support;

namespace PantryCooks.Community.Tests.Reviews;

/// <summary>
/// A review's words (CM-03, RP.3.7): nothing a cook writes is public until a person has passed it, and an edit never
/// takes down words that were passed (<c>.claude/rules/community.md</c>).
/// </summary>
public class ReviewModerationTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Words_wait_for_a_moderator_while_the_stars_count()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();
        var cook = Guid.CreateVersion7();

        var mine = await host.RatedAsync(recipeId, cook, 5, "I added a whole lemon and it was better for it.");

        Assert.Equal(ReviewBodyStates.Pending, mine.BodyState);
        Assert.Null(mine.PublishedBody);
        Assert.Equal(5m, mine.Rating.Average);
        Assert.Equal(0, mine.Rating.ReviewCount);

        // Nothing of the words is public.
        var answer = await host.Reviews(reviews => reviews.ReadAsync(recipeId, null, null, Cancel));
        Assert.True(answer.Succeeded, answer.Error?.Code);
        Assert.Empty(answer.Value!.Reviews);

        // And a moderator has them, as one item about this reading of them.
        var queued = await host.QueuedReviewAsync(recipeId, cook);
        Assert.NotNull(queued);
        Assert.Equal(ModerationStates.Pending, queued.State);
        Assert.Equal(CommunityService.Name, queued.SubjectService);
        Assert.Equal(cook, queued.AuthorAccountId);
        Assert.Equal(1, queued.SubjectVersion);
    }

    [Fact]
    public async Task A_rating_with_no_words_is_never_queued()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();
        var cook = Guid.CreateVersion7();

        await host.RatedAsync(recipeId, cook, 4);

        // There is nothing in a number for a moderator to judge, so there is no item and nothing to score.
        Assert.Null(await host.QueuedReviewAsync(recipeId, cook));
        Assert.Empty(await host.CommandsAsync());
    }

    [Fact]
    public async Task An_approved_review_becomes_public_and_counts()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();
        var cook = Guid.CreateVersion7();

        await host.RatedAsync(recipeId, cook, 5, "Perfect with sourdough.");
        var queued = await host.QueuedReviewAsync(recipeId, cook);

        var decided = await host.DecideAsync(queued!.Id, queued.Version, ModerationDecisions.Approved);
        Assert.True(decided.Succeeded, decided.Error?.Code);

        var answer = await host.Reviews(reviews => reviews.ReadAsync(recipeId, null, null, Cancel));
        Assert.True(answer.Succeeded, answer.Error?.Code);

        var published = Assert.Single(answer.Value!.Reviews);
        Assert.Equal("Perfect with sourdough.", published.Body);
        Assert.Equal(5, published.Stars);
        Assert.Equal(1, answer.Value.Rating.ReviewCount);

        // The author reads the same state back.
        var mine = await host.MyReviewAs(cook, reviews => reviews.ReadAsync(recipeId, Cancel));
        Assert.Equal(ReviewBodyStates.Published, mine.Value!.BodyState);
        Assert.Equal("Perfect with sourdough.", mine.Value.PublishedBody);

        // And the recipe's figures were said again, because its published review count moved.
        Assert.Equal(
            2,
            (await host.EventsAsync()).Count(row => row.EventType == "Community.RecipeRatingChanged.v1"));
    }

    [Fact]
    public async Task A_refused_review_stays_unpublished_and_its_author_is_shown_why()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();
        var cook = Guid.CreateVersion7();

        await host.RatedAsync(recipeId, cook, 1, "Buy my cookbook at example.com");
        var queued = await host.QueuedReviewAsync(recipeId, cook);

        var decided = await host.DecideAsync(
            queued!.Id, queued.Version, ModerationDecisions.Rejected, "Reviews are not a place to advertise.");

        Assert.True(decided.Succeeded, decided.Error?.Code);

        var mine = await host.MyReviewAs(cook, reviews => reviews.ReadAsync(recipeId, Cancel));
        Assert.Equal(ReviewBodyStates.Rejected, mine.Value!.BodyState);
        Assert.Equal("Reviews are not a place to advertise.", mine.Value.Reason);
        Assert.Null(mine.Value.PublishedBody);

        // The stars stay: the words were refused, not the opinion.
        Assert.Equal(1, mine.Value.Stars);
        Assert.Equal(1m, mine.Value.Rating.Average);

        var answer = await host.Reviews(reviews => reviews.ReadAsync(recipeId, null, null, Cancel));
        Assert.Empty(answer.Value!.Reviews);
    }

    [Fact]
    public async Task An_edit_leaves_the_published_words_up_until_the_new_ones_are_passed()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();
        var cook = Guid.CreateVersion7();

        await host.RatedAsync(recipeId, cook, 4, "Good as written.");
        var first = await host.QueuedReviewAsync(recipeId, cook);
        await host.DecideAsync(first!.Id, first.Version, ModerationDecisions.Approved);

        // The author rewrites it. The new words are with the moderators; the old ones are still on the page, because
        // an edit is not a way to take approved words down without a decision (RC-11's rule).
        var edited = await host.RatedAsync(recipeId, cook, 4, "Good as written, better with thyme.", publishRecipe: false);

        Assert.Equal(ReviewBodyStates.Pending, edited.BodyState);
        Assert.Equal("Good as written.", edited.PublishedBody);

        var answer = await host.Reviews(reviews => reviews.ReadAsync(recipeId, null, null, Cancel));
        Assert.Equal("Good as written.", Assert.Single(answer.Value!.Reviews).Body);
        Assert.Equal(1, answer.Value.Rating.ReviewCount);

        // And the new reading is its own item, judged on its own.
        var second = await host.QueuedReviewAsync(recipeId, cook);
        Assert.NotEqual(first.Id, second!.Id);
        Assert.Equal(2, second.SubjectVersion);
    }

    [Fact]
    public async Task A_decision_about_words_the_author_has_since_rewritten_publishes_nothing()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();
        var cook = Guid.CreateVersion7();

        await host.RatedAsync(recipeId, cook, 5, "First words.");
        var reviewId = await host.ReviewIdAsync(recipeId, cook);

        // The author rewrites them. The item that was waiting goes with the old reading, so a moderator can no longer
        // reach it at all; this is the guard underneath that — the race where a decision is already in flight.
        await host.RatedAsync(recipeId, cook, 5, "Second words.", publishRecipe: false);

        var applied = await host.Host.InScopeAsync(provider =>
            provider.GetRequiredService<IReviewRepository>().ApplyDecisionAsync(
                new ReviewDecision(reviewId, 1, ReviewBodyStates.Published, Publish: true, Reason: null),
                host.Host.Clock.UtcNow,
                Cancel));

        Assert.Null(applied);

        var mine = await host.MyReviewAs(cook, reviews => reviews.ReadAsync(recipeId, Cancel));

        // Nothing was published: the words a moderator approved are not the words that would have gone up (PC-263).
        Assert.Null(mine.Value!.PublishedBody);
        Assert.Equal("Second words.", mine.Value.Body);
        Assert.Equal(ReviewBodyStates.Pending, mine.Value.BodyState);
    }

    [Fact]
    public async Task An_author_clearing_their_own_words_takes_them_down_without_a_moderator()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();
        var cook = Guid.CreateVersion7();

        await host.RatedAsync(recipeId, cook, 5, "Words I regret.");
        var queued = await host.QueuedReviewAsync(recipeId, cook);
        await host.DecideAsync(queued!.Id, queued.Version, ModerationDecisions.Approved);

        var cleared = await host.RatedAsync(recipeId, cook, 5, body: null, publishRecipe: false);

        Assert.Equal(ReviewBodyStates.None, cleared.BodyState);
        Assert.Null(cleared.PublishedBody);
        Assert.Equal(0, cleared.Rating.ReviewCount);

        // The stars stay, and the page has no words of theirs on it.
        Assert.Equal(5, cleared.Stars);
        var answer = await host.Reviews(reviews => reviews.ReadAsync(recipeId, null, null, Cancel));
        Assert.Empty(answer.Value!.Reviews);
    }

    [Fact]
    public async Task A_rewritten_review_leaves_one_row_for_a_moderator_to_judge()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();
        var cook = Guid.CreateVersion7();

        await host.RatedAsync(recipeId, cook, 5, "First words.");
        var first = await host.QueuedReviewAsync(recipeId, cook);

        await host.RatedAsync(recipeId, cook, 5, "Second words.", publishRecipe: false);

        var queue = await host.Moderation(moderation =>
            moderation.ListAsync(null, null, null, null, null, Cancel));

        // One review, one question: the reading nobody has judged is taken out when its words are rewritten, so a
        // moderator is never asked about words that no longer exist (RP.3.7).
        var waiting = Assert.Single(queue.Value!.Items, item => item.Kind == ModerationKinds.Review);
        Assert.NotEqual(first!.Id, waiting.Id);
        Assert.Equal(2, waiting.SubjectVersion);

        // And the item that went is gone rather than decided: nothing of what moderation did is lost, because
        // nothing had been done.
        var old = await host.Moderation(moderation => moderation.GetAsync(first.Id, Cancel));
        Assert.False(old.Succeeded);
        Assert.Equal(CommunityErrorCodes.ItemNotFound, old.Error!.Code);
    }

    [Fact]
    public async Task Clearing_the_words_takes_the_question_out_of_the_queue()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();
        var cook = Guid.CreateVersion7();

        await host.RatedAsync(recipeId, cook, 4, "Words I regret.");
        Assert.NotNull(await host.QueuedReviewAsync(recipeId, cook));

        await host.RatedAsync(recipeId, cook, 4, body: null, publishRecipe: false);

        // There is nothing left to judge, so there is nothing in the queue to judge it with.
        Assert.Null(await host.QueuedReviewAsync(recipeId, cook));
    }

    [Fact]
    public async Task A_decided_reading_is_kept_when_the_author_writes_another()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();
        var cook = Guid.CreateVersion7();

        await host.RatedAsync(recipeId, cook, 4, "First words.");
        var first = await host.QueuedReviewAsync(recipeId, cook);
        await host.DecideAsync(
            first!.Id, first.Version, ModerationDecisions.ChangesRequested, "Say what you changed.");

        await host.RatedAsync(recipeId, cook, 4, "Second words, as asked.", publishRecipe: false);

        // A decided item is the record of a decision and is never removed (PC-256): only what is still waiting goes.
        var kept = await host.Moderation(moderation => moderation.GetAsync(first.Id, Cancel));
        Assert.True(kept.Succeeded, kept.Error?.Code);
        Assert.Equal(ModerationDecisions.ChangesRequested, kept.Value!.Item.Decision);
    }

    [Fact]
    public async Task A_moderator_reads_the_whole_review_and_the_recipe_it_is_about()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();
        var cook = Guid.CreateVersion7();
        var words = new string('x', 250) + " and a tail";

        await host.PublishRecipeAsync(recipeId, title: "Courgette soup", slug: "courgette-soup");
        await host.RatedAsync(recipeId, cook, 2, words, publishRecipe: false);

        var queued = await host.QueuedReviewAsync(recipeId, cook);
        var detail = await host.Moderation(moderation => moderation.GetAsync(queued!.Id, Cancel));

        Assert.True(detail.Succeeded, detail.Error?.Code);

        // The queue's own row shows the opening, bounded by its column; the detail carries the whole of the words,
        // because Community owns the review and reads it without calling anybody (PC-259).
        Assert.Equal(ModerationLengths.Title, detail.Value!.Item.Title.Length);
        Assert.Equal(words, detail.Value.Review!.Body);
        Assert.Equal(2, detail.Value.Review.Stars);
        Assert.Equal(recipeId, detail.Value.Review.RecipeId);
        Assert.Equal("Courgette soup", detail.Value.Review.RecipeTitle);
        Assert.Equal("courgette-soup", detail.Value.Review.RecipeSlug);
    }

    [Fact]
    public async Task A_submitted_recipe_carries_no_review_on_its_detail()
    {
        await using var host = await CommunityHost.CreateAsync();

        var item = await host.QueuedAsync();
        var detail = await host.Moderation(moderation => moderation.GetAsync(item.Id, Cancel));

        Assert.True(detail.Succeeded, detail.Error?.Code);

        // A recipe is Recipes' content: the page links to it, and Community reads none of it.
        Assert.Null(detail.Value!.Review);
    }

    [Fact]
    public async Task A_review_decision_is_recorded_as_a_moderator_action()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();
        var cook = Guid.CreateVersion7();

        await host.RatedAsync(recipeId, cook, 3, "A bit salty.");
        var queued = await host.QueuedReviewAsync(recipeId, cook);

        await host.DecideAsync(queued!.Id, queued.Version, ModerationDecisions.Approved);

        var recorded = Assert.Single(await host.Host.AdminAuditAsync());
        Assert.Equal(AdminAuditActions.ModerationApproved, recorded.Action);
        Assert.Equal(host.ModeratorAccountId, recorded.ActorAccountId);
    }

    [Fact]
    public async Task A_queued_review_is_sent_to_be_scored_on_the_platform_account()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();

        await host.RatedAsync(recipeId, Guid.CreateVersion7(), 1, "Terrible, and here is why.");

        var asked = Assert.Single(await host.CommandsAsync());
        Assert.Equal("Ai.RunAiTask.v1", asked.EventType);

        // A cook's own allowance does not pay for the platform to moderate them (PC-294).
        Assert.Equal(ModerationScoringAccount.Default.ToString(), asked.AccountId);
    }

    [Fact]
    public async Task A_deployment_that_scores_nothing_still_queues_the_words()
    {
        await using var host = await CommunityHost.CreateAsync(moderation => moderation.ScoringEnabled = false);
        var recipeId = Guid.CreateVersion7();
        var cook = Guid.CreateVersion7();

        await host.RatedAsync(recipeId, cook, 4, "Good, with less sugar.");

        Assert.NotNull(await host.QueuedReviewAsync(recipeId, cook));
        Assert.Empty(await host.CommandsAsync());
    }

    [Fact]
    public async Task An_account_may_only_send_so_many_reviews_in_a_day()
    {
        await using var host = await CommunityHost.CreateAsync(reviews: options => options.MaxReviewsADay = 1);
        var cook = Guid.CreateVersion7();
        var first = Guid.CreateVersion7();
        var second = Guid.CreateVersion7();

        await host.RatedAsync(first, cook, 5, "One.");
        await host.PublishRecipeAsync(second);

        var written = await host.MyReviewAs(cook, reviews => reviews.WriteAsync(
            second, new WriteReviewViewModel(5, "Two."), Cancel));

        Assert.False(written.Succeeded);
        Assert.Equal(CommunityErrorCodes.ReviewTooMany, written.Error!.Code);

        // The stars were not written either: a cook told "not today" has not rated it, and half an answer would be
        // worse than a refusal.
        var mine = await host.MyReviewAs(cook, reviews => reviews.ReadAsync(second, Cancel));
        Assert.Null(mine.Value!.Stars);

        // The allowance is a rolling day, counted from the account's own queue rows.
        host.Host.Clock.Advance(TimeSpan.FromDays(1) + TimeSpan.FromMinutes(1));

        var later = await host.MyReviewAs(cook, reviews => reviews.WriteAsync(
            second, new WriteReviewViewModel(5, "Two, a day later."), Cancel));

        Assert.True(later.Succeeded, later.Error?.Code);
    }

    [Fact]
    public async Task The_allowance_counts_only_the_account_own_reviews()
    {
        await using var host = await CommunityHost.CreateAsync(reviews: options => options.MaxReviewsADay = 1);
        var recipeId = Guid.CreateVersion7();
        var other = Guid.CreateVersion7();
        var cook = Guid.CreateVersion7();

        await host.RatedAsync(recipeId, other, 5, "Somebody else's words.");

        var written = await host.MyReviewAs(cook, reviews => reviews.WriteAsync(
            recipeId, new WriteReviewViewModel(4, "My own words."), Cancel));

        Assert.True(written.Succeeded, written.Error?.Code);
    }

    [Fact]
    public async Task A_rating_with_no_words_is_not_held_to_the_review_allowance()
    {
        await using var host = await CommunityHost.CreateAsync(reviews: options => options.MaxReviewsADay = 1);
        var cook = Guid.CreateVersion7();
        var first = Guid.CreateVersion7();
        var second = Guid.CreateVersion7();

        await host.RatedAsync(first, cook, 5, "One.");

        // A star is bounded already: one row per account per recipe, and the gateway's own policy at the edge.
        var stars = await host.RatedAsync(second, cook, 3);
        Assert.Equal(3, stars.Stars);
    }

    [Fact]
    public async Task A_review_published_then_refused_again_keeps_the_words_the_moderator_passed()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();
        var cook = Guid.CreateVersion7();

        await host.RatedAsync(recipeId, cook, 4, "First words.");
        var first = await host.QueuedReviewAsync(recipeId, cook);
        await host.DecideAsync(first!.Id, first.Version, ModerationDecisions.Approved);

        await host.RatedAsync(recipeId, cook, 4, "Second words, worse.", publishRecipe: false);
        var second = await host.QueuedReviewAsync(recipeId, cook);
        await host.DecideAsync(second!.Id, second.Version, ModerationDecisions.Rejected, "Not in those words.");

        var answer = await host.Reviews(reviews => reviews.ReadAsync(recipeId, null, null, Cancel));

        // The refusal was about the second reading. The first is still what the public reads, and still counted.
        Assert.Equal("First words.", Assert.Single(answer.Value!.Reviews).Body);
        Assert.Equal(1, answer.Value.Rating.ReviewCount);
    }

    [Fact]
    public async Task Published_reviews_are_read_a_page_at_a_time_and_name_nobody()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();
        await host.PublishRecipeAsync(recipeId);

        for (var i = 0; i < 3; i++)
        {
            var cook = Guid.CreateVersion7();
            await host.RatedAsync(recipeId, cook, 5, $"Review number {i}.", publishRecipe: false);
            var queued = await host.QueuedReviewAsync(recipeId, cook);
            await host.DecideAsync(queued!.Id, queued.Version, ModerationDecisions.Approved);
            host.Host.Clock.Advance(TimeSpan.FromMinutes(1));
        }

        var first = await host.Reviews(reviews => reviews.ReadAsync(recipeId, null, 2, Cancel));
        Assert.True(first.Succeeded, first.Error?.Code);
        Assert.Equal(2, first.Value!.Reviews.Count);
        Assert.NotNull(first.Value.NextCursor);

        var next = await host.Reviews(reviews => reviews.ReadAsync(recipeId, first.Value.NextCursor, 2, Cancel));
        Assert.True(next.Succeeded, next.Error?.Code);
        Assert.Single(next.Value!.Reviews);
        Assert.Null(next.Value.NextCursor);

        // Newest first, and no author: Community holds no profile to put a name to until RP.3.9.
        Assert.Equal("Review number 2.", first.Value.Reviews[0].Body);
        Assert.DoesNotContain(
            "accountId", System.Text.Json.JsonSerializer.Serialize(first.Value), StringComparison.OrdinalIgnoreCase);
    }
}
