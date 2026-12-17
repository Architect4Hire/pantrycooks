using Microsoft.Extensions.DependencyInjection;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Community.Contracts;
using PantryCooks.Community.Domain.Facade;
using PantryCooks.Community.Domain.Managers.Moderation;
using PantryCooks.Community.Domain.Managers.Reports;
using PantryCooks.Community.Tests.Support;

namespace PantryCooks.Community.Tests.Reports;

/// <summary>
/// Blocking a cook (CM-13, RP.3.10): one cell of the visibility matrix per test. A block hides a cook's reviews,
/// check-ins and profile page from the reader and the reader's from them, and it moves nothing else — not a figure,
/// not a recipe, and not anybody else's reading.
/// </summary>
public class BlockTests
{
    private static CancellationToken None => CancellationToken.None;

    [Fact]
    public async Task Neither_cook_is_shown_the_others_review_and_everybody_else_is()
    {
        await using var host = await CommunityHost.CreateAsync();
        var sam = Guid.CreateVersion7();
        var alex = Guid.CreateVersion7();
        var stranger = Guid.CreateVersion7();
        var recipe = Guid.CreateVersion7();

        await host.PublishedProfileAsync(sam, "sam-cooks", "Sam");
        await host.PublishedProfileAsync(alex, "alex-bakes", "Alex");

        await PublishedReviewAsync(host, recipe, sam, 5, "Sam's words.");
        await PublishedReviewAsync(host, recipe, alex, 4, "Alex's words.", publishRecipe: false);

        await host.BlockedAsync(sam, "alex-bakes");

        // The blocker does not read the cook they blocked.
        var samReads = await host.ReviewsAs(sam, recipe);
        Assert.Equal(["Sam's words."], samReads.Reviews.Select(review => review.Body));

        // And the blocked cook does not read the blocker: "a blocked account sees none of the blocker's content".
        var alexReads = await host.ReviewsAs(alex, recipe);
        Assert.Equal(["Alex's words."], alexReads.Reviews.Select(review => review.Body));

        // Nobody else is affected, and neither is the server-rendered page, which reads anonymously.
        var strangerReads = await host.ReviewsAs(stranger, recipe);
        Assert.Equal(2, strangerReads.Reviews.Count);

        var anonymous = await host.ReviewsAs(null, recipe);
        Assert.Equal(2, anonymous.Reviews.Count);
    }

    [Fact]
    public async Task A_block_moves_no_figure_the_recipe_carries()
    {
        await using var host = await CommunityHost.CreateAsync();
        var sam = Guid.CreateVersion7();
        var alex = Guid.CreateVersion7();
        var recipe = Guid.CreateVersion7();

        await host.PublishedProfileAsync(alex, "alex-bakes", "Alex");
        await PublishedReviewAsync(host, recipe, sam, 5, "Sam's words.");
        await PublishedReviewAsync(host, recipe, alex, 1, "Alex's words.", publishRecipe: false);

        var before = (await host.ReviewsAs(null, recipe)).Rating;

        await host.BlockedAsync(sam, "alex-bakes");

        var after = await host.ReviewsAs(sam, recipe);

        // The row is gone from this reader's page and the figures are untouched: an average, a rating count and a
        // published-review count are facts about the recipe, and a figure that differed per reader would be a
        // different number on every screen (PC-359).
        Assert.Single(after.Reviews);
        Assert.Equal(before.Average, after.Rating.Average);
        Assert.Equal(before.RatingCount, after.Rating.RatingCount);
        Assert.Equal(before.ReviewCount, after.Rating.ReviewCount);
    }

    [Fact]
    public async Task A_block_takes_a_card_out_of_the_gallery_and_leaves_both_counts()
    {
        await using var host = await CommunityHost.CreateAsync();
        var sam = Guid.CreateVersion7();
        var alex = Guid.CreateVersion7();
        var recipe = Guid.CreateVersion7();

        await host.PublishedProfileAsync(alex, "alex-bakes", "Alex");
        await PublishedCheckInAsync(host, recipe, alex, "Alex made it.");

        var before = await host.GalleryAs(null, recipe);
        Assert.Single(before.MadeIts);

        await host.BlockedAsync(sam, "alex-bakes");

        var after = await host.GalleryAs(sam, recipe);

        Assert.Empty(after.MadeIts);
        Assert.Equal(before.Figures.MadeItCount, after.Figures.MadeItCount);
        Assert.Equal(before.Figures.GalleryCount, after.Figures.GalleryCount);
    }

    [Fact]
    public async Task A_block_hides_the_profile_page_both_ways_and_leaves_it_for_everybody_else()
    {
        await using var host = await CommunityHost.CreateAsync();
        var sam = Guid.CreateVersion7();
        var alex = Guid.CreateVersion7();

        await host.PublishedProfileAsync(sam, "sam-cooks", "Sam");
        await host.PublishedProfileAsync(alex, "alex-bakes", "Alex");

        await host.BlockedAsync(sam, "alex-bakes");

        var samOnAlex = await host.ProfileAs(sam, "alex-bakes");
        Assert.False(samOnAlex.Succeeded);
        Assert.Equal(CommunityErrorCodes.ProfileNotFound, samOnAlex.Error!.Code);

        var alexOnSam = await host.ProfileAs(alex, "sam-cooks");
        Assert.False(alexOnSam.Succeeded);
        Assert.Equal(CommunityErrorCodes.ProfileNotFound, alexOnSam.Error!.Code);

        // The same 404 as a handle nobody has taken, so the route never says that somebody blocked somebody.
        var missing = await host.ProfileAs(sam, "nobody-at-all");
        Assert.Equal(samOnAlex.Error.Code, missing.Error!.Code);

        var anonymous = await host.ProfileAs(null, "alex-bakes");
        Assert.True(anonymous.Succeeded);

        // And the sections answer alike, rather than being readable past the page that is gone.
        var sections = await host.ReadingAs(sam, provider => provider
            .GetRequiredService<IPublicProfileFacade>()
            .ReadReviewsAsync("alex-bakes", null, null, None));

        Assert.False(sections.Succeeded);
        Assert.Equal(CommunityErrorCodes.ProfileNotFound, sections.Error!.Code);
    }

    [Fact]
    public async Task Blocking_twice_is_one_block_and_unblocking_gives_the_content_back()
    {
        await using var host = await CommunityHost.CreateAsync();
        var sam = Guid.CreateVersion7();
        var alex = Guid.CreateVersion7();
        var recipe = Guid.CreateVersion7();

        await host.PublishedProfileAsync(alex, "alex-bakes", "Alex");
        await PublishedReviewAsync(host, recipe, alex, 4, "Alex's words.");

        await host.BlockedAsync(sam, "alex-bakes");
        await host.BlockedAsync(sam, "alex-bakes");

        var list = await host.MyBlockAs(sam, blocks => blocks.ReadAsync(null, null, None));
        Assert.True(list.Succeeded, list.Error?.Code);
        var blocked = Assert.Single(list.Value!.Blocks);
        Assert.Equal(("alex-bakes", "Alex"), (blocked.Handle, blocked.DisplayName));

        Assert.Empty((await host.ReviewsAs(sam, recipe)).Reviews);

        var removed = await host.MyBlockAs(sam, blocks => blocks.UnblockAsync("alex-bakes", None));
        Assert.True(removed.Succeeded, removed.Error?.Code);

        // Unblocking twice is the same state, and a request whose answer was lost costs nothing.
        var again = await host.MyBlockAs(sam, blocks => blocks.UnblockAsync("alex-bakes", None));
        Assert.True(again.Succeeded, again.Error?.Code);

        Assert.Single((await host.ReviewsAs(sam, recipe)).Reviews);
        Assert.Empty((await host.MyBlockAs(sam, blocks => blocks.ReadAsync(null, null, None))).Value!.Blocks);
    }

    [Theory]
    [InlineData("nobody-at-all")]
    [InlineData("not a handle")]
    public async Task A_handle_nobody_has_taken_is_the_only_one_that_answers_not_found(string handle)
    {
        await using var host = await CommunityHost.CreateAsync();
        var sam = Guid.CreateVersion7();

        var refused = await host.MyBlockAs(sam, blocks => blocks.BlockAsync(handle, None));

        Assert.False(refused.Succeeded);
        Assert.Equal(CommunityErrorCodes.BlockCookNotFound, refused.Error!.Code);
    }

    [Fact]
    public async Task A_stranger_cannot_tell_a_private_cook_from_a_refused_one_from_a_waiting_one()
    {
        await using var host = await CommunityHost.CreateAsync();
        var stranger = Guid.CreateVersion7();

        var open = Guid.CreateVersion7();
        var closed = Guid.CreateVersion7();
        var refused = Guid.CreateVersion7();
        var waiting = Guid.CreateVersion7();

        await host.PublishedProfileAsync(open, "open-cook", "Open");

        await host.PublishedProfileAsync(closed, "closed-cook", "Closed");
        await host.WroteProfileAsync(closed, "closed-cook", "Closed", visibility: ProfileVisibilities.Private);

        await host.WroteProfileAsync(refused, "refused-cook", "Refused");
        var refusedItem = await host.QueuedProfileAsync(refused);
        await host.DecideAsync(refusedItem!.Id, refusedItem.Version, ModerationDecisions.Rejected, "No.");

        await host.WroteProfileAsync(waiting, "waiting-cook", "Waiting");

        // Every handle that names a cook answers alike (PC-361). Resolving only a profile a moderator had passed
        // would have told a signed-in stranger which pages exist — the one thing the public read's 404 withholds for
        // a private profile, and PC-348's rule withholds for a refused one.
        foreach (var handle in new[] { "open-cook", "closed-cook", "refused-cook", "waiting-cook" })
        {
            var blocked = await host.MyBlockAs(stranger, blocks => blocks.BlockAsync(handle, None));
            Assert.True(blocked.Succeeded, $"{handle}: {blocked.Error?.Code}");

            var reported = await host.MyReportAs(stranger, reports => reports.WriteAsync(
                new WriteReportViewModel(
                    ReportSubjectKinds.Cook, null, handle, ReportCategories.Abuse, null),
                None));

            Assert.True(reported.Succeeded, $"{handle}: {reported.Error?.Code}");
        }

        // And a handle nobody has taken is the one that is not found.
        var missing = await host.MyBlockAs(stranger, blocks => blocks.BlockAsync("nobody-at-all", None));
        Assert.Equal(CommunityErrorCodes.BlockCookNotFound, missing.Error!.Code);
    }

    [Fact]
    public async Task Nobody_blocks_themselves()
    {
        await using var host = await CommunityHost.CreateAsync();
        var sam = Guid.CreateVersion7();
        await host.PublishedProfileAsync(sam, "sam-cooks", "Sam");

        var refused = await host.MyBlockAs(sam, blocks => blocks.BlockAsync("sam-cooks", None));

        Assert.False(refused.Succeeded);
        Assert.Equal(CommunityErrorCodes.BlockOwn, refused.Error!.Code);
    }

    [Fact]
    public async Task A_block_goes_with_either_account_when_it_is_deleted()
    {
        await using var host = await CommunityHost.CreateAsync();
        var sam = Guid.CreateVersion7();
        var alex = Guid.CreateVersion7();
        var recipe = Guid.CreateVersion7();

        await host.PublishedProfileAsync(alex, "alex-bakes", "Alex");
        await PublishedReviewAsync(host, recipe, alex, 4, "Alex's words.");
        await host.BlockedAsync(sam, "alex-bakes");

        Assert.Empty((await host.ReviewsAs(sam, recipe)).Reviews);

        // The blocked account leaves. Its review stays and loses whom it names (PC-137's rule), and the block that
        // hid it goes: there is nothing left to hide from whom.
        var deleted = await host.DeliverDeletionAsync(alex.ToString());
        Assert.Equal(DeliveryKind.Completed, deleted.Kind);

        var after = await host.ReviewsAs(sam, recipe);
        Assert.Single(after.Reviews);
        Assert.Null(after.Reviews[0].Author);

        Assert.Empty((await host.MyBlockAs(sam, blocks => blocks.ReadAsync(null, null, None))).Value!.Blocks);
    }

    [Fact]
    public async Task One_accounts_blocks_filter_nobody_elses_reading()
    {
        await using var host = await CommunityHost.CreateAsync();
        var sam = Guid.CreateVersion7();
        var alex = Guid.CreateVersion7();
        var jo = Guid.CreateVersion7();
        var recipe = Guid.CreateVersion7();

        await host.PublishedProfileAsync(alex, "alex-bakes", "Alex");
        await PublishedReviewAsync(host, recipe, alex, 4, "Alex's words.");

        await host.BlockedAsync(sam, "alex-bakes");

        // Account A's setting is account A's. Account B reads the page as it stands, and the blocked list is each
        // account's own.
        Assert.Single((await host.ReviewsAs(jo, recipe)).Reviews);
        Assert.Empty((await host.MyBlockAs(jo, blocks => blocks.ReadAsync(null, null, None))).Value!.Blocks);
    }

    [Fact]
    public async Task A_moderators_own_blocks_do_not_filter_the_queue_they_read()
    {
        await using var host = await CommunityHost.CreateAsync();
        var alex = Guid.CreateVersion7();
        var recipe = Guid.CreateVersion7();

        await host.PublishedProfileAsync(alex, "alex-bakes", "Alex");
        await host.RatedAsync(recipe, alex, 2, "Alex's words.");

        // The moderator is signed in as themselves and blocks the cook they are about to judge.
        await host.BlockedAsync(host.ModeratorAccountId, "alex-bakes");

        var item = await host.QueuedReviewAsync(recipe, alex);
        Assert.NotNull(item);

        var detail = await host.Moderation(moderation => moderation.GetAsync(item.Id, None));

        // The queue is role-gated work, not reading: a moderator who had quietly stopped being shown somebody's
        // submissions would be a queue that says nothing waits when something does.
        Assert.True(detail.Succeeded, detail.Error?.Code);
        Assert.Equal("Alex's words.", detail.Value!.Review!.Body);
        Assert.Equal(alex, detail.Value!.Item.AuthorAccountId);
    }

    /// <summary>A rating with words a moderator has passed, so the public read carries them.</summary>
    private static async Task PublishedReviewAsync(
        CommunityHost host, Guid recipeId, Guid accountId, int stars, string body, bool publishRecipe = true)
    {
        await host.RatedAsync(recipeId, accountId, stars, body, publishRecipe);

        var item = await host.QueuedReviewAsync(recipeId, accountId);
        Assert.NotNull(item);
        await host.DecideAsync(item.Id, item.Version, ModerationDecisions.Approved);
    }

    /// <summary>A check-in whose content a moderator has passed, so the gallery shows it.</summary>
    private static async Task PublishedCheckInAsync(
        CommunityHost host, Guid recipeId, Guid accountId, string note, bool publishRecipe = true)
    {
        await host.CheckedInAsync(recipeId, accountId, note, null, publishRecipe);

        var item = await host.QueuedMadeItAsync(accountId);
        Assert.NotNull(item);
        await host.DecideAsync(item.Id, item.Version, ModerationDecisions.Approved);
    }
}
