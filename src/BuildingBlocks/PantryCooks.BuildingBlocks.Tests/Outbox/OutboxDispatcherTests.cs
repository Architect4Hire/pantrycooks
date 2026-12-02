using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PantryCooks.BuildingBlocks.Messages;
using PantryCooks.BuildingBlocks.Persistence.Inbox;
using PantryCooks.BuildingBlocks.Persistence.Outbox;
using PantryCooks.BuildingBlocks.Tests.Fixtures;

namespace PantryCooks.BuildingBlocks.Tests.Outbox;

/// <summary>
/// The dispatcher sends what was committed, at least once, with the envelope; backs off, then gives up and says so;
/// never lets two instances send one message; and keeps an ordered stream in order.
/// </summary>
public class OutboxDispatcherTests
{
    [Fact]
    public async Task A_committed_message_is_sent_with_its_envelope_and_marked_sent()
    {
        await using var host = await WidgetsHost.CreateAsync();
        await host.MakeWidgetAsync("sprocket");

        var pass = await host.DispatchAsync();

        Assert.Equal(1, pass.Sent);
        var sent = Assert.Single(host.Published);
        var row = Assert.Single(await host.OutboxAsync());

        Assert.Equal(OutboxMessageStatus.Sent, row.Status);
        Assert.Equal("widgets-events", sent.Destination);
        Assert.Equal(row.Id.ToString(), sent.Properties[MessageEnvelope.MessageId]);
        Assert.Equal("Widgets.WidgetMade.v1", sent.Properties[MessageEnvelope.EventType]);
        Assert.Equal(WidgetsHost.ServiceName, sent.Properties[MessageEnvelope.Producer]);
        Assert.Equal(row.CorrelationId, sent.Properties[MessageEnvelope.CorrelationId]);
        Assert.True(sent.Properties.ContainsKey(MessageEnvelope.OccurredAt));
        Assert.Equal(row.Body, sent.Body);
    }

    [Fact]
    public async Task A_sent_message_is_not_sent_again()
    {
        await using var host = await WidgetsHost.CreateAsync();
        await host.MakeWidgetAsync("once");

        await host.DispatchAsync();
        var second = await host.DispatchAsync();

        Assert.Equal(0, second.Claimed);
        Assert.Single(host.Published);
    }

    [Fact]
    public async Task A_refused_send_backs_off_and_is_retried_when_due()
    {
        await using var host = await WidgetsHost.CreateAsync();
        await host.MakeWidgetAsync("retry");
        host.RefusePublishingWhen(_ => true);

        var first = await host.DispatchAsync();
        var row = Assert.Single(await host.OutboxAsync());

        Assert.Equal(1, first.Retrying);
        Assert.Equal(OutboxMessageStatus.Pending, row.Status);
        Assert.Equal(1, row.Attempts);
        Assert.Equal(host.Clock.UtcNow + OutboxPolicy.BackoffFor(1), row.AvailableAt);
        Assert.Contains("ServiceBusException", row.LastError, StringComparison.Ordinal);

        // Not before it is due.
        host.RefusePublishingWhen(_ => false);
        Assert.Equal(0, (await host.DispatchAsync()).Claimed);

        host.Clock.Advance(OutboxPolicy.BackoffFor(1));
        Assert.Equal(1, (await host.DispatchAsync()).Sent);
        Assert.Single(host.Published);
    }

    [Fact]
    public async Task A_message_refused_every_time_is_marked_failed_and_left_alone()
    {
        await using var host = await WidgetsHost.CreateAsync();
        await host.MakeWidgetAsync("never");
        host.RefusePublishingWhen(_ => true);

        for (var attempt = 1; attempt <= OutboxPolicy.MaxAttempts; attempt++)
        {
            await host.DispatchAsync();
            host.Clock.Advance(OutboxPolicy.BackoffFor(attempt));
        }

        var row = Assert.Single(await host.OutboxAsync());
        Assert.Equal(OutboxMessageStatus.Failed, row.Status);
        Assert.Equal(OutboxPolicy.MaxAttempts, row.Attempts);

        host.RefusePublishingWhen(_ => false);
        host.Clock.Advance(TimeSpan.FromDays(1));
        Assert.Equal(0, (await host.DispatchAsync()).Claimed);
        Assert.Empty(host.Published);
    }

    [Fact]
    public async Task A_refusal_the_broker_says_is_permanent_fails_at_once()
    {
        await using var host = await WidgetsHost.CreateAsync();
        await host.MakeWidgetAsync("nowhere");
        host.RefusePublishingWhen(_ => true, permanently: true);

        var pass = await host.DispatchAsync();

        Assert.Equal(1, pass.Failed);
        var row = Assert.Single(await host.OutboxAsync());
        Assert.Equal(OutboxMessageStatus.Failed, row.Status);
        Assert.Equal(1, row.Attempts);
    }

    [Fact]
    public async Task The_backoff_doubles_and_is_capped()
    {
        Assert.Equal(TimeSpan.FromSeconds(5), OutboxPolicy.BackoffFor(1));
        Assert.Equal(TimeSpan.FromSeconds(10), OutboxPolicy.BackoffFor(2));
        Assert.Equal(TimeSpan.FromSeconds(20), OutboxPolicy.BackoffFor(3));
        Assert.Equal(TimeSpan.FromMinutes(5), OutboxPolicy.BackoffFor(50));
        await Task.CompletedTask;
    }

    [Fact]
    public async Task A_lease_still_held_is_left_to_its_holder_and_an_expired_one_is_taken_over()
    {
        await using var host = await WidgetsHost.CreateAsync();
        await host.MakeWidgetAsync("leased");

        // Another instance claimed it and has not finished.
        await host.InScopeAsync(async provider =>
        {
            var context = provider.GetRequiredService<WidgetsDbContext>();
            var row = await context.OutboxMessages.SingleAsync();
            row.Status = OutboxMessageStatus.Leased;
            row.LeasedBy = Guid.NewGuid();
            row.LeaseExpiresAt = host.Clock.UtcNow + OutboxPolicy.LeaseDuration;
            await context.SaveChangesAsync();
        });

        Assert.Equal(0, (await host.DispatchAsync()).Claimed);

        // That instance died: once the lease runs out, the message is sent by whoever is left.
        host.Clock.Advance(OutboxPolicy.LeaseDuration + TimeSpan.FromSeconds(1));
        Assert.Equal(1, (await host.DispatchAsync()).Sent);
    }

    [Fact]
    public async Task A_claim_is_refused_when_another_instance_changed_the_row_since_it_was_read()
    {
        await using var host = await WidgetsHost.CreateAsync();
        await host.MakeWidgetAsync("contested");

        // The guard the dispatcher's claim relies on: both read the row as Pending, and the second write is refused
        // by the Status and LeasedBy concurrency tokens. (One SQLite connection cannot run two passes at once.)
        await using var first = host.Services.CreateAsyncScope();
        await using var second = host.Services.CreateAsyncScope();
        var firstContext = first.ServiceProvider.GetRequiredService<WidgetsDbContext>();
        var secondContext = second.ServiceProvider.GetRequiredService<WidgetsDbContext>();
        var firstRow = await firstContext.OutboxMessages.SingleAsync(TestContext.Current.CancellationToken);
        var secondRow = await secondContext.OutboxMessages.SingleAsync(TestContext.Current.CancellationToken);

        firstRow.Status = OutboxMessageStatus.Leased;
        firstRow.LeasedBy = Guid.NewGuid();
        await firstContext.SaveChangesAsync(TestContext.Current.CancellationToken);

        secondRow.Status = OutboxMessageStatus.Leased;
        secondRow.LeasedBy = Guid.NewGuid();
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => secondContext.SaveChangesAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task An_ordered_stream_waits_behind_its_own_failed_message_and_no_other()
    {
        await using var host = await WidgetsHost.CreateAsync();
        var held = Guid.NewGuid();
        var free = Guid.NewGuid();
        var household = Guid.NewGuid();

        await host.InScopeAsync(async provider =>
        {
            var outbox = provider.GetRequiredService<IOutbox>();
            outbox.Enqueue(new WidgetMovedV1(held, "first", household));
            outbox.Enqueue(new WidgetMovedV1(held, "second", household));
            outbox.Enqueue(new WidgetMovedV1(free, "elsewhere", household));
            await provider.GetRequiredService<WidgetsDbContext>().SaveChangesAsync();
        });

        host.RefusePublishingWhen(row => row.Body.Contains("\"first\"", StringComparison.Ordinal));

        await host.DispatchAsync();
        Assert.Equal(["elsewhere"], host.Published.Select(Destination).ToList());

        // Still held back while "first" waits out its backoff.
        host.RefusePublishingWhen(_ => false);
        await host.DispatchAsync();
        Assert.Equal(["elsewhere"], host.Published.Select(Destination).ToList());

        host.Clock.Advance(OutboxPolicy.BackoffFor(1));
        await host.DispatchAsync();
        await host.DispatchAsync();

        Assert.Equal(["elsewhere", "first", "second"], host.Published.Select(Destination).ToList());
        Assert.All(host.Published, message => Assert.NotNull(message.SessionId));

        static string Destination(Testing.PublishedMessage message) =>
            message.Body.Contains("\"first\"", StringComparison.Ordinal) ? "first"
            : message.Body.Contains("\"second\"", StringComparison.Ordinal) ? "second"
            : "elsewhere";
    }

    [Fact]
    public async Task The_purge_deletes_only_what_is_past_its_retention()
    {
        await using var host = await WidgetsHost.CreateAsync();
        await host.MakeWidgetAsync("old");
        await host.DispatchAsync();

        await host.InScopeAsync(async provider =>
        {
            var context = provider.GetRequiredService<WidgetsDbContext>();
            context.InboxMessages.Add(new InboxMessage
            {
                MessageId = Guid.NewGuid(),
                Handler = "h",
                EventType = "Gadgets.GadgetRenamed.v1",
                Source = "s",
                HandledAt = host.Clock.UtcNow,
            });
            await context.SaveChangesAsync();
        });

        // Not yet.
        Assert.Equal(0, await host.PurgeAsync());

        host.Clock.Advance(OutboxPolicy.SentRetention + TimeSpan.FromMinutes(1));
        await host.MakeWidgetAsync("recent");

        Assert.Equal(1, await host.PurgeAsync());
        Assert.Single(await host.OutboxAsync());
        Assert.Equal(1, await host.QueryAsync(context => context.InboxMessages.CountAsync()));

        host.Clock.Advance(InboxPolicy.Retention);
        await host.PurgeAsync();
        Assert.Equal(0, await host.QueryAsync(context => context.InboxMessages.CountAsync()));
    }
}
