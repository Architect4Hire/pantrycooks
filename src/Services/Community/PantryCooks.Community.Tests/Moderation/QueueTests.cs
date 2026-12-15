using PantryCooks.Ai.Contracts;
using PantryCooks.BuildingBlocks.Audit;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Community.Contracts;
using PantryCooks.Community.Domain.Managers.Moderation;
using PantryCooks.Community.Tests.Support;

namespace PantryCooks.Community.Tests.Moderation;

/// <summary>
/// The queue itself (RP.3.2, AD-02): what comes in, what a moderator reads, and what the three decisions do. Nothing
/// user-generated reaches the public without passing through here, and every decision is written down.
/// </summary>
public class QueueTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_submitted_recipe_arrives_waiting_for_a_moderator()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();
        var author = Guid.CreateVersion7();

        var item = await host.QueuedAsync(recipeId, title: "Courgette soup", author: author);

        Assert.Equal(ModerationStates.Pending, item.State);
        Assert.Equal(ModerationKinds.RecipeSubmission, item.Kind);
        Assert.Equal("recipes", item.SubjectService);
        Assert.Equal(recipeId, item.SubjectId);
        Assert.Equal(1, item.SubjectVersion);
        Assert.Equal("Courgette soup", item.Title);
        Assert.Equal(author, item.AuthorAccountId);
        Assert.Null(item.Decision);
        Assert.Null(item.DecidedAt);

        // Queueing announces nothing and is nobody's decision: no event on Community's topic, and nothing recorded
        // as an admin action.
        Assert.Empty(await host.EventsAsync());
        Assert.Empty(await host.Host.AdminAuditAsync());

        // What it does write is one command asking the AI service to read it (AI-07, RP.3.4) — a question, not an
        // announcement, and it carries the platform's account rather than the author's.
        var asked = Assert.Single(await host.CommandsAsync());
        Assert.Equal("Ai.RunAiTask.v1", asked.EventType);
        Assert.Equal(AiService.RequestQueue, asked.Destination);
        Assert.Equal(ModerationScoringAccount.Default.ToString(), asked.AccountId);
        Assert.DoesNotContain(author.ToString(), asked.Body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Courgette", asked.Body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task The_same_submission_delivered_twice_is_one_item()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();

        // Two deliveries of the same message: the inbox completes the second without running the handler.
        var delivered = Guid.CreateVersion7();
        var first = await host.SubmitAsync(recipeId, envelope: envelope => envelope.MessageId = delivered);
        var again = await host.SubmitAsync(recipeId, envelope: envelope => envelope.MessageId = delivered);

        Assert.Equal(DeliveryKind.Completed, first.Kind);
        Assert.Equal(DeliveryKind.Completed, again.Kind);

        var queue = await host.Moderation(moderation => moderation.ListAsync(null, null, null, null, null, Cancel));
        Assert.Single(queue.Value!.Items);
    }

    [Fact]
    public async Task Two_producers_racing_on_one_version_leave_one_item()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();

        // Two different messages about the same version of the same recipe: the database's unique key over
        // (service, subject, version) is what makes intake idempotent, not only the inbox.
        Assert.Equal(DeliveryKind.Completed, (await host.SubmitAsync(recipeId)).Kind);
        Assert.Equal(DeliveryKind.Completed, (await host.SubmitAsync(recipeId)).Kind);

        var queue = await host.Moderation(moderation => moderation.ListAsync(null, null, null, null, null, Cancel));
        Assert.Single(queue.Value!.Items);
        Assert.Equal(1, queue.Value.WaitingCount);
    }

    [Fact]
    public async Task A_submission_with_no_title_is_dead_lettered()
    {
        await using var host = await CommunityHost.CreateAsync();

        var delivered = await host.Host.DeliverAsync(
            new PantryCooks.Recipes.Contracts.RecipeSubmittedV1(
                Guid.CreateVersion7(), 1, string.Empty, null, host.Host.Clock.UtcNow));

        Assert.Equal(DeliveryKind.DeadLettered, delivered.Kind);
    }

    [Theory]
    [InlineData(ModerationDecisions.Approved, ModerationStates.Approved, AdminAuditActions.ModerationApproved, null)]
    [InlineData(ModerationDecisions.Rejected, ModerationStates.Rejected, AdminAuditActions.ModerationRejected, "It is someone else's recipe.")]
    [InlineData(ModerationDecisions.ChangesRequested, ModerationStates.ChangesRequested, AdminAuditActions.ModerationChangesRequested, "The method stops halfway.")]
    public async Task Each_decision_moves_the_item_publishes_it_and_is_written_down(
        string decision, string state, string action, string? reason)
    {
        await using var host = await CommunityHost.CreateAsync();
        var item = await host.QueuedAsync();

        var decided = await host.DecideAsync(item.Id, item.Version, decision, reason);

        Assert.True(decided.Succeeded, decided.Error?.Code);
        Assert.Equal(state, decided.Value!.Item.State);
        Assert.Equal(decision, decided.Value.Item.Decision);
        Assert.Equal(reason, decided.Value.Item.Reason);
        Assert.Equal(host.ModeratorAccountId, decided.Value.Item.DecidedByAccountId);
        Assert.Equal(host.Host.Clock.UtcNow, decided.Value.Item.DecidedAt);

        // The history, which a resubmission must not overwrite.
        var history = Assert.Single(decided.Value.Decisions);
        Assert.Equal(decision, history.Decision);
        Assert.Equal(reason, history.Reason);
        Assert.Equal(host.ModeratorAccountId, history.DecidedByAccountId);

        // The one message that moves content into or out of the public, written in the decision's own transaction.
        var published = Assert.Single(await host.EventsAsync());
        Assert.Equal("Community.ModerationDecided.v1", published.EventType);
        Assert.Equal("community-events", published.Destination);
        Assert.Contains($"\"decision\":\"{decision}\"", published.Body, StringComparison.Ordinal);

        // The reason is deliberately not on the wire: it is the item's, read from Community.
        Assert.DoesNotContain("reason", published.Body, StringComparison.OrdinalIgnoreCase);

        // And the append-only record of who decided, in which role, and why.
        var recorded = Assert.Single(await host.Host.AdminAuditAsync());
        Assert.Equal(action, recorded.Action);
        Assert.Equal("community", recorded.Service);
        Assert.Equal(AdminAuditActions.Subjects.ModerationItem, recorded.Subject);
        Assert.Equal(item.Id, recorded.SubjectId);
        Assert.Equal(host.ModeratorAccountId, recorded.ActorAccountId);
        Assert.Equal(PlatformRoleNames.Moderator, recorded.ActorRole);
        Assert.Equal(reason, recorded.Reason);
        Assert.Equal(ModerationStates.Pending, recorded.FromState);
        Assert.Equal(state, recorded.ToState);
    }

    [Theory]
    [InlineData(ModerationDecisions.Rejected)]
    [InlineData(ModerationDecisions.ChangesRequested)]
    public async Task A_refusal_and_a_request_for_changes_are_refused_without_words(string decision)
    {
        await using var host = await CommunityHost.CreateAsync();
        var item = await host.QueuedAsync();

        var decided = await host.DecideAsync(item.Id, item.Version, decision);

        Assert.False(decided.Succeeded);
        Assert.Equal(CommunityErrorCodes.DecisionInvalid, decided.Error!.Code);
        Assert.True(decided.Error.FieldErrors.ContainsKey("reason"));

        // Nothing happened: the item still waits, nothing was published and nothing was recorded.
        var read = await host.Moderation(moderation => moderation.GetAsync(item.Id, Cancel));
        Assert.Equal(ModerationStates.Pending, read.Value!.Item.State);
        Assert.Empty(await host.EventsAsync());
        Assert.Empty(await host.Host.AdminAuditAsync());
    }

    [Fact]
    public async Task An_approval_needs_no_words()
    {
        await using var host = await CommunityHost.CreateAsync();
        var item = await host.QueuedAsync();

        var decided = await host.DecideAsync(item.Id, item.Version, ModerationDecisions.Approved);

        Assert.True(decided.Succeeded, decided.Error?.Code);
        Assert.Null(decided.Value!.Item.Reason);
    }

    [Fact]
    public async Task A_second_moderator_deciding_the_same_item_is_refused_and_writes_nothing()
    {
        await using var host = await CommunityHost.CreateAsync();
        var item = await host.QueuedAsync();

        var first = await host.DecideAsync(item.Id, item.Version, ModerationDecisions.Approved);
        Assert.True(first.Succeeded, first.Error?.Code);

        var second = await host.DecideAsync(
            item.Id, first.Value!.Item.Version, ModerationDecisions.Rejected, "I disagree.");

        Assert.False(second.Succeeded);
        Assert.Equal(CommunityErrorCodes.AlreadyDecided, second.Error!.Code);

        // One decision, one message, one recorded action.
        Assert.Single(await host.EventsAsync());
        Assert.Single(await host.Host.AdminAuditAsync());
        Assert.Single((await host.Moderation(moderation => moderation.GetAsync(item.Id, Cancel))).Value!.Decisions);
    }

    [Fact]
    public async Task A_decision_from_a_version_the_item_has_moved_on_from_is_refused()
    {
        await using var host = await CommunityHost.CreateAsync();
        var item = await host.QueuedAsync();

        var stale = await host.DecideAsync(item.Id, item.Version + 1, ModerationDecisions.Approved);

        Assert.False(stale.Succeeded);
        Assert.Equal(CommunityErrorCodes.Stale, stale.Error!.Code);
        Assert.Empty(await host.EventsAsync());
        Assert.Empty(await host.Host.AdminAuditAsync());
    }

    [Fact]
    public async Task An_unknown_item_is_not_found_and_writes_nothing()
    {
        await using var host = await CommunityHost.CreateAsync();

        var decided = await host.DecideAsync(Guid.CreateVersion7(), 1, ModerationDecisions.Approved);

        Assert.False(decided.Succeeded);
        Assert.Equal(CommunityErrorCodes.ItemNotFound, decided.Error!.Code);
        Assert.Empty(await host.Host.AdminAuditAsync());
    }

    [Fact]
    public async Task A_resubmission_after_changes_were_asked_for_waits_again_and_keeps_its_history()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();
        var item = await host.QueuedAsync(recipeId);

        var sentBack = await host.DecideAsync(
            item.Id, item.Version, ModerationDecisions.ChangesRequested, "The method stops halfway.");
        Assert.True(sentBack.Succeeded, sentBack.Error?.Code);

        host.Host.Clock.Advance(TimeSpan.FromHours(2));
        Assert.Equal(DeliveryKind.Completed, (await host.SubmitAsync(recipeId, title: "Courgette soup, fixed")).Kind);

        var read = await host.Moderation(moderation => moderation.GetAsync(item.Id, Cancel));

        Assert.Equal(ModerationStates.Pending, read.Value!.Item.State);
        Assert.Null(read.Value.Item.Decision);
        Assert.Null(read.Value.Item.Reason);
        Assert.Null(read.Value.Item.DecidedByAccountId);
        Assert.Equal("Courgette soup, fixed", read.Value.Item.Title);

        // What was asked for is still readable beside what happens next.
        var asked = Assert.Single(read.Value.Decisions);
        Assert.Equal(ModerationDecisions.ChangesRequested, asked.Decision);
        Assert.Equal("The method stops halfway.", asked.Reason);
    }

    [Fact]
    public async Task A_submission_of_a_version_already_judged_changes_nothing()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();
        var item = await host.QueuedAsync(recipeId);

        var refused = await host.DecideAsync(
            item.Id, item.Version, ModerationDecisions.Rejected, "It is someone else's recipe.");
        Assert.True(refused.Succeeded, refused.Error?.Code);

        Assert.Equal(DeliveryKind.Completed, (await host.SubmitAsync(recipeId)).Kind);

        var read = await host.Moderation(moderation => moderation.GetAsync(item.Id, Cancel));
        Assert.Equal(ModerationStates.Rejected, read.Value!.Item.State);
        Assert.Single(read.Value.Decisions);
    }

    [Fact]
    public async Task The_queue_answers_what_is_waiting_oldest_first_and_pages()
    {
        await using var host = await CommunityHost.CreateAsync();

        var first = await host.QueuedAsync(title: "First");
        host.Host.Clock.Advance(TimeSpan.FromMinutes(1));
        var second = await host.QueuedAsync(title: "Second");
        host.Host.Clock.Advance(TimeSpan.FromMinutes(1));
        var third = await host.QueuedAsync(title: "Third");

        var page = await host.Moderation(moderation => moderation.ListAsync(null, null, null, null, 2, Cancel));

        Assert.Equal([first.Id, second.Id], page.Value!.Items.Select(item => item.Id));
        Assert.NotNull(page.Value.NextCursor);
        Assert.Equal(3, page.Value.WaitingCount);

        var next = await host.Moderation(moderation => moderation.ListAsync(null, null, null, page.Value.NextCursor, 2, Cancel));

        Assert.Equal([third.Id], next.Value!.Items.Select(item => item.Id));
        Assert.Null(next.Value.NextCursor);
    }

    [Fact]
    public async Task A_decided_item_leaves_the_waiting_queue_and_is_read_by_its_state()
    {
        await using var host = await CommunityHost.CreateAsync();
        var waiting = await host.QueuedAsync(title: "Waiting");
        host.Host.Clock.Advance(TimeSpan.FromMinutes(1));
        var judged = await host.QueuedAsync(title: "Judged");

        Assert.True((await host.DecideAsync(judged.Id, judged.Version, ModerationDecisions.Approved)).Succeeded);

        var pending = await host.Moderation(moderation => moderation.ListAsync(null, null, null, null, null, Cancel));
        Assert.Equal([waiting.Id], pending.Value!.Items.Select(item => item.Id));
        Assert.Equal(1, pending.Value.WaitingCount);

        var approved = await host.Moderation(moderation =>
            moderation.ListAsync(ModerationStates.Approved, null, null, null, null, Cancel));
        Assert.Equal([judged.Id], approved.Value!.Items.Select(item => item.Id));

        var everything = await host.Moderation(moderation => moderation.ListAsync("all", null, null, null, null, Cancel));
        Assert.Equal(2, everything.Value!.Items.Count);
    }

    [Fact]
    public async Task A_cursor_the_queue_did_not_write_is_refused()
    {
        await using var host = await CommunityHost.CreateAsync();

        var page = await host.Moderation(moderation => moderation.ListAsync(null, null, null, "not-a-cursor", null, Cancel));

        Assert.False(page.Succeeded);
        Assert.Equal(CommunityErrorCodes.CursorInvalid, page.Error!.Code);
    }

    [Fact]
    public async Task A_kind_the_queue_does_not_hold_is_refused_and_a_kind_it_does_narrows_it()
    {
        await using var host = await CommunityHost.CreateAsync();
        var item = await host.QueuedAsync();

        var wrong = await host.Moderation(moderation => moderation.ListAsync(null, "sandwich", null, null, null, Cancel));
        Assert.False(wrong.Succeeded);
        Assert.Equal(CommunityErrorCodes.QueueInvalid, wrong.Error!.Code);

        var submissions = await host.Moderation(moderation =>
            moderation.ListAsync(null, ModerationKinds.RecipeSubmission, null, null, null, Cancel));
        Assert.Equal([item.Id], submissions.Value!.Items.Select(row => row.Id));

        // A kind the queue knows about but holds none of answers nothing, not an error.
        var reviews = await host.Moderation(moderation => moderation.ListAsync(null, ModerationKinds.Review, null, null, null, Cancel));
        Assert.Empty(reviews.Value!.Items);
    }
}
