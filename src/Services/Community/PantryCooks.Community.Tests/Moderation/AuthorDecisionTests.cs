using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.Community.Contracts;
using PantryCooks.Community.Domain.Managers.Moderation;
using PantryCooks.Community.Tests.Support;

namespace PantryCooks.Community.Tests.Moderation;

/// <summary>
/// What an author reads about their own submissions (CM-01, RP.3.5): the moderator's words, and nothing of anyone
/// else's.
/// </summary>
public class AuthorDecisionTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public async Task An_author_reads_the_reason_their_recipe_was_not_published()
    {
        await using var community = await CommunityHost.CreateAsync();
        var cook = Guid.CreateVersion7();
        var recipeId = Guid.CreateVersion7();

        var item = await community.QueuedAsync(recipeId, title: "Burnt toast", author: cook);

        var decided = await community.DecideAsync(
            item.Id, item.Version, ModerationDecisions.Rejected, "The method is two words long.");
        Assert.True(decided.Succeeded, decided.Error?.Code);

        var page = await community.AuthorAs(cook, author => author.ListAsync(null, null, null, null, None));
        Assert.True(page.Succeeded, page.Error?.Code);

        var row = Assert.Single(page.Value!.Items);
        Assert.Equal(ModerationKinds.RecipeSubmission, row.Kind);
        Assert.Equal(ModerationSubjectServices.Recipes, row.SubjectService);
        Assert.Equal(recipeId, row.SubjectId);
        Assert.Equal(ModerationDecisions.Rejected, row.Decision);
        Assert.Equal("The method is two words long.", row.Reason);

        // The decision and the reason, and nothing about who took it: the platform decided.
        var only = Assert.Single(row.Decisions);
        Assert.Equal("The method is two words long.", only.Reason);
        Assert.Equal(ModerationDecisions.Rejected, only.Decision);
    }

    [Fact]
    public async Task An_author_reads_nothing_of_another_account_s_submission()
    {
        await using var community = await CommunityHost.CreateAsync();
        var cook = Guid.CreateVersion7();
        var other = Guid.CreateVersion7();
        var recipeId = Guid.CreateVersion7();

        var item = await community.QueuedAsync(recipeId, title: "Theirs", author: cook);
        await community.DecideAsync(item.Id, item.Version, ModerationDecisions.Rejected, "Not this time.");

        // Every row, and the subject named outright: a subject narrows this account's rows and never widens them.
        var all = await community.AuthorAs(other, author => author.ListAsync(null, null, null, null, None));
        Assert.Empty(all.Value!.Items);

        var named = await community.AuthorAs(
            other, author => author.ListAsync(ModerationSubjectServices.Recipes, recipeId, null, null, None));
        Assert.Empty(named.Value!.Items);
    }

    [Fact]
    public async Task A_request_with_no_session_and_a_service_s_request_read_an_empty_page()
    {
        await using var community = await CommunityHost.CreateAsync();
        var cook = Guid.CreateVersion7();
        var item = await community.QueuedAsync(title: "Mine", author: cook);
        await community.DecideAsync(item.Id, item.Version, ModerationDecisions.Rejected, "No.");

        community.Caller.Anonymous();
        Assert.Empty((await community.Author(author => author.ListAsync(null, null, null, null, None))).Value!.Items);

        community.Caller.AsService("recipes");
        Assert.Empty((await community.Author(author => author.ListAsync(null, null, null, null, None))).Value!.Items);
    }

    [Fact]
    public async Task Changes_asked_for_and_then_a_second_look_are_both_in_the_history()
    {
        await using var community = await CommunityHost.CreateAsync();
        var cook = Guid.CreateVersion7();
        var recipeId = Guid.CreateVersion7();

        var first = await community.QueuedAsync(recipeId, version: 1, title: "Soup", author: cook);
        await community.DecideAsync(
            first.Id, first.Version, ModerationDecisions.ChangesRequested, "Say how long to simmer it.");

        // The author fixed it and sent it again, which puts the same subject back in the queue at a new version.
        community.Host.Clock.Advance(TimeSpan.FromMinutes(1));
        var again = await community.QueuedAsync(recipeId, version: 2, title: "Soup", author: cook);
        await community.DecideAsync(again.Id, again.Version, ModerationDecisions.Approved);

        var page = await community.AuthorAs(
            cook, author => author.ListAsync(ModerationSubjectServices.Recipes, recipeId, null, null, None));

        Assert.True(page.Succeeded, page.Error?.Code);

        // Both readings are kept: an item is one version of one thing, judged once per time it is queued (PC-256).
        Assert.Equal(
            [ModerationDecisions.Approved, ModerationDecisions.ChangesRequested],
            page.Value!.Items.Select(row => row.Decision));

        var returned = page.Value.Items.Single(row => row.Decision == ModerationDecisions.ChangesRequested);
        Assert.Equal("Say how long to simmer it.", returned.Reason);

        // An approval needs no words, and carries none (PC-258).
        Assert.Null(page.Value.Items.Single(row => row.Decision == ModerationDecisions.Approved).Reason);
    }

    [Fact]
    public async Task A_submission_still_waiting_says_so_and_carries_no_decision()
    {
        await using var community = await CommunityHost.CreateAsync();
        var cook = Guid.CreateVersion7();
        await community.QueuedAsync(title: "Waiting", author: cook);

        var page = await community.AuthorAs(cook, author => author.ListAsync(null, null, null, null, None));

        var row = Assert.Single(page.Value!.Items);
        Assert.Equal(ModerationStates.Pending, row.State);
        Assert.Null(row.Decision);
        Assert.Null(row.Reason);
        Assert.Null(row.DecidedAt);
        Assert.Empty(row.Decisions);
    }

    [Fact]
    public async Task The_page_is_newest_first_and_pages_on_its_own_cursor()
    {
        await using var community = await CommunityHost.CreateAsync();
        var cook = Guid.CreateVersion7();

        var first = Guid.CreateVersion7();
        var second = Guid.CreateVersion7();
        var third = Guid.CreateVersion7();

        await community.QueuedAsync(first, title: "One", author: cook);
        community.Host.Clock.Advance(TimeSpan.FromMinutes(1));
        await community.QueuedAsync(second, title: "Two", author: cook);
        community.Host.Clock.Advance(TimeSpan.FromMinutes(1));
        await community.QueuedAsync(third, title: "Three", author: cook);

        var page = await community.AuthorAs(cook, author => author.ListAsync(null, null, null, 2, None));
        Assert.Equal([third, second], page.Value!.Items.Select(row => row.SubjectId));
        Assert.NotNull(page.Value.NextCursor);

        var next = await community.AuthorAs(
            cook, author => author.ListAsync(null, null, page.Value.NextCursor, 2, None));
        Assert.Equal([first], next.Value!.Items.Select(row => row.SubjectId));
        Assert.Null(next.Value.NextCursor);
    }

    [Fact]
    public async Task A_service_the_queue_holds_nothing_from_is_said_rather_than_answered_with_an_empty_page()
    {
        await using var community = await CommunityHost.CreateAsync();
        var cook = Guid.CreateVersion7();

        var page = await community.AuthorAs(cook, author => author.ListAsync("household", null, null, null, None));

        Assert.Equal(CommunityErrorCodes.QueueInvalid, page.Error?.Code);
        Assert.Contains("service", page.Error!.FieldErrors!.Keys);
    }
}
