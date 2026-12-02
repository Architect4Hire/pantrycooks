using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PantryCooks.BuildingBlocks.Messages;
using PantryCooks.BuildingBlocks.Persistence.Outbox;
using PantryCooks.BuildingBlocks.Tests.Fixtures;

namespace PantryCooks.BuildingBlocks.Tests.Outbox;

/// <summary>
/// The outbox is written with the state change and rolled back with it (<c>.claude/rules/messaging.md</c>,
/// "Publishing"), and nothing is published any other way.
/// </summary>
public class OutboxTests
{
    [Fact]
    public async Task A_message_commits_with_the_change_it_describes()
    {
        await using var host = await WidgetsHost.CreateAsync();

        var widgetId = await host.MakeWidgetAsync("sprocket");

        var outbox = Assert.Single(await host.OutboxAsync());
        Assert.Equal("Widgets.WidgetMade.v1", outbox.EventType);
        Assert.Equal("widgets-events", outbox.Destination);
        Assert.Equal(OutboxMessageStatus.Pending, outbox.Status);
        Assert.Contains(widgetId.ToString(), outbox.Body, StringComparison.Ordinal);
        Assert.Equal(1, await host.QueryAsync(context => context.Widgets.CountAsync()));
    }

    [Fact]
    public async Task A_rolled_back_transaction_takes_its_message_with_it()
    {
        await using var host = await WidgetsHost.CreateAsync();

        await host.InScopeAsync(async provider =>
        {
            var context = provider.GetRequiredService<WidgetsDbContext>();
            await using var transaction = await context.Database.BeginTransactionAsync();

            context.Widgets.Add(new Widget { Id = Guid.NewGuid(), Name = "gear" });
            provider.GetRequiredService<IOutbox>().Enqueue(new WidgetMadeV1(Guid.NewGuid(), "gear"));
            await context.SaveChangesAsync();

            await transaction.RollbackAsync();
        });

        Assert.Empty(await host.OutboxAsync());
        Assert.Equal(0, await host.QueryAsync(context => context.Widgets.CountAsync()));
    }

    [Fact]
    public async Task A_save_that_fails_writes_no_message()
    {
        await using var host = await WidgetsHost.CreateAsync();
        await host.MakeWidgetAsync("unique");
        var before = (await host.OutboxAsync()).Count;

        // The widget's name is unique, so this save fails, and the event enqueued beside it must not survive.
        await Assert.ThrowsAsync<DbUpdateException>(() => host.MakeWidgetAsync("unique"));

        Assert.Equal(before, (await host.OutboxAsync()).Count);
    }

    [Fact]
    public async Task A_service_cannot_publish_another_services_event()
    {
        await using var host = await WidgetsHost.CreateAsync();

        var refusal = await Assert.ThrowsAsync<InvalidOperationException>(() => host.InScopeAsync(provider =>
        {
            provider.GetRequiredService<IOutbox>().Enqueue(new GadgetRenamedV1(Guid.NewGuid(), "not ours"));
            return Task.CompletedTask;
        }));

        Assert.Contains("Gadgets", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_envelope_carries_the_owner_and_the_ordering_key_from_the_contract()
    {
        await using var host = await WidgetsHost.CreateAsync();
        var household = Guid.NewGuid();
        var widget = Guid.NewGuid();

        await host.InScopeAsync(async provider =>
        {
            var outbox = provider.GetRequiredService<IOutbox>();
            outbox.Enqueue(new WidgetMovedV1(widget, "shelf", household));
            outbox.Enqueue(new WidgetSharedV1(widget, "account-a"));
            await provider.GetRequiredService<WidgetsDbContext>().SaveChangesAsync();
        });

        var rows = await host.OutboxAsync();
        var moved = rows.Single(row => row.EventType == "Widgets.WidgetMoved.v1");
        var shared = rows.Single(row => row.EventType == "Widgets.WidgetShared.v1");

        Assert.Equal(household, moved.HouseholdId);
        Assert.Equal(widget.ToString(), moved.SessionId);
        Assert.Equal("account-a", shared.AccountId);
        Assert.Null(shared.SessionId);
    }

    [Fact]
    public async Task Messages_written_together_keep_the_order_they_were_written_in()
    {
        await using var host = await WidgetsHost.CreateAsync();

        // The clock does not move, so the outbox itself must keep them apart.
        await host.InScopeAsync(async provider =>
        {
            var outbox = provider.GetRequiredService<IOutbox>();
            for (var i = 0; i < 5; i++)
            {
                outbox.Enqueue(new WidgetMadeV1(Guid.NewGuid(), $"w{i}"));
            }

            await provider.GetRequiredService<WidgetsDbContext>().SaveChangesAsync();
        });

        var names = (await host.OutboxAsync()).Select(row => row.Body).ToList();
        for (var i = 0; i < 5; i++)
        {
            Assert.Contains($"\"w{i}\"", names[i], StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task A_message_written_while_handling_another_is_caused_by_it_and_shares_its_correlation()
    {
        await using var host = await WidgetsHost.CreateAsync();
        var inbound = Guid.NewGuid();

        using (MessageCorrelation.Begin(new InboundMessageScope(inbound, "corr-123")))
        {
            await host.MakeWidgetAsync("caused");
        }

        var row = Assert.Single(await host.OutboxAsync());
        Assert.Equal(inbound, row.CausationId);
        Assert.Equal("corr-123", row.CorrelationId);
    }
}
