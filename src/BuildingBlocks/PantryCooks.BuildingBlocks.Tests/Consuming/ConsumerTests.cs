using System.Text;
using Microsoft.EntityFrameworkCore;
using PantryCooks.BuildingBlocks.Messages;
using PantryCooks.BuildingBlocks.Messaging.Consuming;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.BuildingBlocks.Tests.Fixtures;

namespace PantryCooks.BuildingBlocks.Tests.Consuming;

/// <summary>
/// The consumer host (<c>.claude/rules/messaging.md</c>, "Consuming"): duplicate delivery, out-of-order delivery,
/// unknown fields and types, poison input dead-lettered with a reason, and transient failures retried with backoff
/// — with the handler's writes and its inbox row committing together or not at all.
/// </summary>
public class ConsumerTests
{
    [Fact]
    public async Task A_message_is_handled_and_recorded_in_the_inbox_in_one_commit()
    {
        var behaviour = new GadgetHandlerBehaviour();
        await using var host = await WidgetsHost.CreateAsync(behaviour);
        var gadget = Guid.NewGuid();
        var messageId = Guid.NewGuid();

        var result = await host.DeliverAsync(new GadgetRenamedV1(gadget, "Whisk"), envelope => envelope.MessageId = messageId);

        Assert.Equal(DeliveryKind.Completed, result.Kind);
        Assert.Equal("handled", result.Outcome);
        Assert.Equal("Whisk", (await host.QueryAsync(context => context.GadgetViews.SingleAsync())).Name);

        var inbox = await host.QueryAsync(context => context.InboxMessages.SingleAsync());
        Assert.Equal(messageId, inbox.MessageId);
        Assert.Equal("Gadgets.GadgetRenamed.v1", inbox.EventType);
        Assert.Equal("gadgets-events/subscriptions/widgets", inbox.Source);
        Assert.Equal(messageId, behaviour.LastContext!.MessageId);
    }

    [Fact]
    public async Task A_duplicate_delivery_is_completed_without_running_the_handler_again()
    {
        var behaviour = new GadgetHandlerBehaviour();
        await using var host = await WidgetsHost.CreateAsync(behaviour);
        var messageId = Guid.NewGuid();
        var message = new GadgetRenamedV1(Guid.NewGuid(), "Whisk");

        await host.DeliverAsync(message, envelope => envelope.MessageId = messageId);
        var again = await host.DeliverAsync(message, envelope => envelope.MessageId = messageId, deliveryCount: 2);

        Assert.Equal(DeliveryKind.Completed, again.Kind);
        Assert.Equal("duplicate", again.Outcome);
        Assert.Equal(1, behaviour.Calls);
        Assert.Equal(1, await host.QueryAsync(context => context.InboxMessages.CountAsync()));
    }

    [Fact]
    public async Task An_older_event_arriving_late_does_not_overwrite_a_newer_one()
    {
        await using var host = await WidgetsHost.CreateAsync();
        var gadget = Guid.NewGuid();
        var earlier = host.Clock.UtcNow;
        var later = earlier.AddMinutes(1);

        await host.DeliverAsync(new GadgetRenamedV1(gadget, "Newer"), envelope => envelope.OccurredAt = later);
        var stale = await host.DeliverAsync(new GadgetRenamedV1(gadget, "Older"), envelope => envelope.OccurredAt = earlier);

        Assert.Equal(DeliveryKind.Completed, stale.Kind);
        var view = await host.QueryAsync(context => context.GadgetViews.SingleAsync());
        Assert.Equal("Newer", view.Name);
        Assert.Equal(later, view.SourceOccurredAt);
    }

    [Fact]
    public async Task Fields_and_properties_the_consumer_does_not_know_are_ignored()
    {
        await using var host = await WidgetsHost.CreateAsync();
        var gadget = Guid.NewGuid();
        var envelope = new Envelope
        {
            MessageId = Guid.NewGuid(),
            EventType = "Gadgets.GadgetRenamed.v1",
            OccurredAt = host.Clock.UtcNow,
            CorrelationId = "c",
            Producer = "Gadgets",
        };
        envelope.Extra["SomethingNew"] = "from a newer producer";

        var body = BinaryData.FromString($$$"""{"gadgetId":"{{{gadget}}}","name":"Ladle","colour":"red","nested":{"a":1}}""");
        var result = await host.DeliverRawAsync("Gadgets.GadgetRenamed.v1", envelope.ToProperties(), body);

        Assert.Equal(DeliveryKind.Completed, result.Kind);
        Assert.Equal("handled", result.Outcome);
        Assert.Equal("Ladle", (await host.QueryAsync(context => context.GadgetViews.SingleAsync())).Name);
    }

    [Fact]
    public async Task A_type_the_service_does_not_handle_is_completed_and_ignored()
    {
        var behaviour = new GadgetHandlerBehaviour();
        await using var host = await WidgetsHost.CreateAsync(behaviour);
        var envelope = new Envelope
        {
            MessageId = Guid.NewGuid(),
            EventType = "Gadgets.GadgetPolished.v1",
            OccurredAt = host.Clock.UtcNow,
            CorrelationId = "c",
            Producer = "Gadgets",
        };

        var result = await host.DeliverRawAsync("Gadgets.GadgetPolished.v1", envelope.ToProperties(), BinaryData.FromString("{}"));

        Assert.Equal(DeliveryKind.Completed, result.Kind);
        Assert.Equal("ignored", result.Outcome);
        Assert.Equal(0, behaviour.Calls);
    }

    [Theory]
    [InlineData(MessageEnvelope.MessageId)]
    [InlineData(MessageEnvelope.EventType)]
    [InlineData(MessageEnvelope.OccurredAt)]
    [InlineData(MessageEnvelope.CorrelationId)]
    [InlineData(MessageEnvelope.Producer)]
    public async Task A_message_missing_an_envelope_property_is_dead_lettered_naming_it(string property)
    {
        await using var host = await WidgetsHost.CreateAsync();

        var result = await host.DeliverAsync(new GadgetRenamedV1(Guid.NewGuid(), "Pan"), envelope =>
        {
            switch (property)
            {
                case MessageEnvelope.MessageId: envelope.MessageId = null; break;
                case MessageEnvelope.EventType: envelope.EventType = null; break;
                case MessageEnvelope.OccurredAt: envelope.OccurredAt = null; break;
                case MessageEnvelope.CorrelationId: envelope.CorrelationId = null; break;
                case MessageEnvelope.Producer: envelope.Producer = null; break;
            }
        });

        Assert.Equal(DeliveryKind.DeadLettered, result.Kind);
        Assert.Equal(DeadLetterReasons.EnvelopeInvalid, result.Reason);
        Assert.Contains(property, result.Description, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_event_claiming_a_producer_that_does_not_own_it_is_dead_lettered()
    {
        var behaviour = new GadgetHandlerBehaviour();
        await using var host = await WidgetsHost.CreateAsync(behaviour);

        var result = await host.DeliverAsync(new GadgetRenamedV1(Guid.NewGuid(), "Pan"), envelope => envelope.Producer = "Widgets");

        Assert.Equal(DeliveryKind.DeadLettered, result.Kind);
        Assert.Equal(DeadLetterReasons.EnvelopeInvalid, result.Reason);
        Assert.Contains("Gadgets", result.Description, StringComparison.Ordinal);
        Assert.Equal(0, behaviour.Calls);
    }

    [Fact]
    public async Task A_body_that_is_not_the_contract_is_dead_lettered_without_repeating_its_content()
    {
        var behaviour = new GadgetHandlerBehaviour();
        await using var host = await WidgetsHost.CreateAsync(behaviour);
        var envelope = new Envelope
        {
            MessageId = Guid.NewGuid(),
            EventType = "Gadgets.GadgetRenamed.v1",
            OccurredAt = host.Clock.UtcNow,
            CorrelationId = "c",
            Producer = "Gadgets",
        };

        var result = await host.DeliverRawAsync(
            "Gadgets.GadgetRenamed.v1", envelope.ToProperties(),
            new BinaryData(Encoding.UTF8.GetBytes("""{"gadgetId":"secret-looking-value","name":"x"}""")));

        Assert.Equal(DeliveryKind.DeadLettered, result.Kind);
        Assert.Equal(DeadLetterReasons.BodyInvalid, result.Reason);
        Assert.DoesNotContain("secret-looking-value", result.Description, StringComparison.Ordinal);
        Assert.Equal(0, behaviour.Calls);
    }

    [Fact]
    public async Task A_message_the_handler_calls_poison_is_dead_lettered_at_once_with_its_reason()
    {
        var behaviour = new GadgetHandlerBehaviour { Throw = new PoisonMessageException("No such gadget will ever exist.") };
        await using var host = await WidgetsHost.CreateAsync(behaviour);

        var result = await host.DeliverAsync(new GadgetRenamedV1(Guid.NewGuid(), "Pan"));

        Assert.Equal(DeliveryKind.DeadLettered, result.Kind);
        Assert.Equal(DeadLetterReasons.HandlerPoison, result.Reason);
        Assert.Equal("No such gadget will ever exist.", result.Description);
        Assert.Equal(0, await host.QueryAsync(context => context.InboxMessages.CountAsync()));
    }

    [Fact]
    public async Task A_transient_failure_rolls_back_everything_the_handler_wrote_and_is_given_back_after_a_backoff()
    {
        var behaviour = new GadgetHandlerBehaviour { FailAfterWriting = true, PublishFollowUp = true };
        await using var host = await WidgetsHost.CreateAsync(behaviour);

        var first = await host.DeliverAsync(new GadgetRenamedV1(Guid.NewGuid(), "Pan"), deliveryCount: 1);
        var third = await host.DeliverAsync(new GadgetRenamedV1(Guid.NewGuid(), "Pan"), deliveryCount: 3);
        var tenth = await host.DeliverAsync(new GadgetRenamedV1(Guid.NewGuid(), "Pan"), deliveryCount: 10);

        Assert.Equal(DeliveryKind.Abandoned, first.Kind);
        Assert.Equal(TimeSpan.FromSeconds(1), first.Delay);
        Assert.Equal(TimeSpan.FromSeconds(4), third.Delay);
        Assert.Equal(TimeSpan.FromSeconds(30), tenth.Delay);

        // The projection, the follow-up message and the inbox row all went with the failure.
        Assert.Equal(0, await host.QueryAsync(context => context.GadgetViews.CountAsync()));
        Assert.Empty(await host.OutboxAsync());
        Assert.Equal(0, await host.QueryAsync(context => context.InboxMessages.CountAsync()));
    }

    [Fact]
    public async Task A_message_a_handler_publishes_is_caused_by_the_one_it_handled()
    {
        var behaviour = new GadgetHandlerBehaviour { PublishFollowUp = true };
        await using var host = await WidgetsHost.CreateAsync(behaviour);
        var messageId = Guid.NewGuid();

        await host.DeliverAsync(new GadgetRenamedV1(Guid.NewGuid(), "Pan"), envelope =>
        {
            envelope.MessageId = messageId;
            envelope.CorrelationId = "journey-42";
        });

        var followUp = Assert.Single(await host.OutboxAsync());
        Assert.Equal(messageId, followUp.CausationId);
        Assert.Equal("journey-42", followUp.CorrelationId);
    }

    [Fact]
    public async Task The_envelope_reaches_the_handler()
    {
        var behaviour = new GadgetHandlerBehaviour();
        await using var host = await WidgetsHost.CreateAsync(behaviour);
        var household = Guid.NewGuid();
        var causation = Guid.NewGuid();

        await host.DeliverAsync(new GadgetRenamedV1(Guid.NewGuid(), "Pan"), envelope =>
        {
            envelope.HouseholdId = household;
            envelope.AccountId = "account-b";
            envelope.CausationId = causation;
        }, deliveryCount: 2);

        var context = behaviour.LastContext!;
        Assert.Equal(household, context.HouseholdId);
        Assert.Equal("account-b", context.AccountId);
        Assert.Equal(causation, context.CausationId);
        Assert.Equal("Gadgets", context.Producer);
        Assert.Equal(2, context.DeliveryCount);
    }

    [Theory]
    [InlineData("complete")]
    [InlineData("dead-letter")]
    [InlineData("abandon")]
    public async Task Each_decision_reaches_the_broker_as_its_own_verb(string decision)
    {
        InboundDisposition disposition = decision switch
        {
            "complete" => new InboundDisposition.Complete("handled"),
            "dead-letter" => new InboundDisposition.DeadLetter(DeadLetterReasons.BodyInvalid, "why"),
            _ => new InboundDisposition.Abandon(TimeSpan.FromMilliseconds(20)),
        };
        var settlement = new RecordingSettlement();

        await ServiceBusConsumerHost.SettleAsync(disposition, settlement, TestContext.Current.CancellationToken);

        var expected = decision switch
        {
            "complete" => "complete",
            "dead-letter" => $"dead-letter {DeadLetterReasons.BodyInvalid} why",
            _ => "abandon",
        };
        Assert.Equal([expected], settlement.Calls);
    }

    private sealed class RecordingSettlement : IMessageSettlement
    {
        public List<string> Calls { get; } = [];

        public Task CompleteAsync()
        {
            Calls.Add("complete");
            return Task.CompletedTask;
        }

        public Task DeadLetterAsync(string reason, string description)
        {
            Calls.Add($"dead-letter {reason} {description}");
            return Task.CompletedTask;
        }

        public Task AbandonAsync()
        {
            Calls.Add("abandon");
            return Task.CompletedTask;
        }
    }
}
