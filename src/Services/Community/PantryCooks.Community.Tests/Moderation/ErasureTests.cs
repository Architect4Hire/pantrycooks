using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Community.Contracts;
using PantryCooks.Community.Tests.Support;

namespace PantryCooks.Community.Tests.Moderation;

/// <summary>
/// Community's part of an account's deletion (PC-53): the rows stay and lose whom they name. A moderation decision
/// is the record of what the platform did, and an audit of it outlives the people in it.
/// </summary>
public class ErasureTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_deleted_author_loses_their_name_and_the_item_stays()
    {
        await using var host = await CommunityHost.CreateAsync();
        var author = Guid.CreateVersion7();
        var other = Guid.CreateVersion7();

        var theirs = await host.QueuedAsync(title: "Theirs", author: author);
        host.Host.Clock.Advance(TimeSpan.FromMinutes(1));
        var someone_elses = await host.QueuedAsync(title: "Someone else's", author: other);

        var delivered = await host.DeliverDeletionAsync(author.ToString());
        Assert.Equal(DeliveryKind.Completed, delivered.Kind);

        var cleared = await host.Moderation(moderation => moderation.GetAsync(theirs.Id, Cancel));
        Assert.Null(cleared.Value!.Item.AuthorAccountId);
        Assert.Equal("Theirs", cleared.Value.Item.Title);

        // And nobody else's.
        var untouched = await host.Moderation(moderation => moderation.GetAsync(someone_elses.Id, Cancel));
        Assert.Equal(other, untouched.Value!.Item.AuthorAccountId);

        // Identity is told, so the deletion can complete.
        Assert.Contains(
            await host.Host.OutboxAsync(),
            row => row.EventType == "Community.AccountDataErased.v1" && row.Destination == "community-events");
    }

    [Fact]
    public async Task A_deleted_moderator_loses_their_name_and_the_decision_stays()
    {
        await using var host = await CommunityHost.CreateAsync();
        var item = await host.QueuedAsync();

        var decided = await host.DecideAsync(
            item.Id, item.Version, ModerationDecisions.Rejected, "It is someone else's recipe.");
        Assert.True(decided.Succeeded, decided.Error?.Code);

        Assert.Equal(DeliveryKind.Completed, (await host.DeliverDeletionAsync(host.ModeratorAccountId.ToString())).Kind);

        var read = await host.Moderation(moderation => moderation.GetAsync(item.Id, Cancel));

        Assert.Equal("rejected", read.Value!.Item.State);
        Assert.Equal("It is someone else's recipe.", read.Value.Item.Reason);
        Assert.Null(read.Value.Item.DecidedByAccountId);

        var history = Assert.Single(read.Value.Decisions);
        Assert.Equal("It is someone else's recipe.", history.Reason);
        Assert.Null(history.DecidedByAccountId);

        // And the audit row keeps the action and loses the actor.
        var recorded = Assert.Single(await host.Host.AdminAuditAsync());
        Assert.Null(recorded.ActorAccountId);
        Assert.Equal("community.moderation-item.rejected", recorded.Action);
    }

    [Fact]
    public async Task An_account_with_nothing_in_the_queue_still_answers()
    {
        await using var host = await CommunityHost.CreateAsync();

        var delivered = await host.DeliverDeletionAsync(Guid.CreateVersion7().ToString());

        Assert.Equal(DeliveryKind.Completed, delivered.Kind);
        Assert.Contains(await host.Host.OutboxAsync(), row => row.EventType == "Community.AccountDataErased.v1");
    }

    [Fact]
    public async Task The_same_deletion_delivered_twice_answers_once()
    {
        await using var host = await CommunityHost.CreateAsync();
        var account = Guid.CreateVersion7().ToString();

        var delivered = Guid.CreateVersion7();
        var first = await host.DeliverDeletionAsync(account, envelope => envelope.MessageId = delivered);
        var again = await host.DeliverDeletionAsync(account, envelope => envelope.MessageId = delivered);

        Assert.Equal(DeliveryKind.Completed, first.Kind);
        Assert.Equal(DeliveryKind.Completed, again.Kind);
        Assert.Single(await host.Host.OutboxAsync(), row => row.EventType == "Community.AccountDataErased.v1");
    }

    [Fact]
    public async Task An_account_id_that_is_not_one_is_dead_lettered()
    {
        await using var host = await CommunityHost.CreateAsync();

        var delivered = await host.DeliverDeletionAsync("not-an-account");

        Assert.Equal(DeliveryKind.DeadLettered, delivered.Kind);
    }
}
