using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Community.Domain.Facade;
using PantryCooks.Community.Domain.Managers.Moderation;
using PantryCooks.Community.Tests.Support;

namespace PantryCooks.Community.Tests.Moderation;

/// <summary>
/// The duplicate match (AI-07, RP.3.4), which is Community's own string comparison and never a model's.
/// </summary>
/// <remarks>
/// A title match is deterministic domain code and stays that way (<c>.claude/rules/ai.md</c>). It is kept apart from
/// the model's score for a reason a moderator feels: "the platform has seen this title before" is a fact they can
/// check, and "a model thought this looked like spam" is not.
/// </remarks>
public class DuplicateTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Another_authors_identical_title_is_flagged_and_the_first_is_not()
    {
        await using var host = await CommunityHost.CreateAsync();

        var first = await host.QueuedAsync(title: "Grandma's Soda Bread");
        var second = await host.QueuedAsync(title: "Grandma's Soda Bread");

        // The one that arrived first has nothing to point at; the second points at it.
        Assert.Null(first.DuplicateOfItemId);
        Assert.Equal(first.Id, second.DuplicateOfItemId);
    }

    [Theory]
    [InlineData("grandma s soda bread")]
    [InlineData("GRANDMA'S SODA BREAD!!")]
    [InlineData("  Grandma's  soda-bread  ")]
    [InlineData("Grandmà's Sodá Bread")]
    public async Task Case_punctuation_accents_and_spacing_are_the_same_title(string variant)
    {
        await using var host = await CommunityHost.CreateAsync();

        var first = await host.QueuedAsync(title: "Grandma's Soda Bread");
        var second = await host.QueuedAsync(title: variant);

        Assert.Equal(first.Id, second.DuplicateOfItemId);
    }

    [Fact]
    public async Task One_author_submitting_their_own_title_twice_is_a_cook_working()
    {
        await using var host = await CommunityHost.CreateAsync();
        var author = Guid.CreateVersion7();

        await host.QueuedAsync(title: "Soda bread", author: author);
        var second = await host.QueuedAsync(title: "Soda bread", author: author);

        // Flagging this would teach a moderator to ignore the flag.
        Assert.Null(second.DuplicateOfItemId);
    }

    [Fact]
    public async Task A_different_title_is_not_a_duplicate()
    {
        await using var host = await CommunityHost.CreateAsync();

        await host.QueuedAsync(title: "Soda bread");
        var second = await host.QueuedAsync(title: "Soda bread with buttermilk");

        Assert.Null(second.DuplicateOfItemId);
    }

    [Fact]
    public async Task Titles_that_reduce_to_nothing_are_not_duplicates_of_one_another()
    {
        await using var host = await CommunityHost.CreateAsync();

        await host.QueuedAsync(title: "!!!");
        var second = await host.QueuedAsync(title: "???");

        // Neither is a duplicate of the other: they are producers that sent nothing worth comparing, which is a
        // different complaint and one the score is better at.
        Assert.Null(second.DuplicateOfItemId);
    }
}

/// <summary>
/// The risk-ordered page (AI-07, RP.3.4): the queue read worst-first when a moderator asks for it, and oldest-first
/// when they do not.
/// </summary>
public class QueueOrderTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Oldest_first_is_still_the_default_however_the_scores_fall()
    {
        await using var host = await CommunityHost.CreateAsync();
        var (quiet, loud) = await ScoredPairAsync(host);

        var page = await host.Moderation(moderation => moderation.ListAsync(null, null, null, null, null, Cancel));

        // The oldest submission is still read first. A score orders the queue when somebody asks it to, and a shipped
        // list does not silently reorder itself.
        Assert.Equal([quiet, loud], page.Value!.Items.Select(item => item.Id));
    }

    [Fact]
    public async Task The_risk_order_puts_the_worst_first_and_the_unscored_last()
    {
        await using var host = await CommunityHost.CreateAsync();
        var (quiet, loud) = await ScoredPairAsync(host);
        host.Host.Clock.Advance(TimeSpan.FromMinutes(1));
        var unscored = await host.QueuedAsync(title: "Nobody has looked at this yet");

        var page = await host.Moderation(moderation =>
            moderation.ListAsync(null, null, ModerationQueueSorts.Risk, null, null, Cancel));

        Assert.Equal([loud, quiet, unscored.Id], page.Value!.Items.Select(item => item.Id));
    }

    [Fact]
    public async Task A_risk_ordered_page_resumes_where_it_left_off()
    {
        await using var host = await CommunityHost.CreateAsync();
        var (quiet, loud) = await ScoredPairAsync(host);
        host.Host.Clock.Advance(TimeSpan.FromMinutes(1));
        var unscored = await host.QueuedAsync(title: "Nobody has looked at this yet");

        var page = await host.Moderation(moderation =>
            moderation.ListAsync(null, null, ModerationQueueSorts.Risk, null, 1, Cancel));

        Assert.Equal([loud], page.Value!.Items.Select(item => item.Id));
        Assert.NotNull(page.Value.NextCursor);

        var next = await host.Moderation(moderation =>
            moderation.ListAsync(null, null, ModerationQueueSorts.Risk, page.Value.NextCursor, 2, Cancel));

        // No row repeated and none skipped, including the unscored one at the end.
        Assert.Equal([quiet, unscored.Id], next.Value!.Items.Select(item => item.Id));
        Assert.Null(next.Value.NextCursor);
    }

    [Fact]
    public async Task A_cursor_is_refused_by_the_order_it_was_not_written_for()
    {
        await using var host = await CommunityHost.CreateAsync();
        await ScoredPairAsync(host);

        var queued = await host.Moderation(moderation => moderation.ListAsync(null, null, null, null, 1, Cancel));
        Assert.NotNull(queued.Value!.NextCursor);

        // Resuming a risk-ordered page from a queue-ordered cursor would read from the wrong place in a different
        // order and quietly skip rows. Said, rather than done.
        var crossed = await host.Moderation(moderation =>
            moderation.ListAsync(null, null, ModerationQueueSorts.Risk, queued.Value.NextCursor, 1, Cancel));

        Assert.False(crossed.Succeeded);
        Assert.Equal(CommunityErrorCodes.CursorInvalid, crossed.Error!.Code);

        // And the other way round.
        var risky = await host.Moderation(moderation =>
            moderation.ListAsync(null, null, ModerationQueueSorts.Risk, null, 1, Cancel));

        var back = await host.Moderation(moderation =>
            moderation.ListAsync(null, null, null, risky.Value!.NextCursor, 1, Cancel));

        Assert.False(back.Succeeded);
        Assert.Equal(CommunityErrorCodes.CursorInvalid, back.Error!.Code);
    }

    [Fact]
    public async Task An_order_the_queue_does_not_answer_in_is_refused()
    {
        await using var host = await CommunityHost.CreateAsync();

        var page = await host.Moderation(moderation =>
            moderation.ListAsync(null, null, "alphabetical", null, null, Cancel));

        Assert.False(page.Succeeded);
        Assert.Equal(CommunityErrorCodes.QueueInvalid, page.Error!.Code);
        Assert.True(page.Error.FieldErrors.ContainsKey("sort"));
    }

    /// <summary>Two items, the older of the two scored low and the newer scored high.</summary>
    private static async Task<(Guid Quiet, Guid Loud)> ScoredPairAsync(CommunityHost host)
    {
        var quiet = await host.QueuedAsync(title: "Courgette soup");

        // A minute later, so "oldest first" is a fact about when they arrived rather than about which random id
        // sorted lower: two items queued at one instant tie on the pair the order is on.
        host.Host.Clock.Advance(TimeSpan.FromMinutes(1));
        var loud = await host.QueuedAsync(title: "CHEAP WATCHES click here");

        await host.ScoreAsync(quiet.Id, (await host.ScoringTaskIdAsync(quiet.Id))!.Value, spam: 2);
        await host.ScoreAsync(loud.Id, (await host.ScoringTaskIdAsync(loud.Id))!.Value, spam: 97);

        return (quiet.Id, loud.Id);
    }
}
