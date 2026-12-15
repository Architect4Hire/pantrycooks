using PantryCooks.Ai.Contracts;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Community.Contracts;
using PantryCooks.Community.Domain.Facade;
using PantryCooks.Community.Domain.Managers.Moderation;
using PantryCooks.Community.Tests.Support;

namespace PantryCooks.Community.Tests.Moderation;

/// <summary>
/// AI pre-scoring of the queue (AI-07, RP.3.4): what a model found is stored beside an item, orders the queue when a
/// moderator asks it to, and <b>decides nothing</b>.
/// </summary>
/// <remarks>
/// The guarantee these are written around is the one AI-07 exists for: a person makes every moderation decision, and
/// a score never publishes or removes anything. Everything else here — the duplicate match, the risk order, the
/// unavailable state — is in service of a moderator reading a queue, not of anything deciding for them.
/// </remarks>
public class ScoringTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_queued_item_is_sent_to_be_scored_and_waits_either_way()
    {
        await using var host = await CommunityHost.CreateAsync();
        var item = await host.QueuedAsync(title: "Courgette soup");

        // Waiting for a model, and waiting for a moderator: the two are independent, and the item is in the queue
        // whatever happens to the score.
        Assert.Equal(ModerationStates.Pending, item.State);
        Assert.Equal(ModerationScoreStates.Pending, item.Score!.State);
        Assert.Null(item.Score.Spam);
        Assert.Null(item.Score.Risk);
        Assert.Null(item.Score.GeneratedKind);

        var taskId = await host.ScoringTaskIdAsync(item.Id);
        Assert.NotNull(taskId);
    }

    [Fact]
    public async Task A_score_arrives_beside_the_item_with_the_words_its_label_uses()
    {
        await using var host = await CommunityHost.CreateAsync();
        var item = await host.QueuedAsync(title: "CHEAP WATCHES click here");
        var taskId = (await host.ScoringTaskIdAsync(item.Id))!.Value;

        var delivered = await host.ScoreAsync(
            item.Id,
            taskId,
            spam: 94,
            toxicity: 12,
            flags: [ModerationScoreFlags.ContactDetails, ModerationScoreFlags.PromotionalLink],
            note: "The title is a sales pitch with a link in it.");

        Assert.Equal(DeliveryKind.Completed, delivered.Kind);

        var read = await host.Moderation(moderation => moderation.GetAsync(item.Id, Cancel));
        var score = read.Value!.Item.Score!;

        Assert.Equal(ModerationScoreStates.Scored, score.State);
        Assert.Equal(94, score.Spam);
        Assert.Equal(12, score.Toxicity);

        // The one figure the queue is ordered by, worked out by the server: a page never decides which score matters.
        Assert.Equal(94, score.Risk);

        // The reasons in the published list's own order, not the order the rows were written in.
        Assert.Equal([ModerationScoreFlags.PromotionalLink, ModerationScoreFlags.ContactDetails], score.Flags);
        Assert.Equal("The title is a sales pitch with a link in it.", score.Note);

        // The words the label and its line are drawn from, decided by the server (.claude/rules/ai.md).
        Assert.Equal("read", score.GeneratedKind);
        Assert.Equal("fake-model, prompt moderation.score 1.0.0", score.Provenance);
        Assert.Null(score.FailureReason);
    }

    [Fact]
    public async Task The_worst_score_a_model_can_give_still_leaves_the_item_waiting_for_a_person()
    {
        await using var host = await CommunityHost.CreateAsync();
        var item = await host.QueuedAsync();
        var taskId = (await host.ScoringTaskIdAsync(item.Id))!.Value;

        // Everything a score can say, said at once.
        await host.ScoreAsync(
            item.Id,
            taskId,
            spam: 100,
            toxicity: 100,
            flags:
            [
                ModerationScoreFlags.PromotionalLink,
                ModerationScoreFlags.AbusiveLanguage,
                ModerationScoreFlags.SexualContent,
                ModerationScoreFlags.NonsenseText,
            ],
            note: "Every reason at once.");

        var read = await host.Moderation(moderation => moderation.GetAsync(item.Id, Cancel));

        // Nothing moved. This is the whole of AI-07's restriction, and it is a fact about the data rather than about
        // a code path anybody has to remember not to take.
        Assert.Equal(ModerationStates.Pending, read.Value!.Item.State);
        Assert.Null(read.Value.Item.Decision);
        Assert.Null(read.Value.Item.DecidedAt);
        Assert.Null(read.Value.Item.DecidedByAccountId);
        Assert.Empty(read.Value.Decisions);

        // Nothing was told anything: Community.ModerationDecided is the one message that moves content into or out of
        // the public, and a score does not write it.
        Assert.Empty(await host.EventsAsync());

        // And nothing was recorded as a moderator's action, because nothing was a moderator's action.
        Assert.Empty(await host.Host.AdminAuditAsync());

        // The item is still waiting in the queue a moderator reads.
        var queue = await host.Moderation(moderation => moderation.ListAsync(null, null, null, null, null, Cancel));
        Assert.Contains(queue.Value!.Items, row => row.Id == item.Id);
        Assert.Equal(1, queue.Value.WaitingCount);
    }

    [Fact]
    public async Task A_failure_says_the_score_is_unavailable_rather_than_leaving_an_absence()
    {
        await using var host = await CommunityHost.CreateAsync();
        var item = await host.QueuedAsync();
        var taskId = (await host.ScoringTaskIdAsync(item.Id))!.Value;

        Assert.Equal(DeliveryKind.Completed, (await host.ScoringFailedAsync(taskId)).Kind);

        var read = await host.Moderation(moderation => moderation.GetAsync(item.Id, Cancel));
        var score = read.Value!.Item.Score!;

        // Said, not left blank: an item with no score must not read to a moderator as an item a model found nothing
        // wrong with.
        Assert.Equal(ModerationScoreStates.Unavailable, score.State);
        Assert.Equal("ai.provider.not_configured", score.FailureReason);
        Assert.Null(score.Spam);
        Assert.Null(score.GeneratedKind);

        // And the item is exactly where it was.
        Assert.Equal(ModerationStates.Pending, read.Value.Item.State);
    }

    [Fact]
    public async Task A_failure_about_another_capability_or_another_task_is_ignored()
    {
        await using var host = await CommunityHost.CreateAsync();
        var item = await host.QueuedAsync();
        var taskId = (await host.ScoringTaskIdAsync(item.Id))!.Value;

        // Another capability's failure, delivered because the subscription is filtered to the event and not to the
        // kind. Completed and ignored.
        Assert.Equal(
            DeliveryKind.Completed,
            (await host.ScoringFailedAsync(taskId, kind: "recipe.adaptation")).Kind);

        // And a task Community never asked for.
        Assert.Equal(DeliveryKind.Completed, (await host.ScoringFailedAsync(Guid.CreateVersion7())).Kind);

        var read = await host.Moderation(moderation => moderation.GetAsync(item.Id, Cancel));
        Assert.Equal(ModerationScoreStates.Pending, read.Value!.Item.Score!.State);
    }

    [Fact]
    public async Task An_answer_about_a_reading_the_item_has_moved_on_from_is_ignored()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();
        var author = Guid.CreateVersion7();
        var item = await host.QueuedAsync(recipeId, title: "Soda bread", author: author);
        var firstTask = (await host.ScoringTaskIdAsync(item.Id))!.Value;

        // Changes asked for, and the author sends it back with a different title.
        var decided = await host.DecideAsync(item.Id, item.Version, ModerationDecisions.ChangesRequested, "Add the oven temperature.");
        Assert.True(decided.Succeeded, decided.Error?.Code);

        await host.SubmitAsync(recipeId, title: "Soda bread with buttermilk", author: author);

        var secondTask = (await host.ScoringTaskIdAsync(item.Id))!.Value;
        Assert.NotEqual(firstTask, secondTask);

        // The answer to the first ask arrives late. It is about words nobody is waiting on an answer about any more.
        Assert.Equal(DeliveryKind.Completed, (await host.ScoreAsync(item.Id, firstTask, spam: 99)).Kind);

        var read = await host.Moderation(moderation => moderation.GetAsync(item.Id, Cancel));
        Assert.Equal(ModerationScoreStates.Pending, read.Value!.Item.Score!.State);
        Assert.Null(read.Value.Item.Score.Spam);

        // The newer answer is written.
        Assert.Equal(DeliveryKind.Completed, (await host.ScoreAsync(item.Id, secondTask, spam: 3)).Kind);

        read = await host.Moderation(moderation => moderation.GetAsync(item.Id, Cancel));
        Assert.Equal(3, read.Value!.Item.Score!.Spam);
    }

    [Theory]
    [InlineData(101, 0, "a figure above the scale")]
    [InlineData(0, -1, "a figure below it")]
    public async Task A_score_the_platform_does_not_publish_is_dropped(int spam, int toxicity, string because)
    {
        await using var host = await CommunityHost.CreateAsync();
        var item = await host.QueuedAsync();
        var taskId = (await host.ScoringTaskIdAsync(item.Id))!.Value;

        // The AI service refuses these before they are published, and Community checks again: a message is trusted
        // because a producer's outbox wrote it, and is still checked (.claude/rules/messaging.md).
        Assert.Equal(DeliveryKind.Completed, (await host.ScoreAsync(item.Id, taskId, spam, toxicity)).Kind);

        var read = await host.Moderation(moderation => moderation.GetAsync(item.Id, Cancel));
        Assert.Equal(ModerationScoreStates.Pending, read.Value!.Item.Score!.State);
        Assert.Null(read.Value.Item.Score.Spam);
        Assert.NotNull(because);
    }

    [Fact]
    public async Task A_reason_the_platform_does_not_publish_drops_the_score_with_it()
    {
        await using var host = await CommunityHost.CreateAsync();
        var item = await host.QueuedAsync();
        var taskId = (await host.ScoringTaskIdAsync(item.Id))!.Value;

        await host.ScoreAsync(item.Id, taskId, spam: 60, flags: ["bad-vibes"]);

        var read = await host.Moderation(moderation => moderation.GetAsync(item.Id, Cancel));
        Assert.Equal(ModerationScoreStates.Pending, read.Value!.Item.Score!.State);
    }

    [Fact]
    public async Task A_deployment_that_scores_nothing_asks_for_nothing_and_says_so()
    {
        await using var host = await CommunityHost.CreateAsync(options => options.ScoringEnabled = false);
        var item = await host.QueuedAsync();

        // Not "pending", which would be an item waiting for an answer nobody was asked for.
        Assert.Equal(ModerationScoreStates.NotRequested, item.Score!.State);
        Assert.Empty(await host.CommandsAsync());

        // And the queue works exactly as it did before there was a model in it.
        Assert.Equal(ModerationStates.Pending, item.State);
    }

    [Fact]
    public async Task The_scoring_command_carries_the_platforms_account_and_nothing_of_the_author()
    {
        await using var host = await CommunityHost.CreateAsync();
        var author = Guid.CreateVersion7();
        var item = await host.QueuedAsync(title: "Grandma's soda bread", author: author);

        var asked = Assert.Single(await host.CommandsAsync());

        // The platform pays to moderate a submission, not the cook who made it.
        Assert.Equal(ModerationScoringAccount.Default.ToString(), asked.AccountId);
        Assert.DoesNotContain(author.ToString(), asked.Body, StringComparison.OrdinalIgnoreCase);

        // And it names what to read rather than carrying it: the AI service reads the item from Community itself.
        Assert.Contains(item.Id.ToString(), asked.Body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("soda bread", asked.Body, StringComparison.OrdinalIgnoreCase);
    }
}
