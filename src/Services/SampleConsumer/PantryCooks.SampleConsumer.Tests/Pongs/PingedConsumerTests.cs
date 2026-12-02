using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PantryCooks.BuildingBlocks.Messaging.Consuming;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.SampleConsumer.Api.Handlers;
using PantryCooks.SampleConsumer.Domain;
using PantryCooks.SamplePublisher.Contracts;

namespace PantryCooks.SampleConsumer.Tests.Pongs;

/// <summary>
/// The consumer test every event has (<c>.claude/rules/messaging.md</c>, "Testing"), for
/// <c>SamplePublisher.Pinged.v1</c>: duplicate delivery, out-of-order delivery, unknown fields and poison input.
/// </summary>
/// <remarks>
/// There is no two-owner case: a ping is not household or account data. The first real consumer of owner data
/// adds one (<c>.claude/rules/tenancy.md</c>, "Required tests").
/// </remarks>
public sealed class PingedConsumerTests : IAsyncLifetime
{
    private readonly FakePublisher publisher = new();
    private ServiceTestHost<SampleConsumerDbContext> host = null!;

    public async ValueTask InitializeAsync() =>
        host = await ServiceTestHost<SampleConsumerDbContext>.CreateAsync(
            SampleConsumerDomain.ServiceName,
            services =>
            {
                SampleConsumerDomain.AddLayers(services);
                services.AddScoped<ISamplePublisherGateway>(_ => publisher);
            },
            messaging => messaging.Subscribe<PingedV1, PingedHandler>());

    public ValueTask DisposeAsync() => host.DisposeAsync();

    private Task<Pong?> PongAsync(Guid pingId) =>
        host.QueryAsync(context => context.Pongs.SingleOrDefaultAsync(pong => pong.PingId == pingId));

    [Fact]
    public async Task A_ping_is_projected_once_however_often_it_is_delivered()
    {
        var pingId = Guid.NewGuid();
        var messageId = Guid.NewGuid();

        var first = await host.DeliverAsync(new PingedV1(pingId, "hello"), envelope => envelope.MessageId = messageId);
        var again = await host.DeliverAsync(new PingedV1(pingId, "hello"), envelope => envelope.MessageId = messageId, 2);

        Assert.Equal("handled", first.Outcome);
        Assert.Equal("duplicate", again.Outcome);
        Assert.Equal("hello", (await PongAsync(pingId))!.Message);
        Assert.Equal(1, await host.InboxCountAsync());
    }

    [Fact]
    public async Task An_older_ping_event_does_not_overwrite_a_newer_one()
    {
        var pingId = Guid.NewGuid();
        var earlier = host.Clock.UtcNow;

        await host.DeliverAsync(new PingedV1(pingId, "newer"), envelope => envelope.OccurredAt = earlier.AddSeconds(5));
        await host.DeliverAsync(new PingedV1(pingId, "older"), envelope => envelope.OccurredAt = earlier);

        Assert.Equal("newer", (await PongAsync(pingId))!.Message);
    }

    [Fact]
    public async Task The_write_itself_refuses_an_older_event_that_read_the_row_before_a_newer_one_landed()
    {
        // Two deliveries handled at once both pass the read; the UPDATE's own condition is what keeps the newer.
        var pingId = Guid.NewGuid();
        var earlier = host.Clock.UtcNow;
        await host.DeliverAsync(new PingedV1(pingId, "newer"), envelope => envelope.OccurredAt = earlier.AddSeconds(5));

        await host.InScopeAsync(provider => provider.GetRequiredService<IPongRepository>()
            .UpsertAsync(pingId, "older", earlier, earlier, CancellationToken.None));

        Assert.Equal("newer", (await PongAsync(pingId))!.Message);
    }

    [Fact]
    public async Task A_field_the_consumer_does_not_know_is_ignored()
    {
        var pingId = Guid.NewGuid();
        var envelope = new Envelope
        {
            MessageId = Guid.NewGuid(),
            EventType = "SamplePublisher.Pinged.v1",
            OccurredAt = host.Clock.UtcNow,
            CorrelationId = "c",
            Producer = "SamplePublisher",
        };

        var result = await host.DeliverRawAsync(
            "SamplePublisher.Pinged.v1",
            envelope.ToProperties(),
            new BinaryData(Encoding.UTF8.GetBytes($$$"""{"pingId":"{{{pingId}}}","message":"hi","addedLater":true}""")));

        Assert.Equal("handled", result.Outcome);
        Assert.Equal("hi", (await PongAsync(pingId))!.Message);
    }

    [Fact]
    public async Task A_ping_with_no_message_is_dead_lettered_and_never_projected()
    {
        var pingId = Guid.NewGuid();

        var result = await host.DeliverAsync(new PingedV1(pingId, " "));

        Assert.Equal(DeliveryKind.DeadLettered, result.Kind);
        Assert.Equal(DeadLetterReasons.HandlerPoison, result.Reason);
        Assert.Null(await PongAsync(pingId));
    }

    [Fact]
    public async Task The_origin_read_reports_a_missing_or_silent_owner_with_its_own_code()
    {
        var pingId = Guid.NewGuid();
        await host.DeliverAsync(new PingedV1(pingId, "hello"));

        publisher.Answer = new OriginRead.Unavailable();
        var silent = await host.InScopeAsync(provider =>
            provider.GetRequiredService<IPongFacade>().GetWithOriginAsync(pingId, CancellationToken.None));

        publisher.Answer = new OriginRead.Missing();
        var missing = await host.InScopeAsync(provider =>
            provider.GetRequiredService<IPongFacade>().GetWithOriginAsync(pingId, CancellationToken.None));

        publisher.Answer = new OriginRead.Found(new InternalPingModel(pingId, "hello again", host.Clock.UtcNow));
        var found = await host.InScopeAsync(provider =>
            provider.GetRequiredService<IPongFacade>().GetWithOriginAsync(pingId, CancellationToken.None));

        Assert.Equal(PongErrorCodes.OriginUnavailable, silent.Error!.Code);
        Assert.Equal(PongErrorCodes.NotFound, missing.Error!.Code);
        Assert.Equal("hello again", found.Value!.OriginMessage);
        Assert.Equal("hello", found.Value.ProjectedMessage);
    }

    private sealed class FakePublisher : ISamplePublisherGateway
    {
        public OriginRead Answer { get; set; } = new OriginRead.Missing();

        public Task<OriginRead> ReadPingAsync(Guid pingId, CancellationToken cancellationToken) => Task.FromResult(Answer);
    }
}
