using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PantryCooks.BuildingBlocks.Messages;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.SamplePublisher.Contracts;
using PantryCooks.SamplePublisher.Domain;
using PantryCooks.SamplePublisher.Domain.Managers.Pings;

namespace PantryCooks.SamplePublisher.Tests.Pings;

/// <summary>
/// The producer test every event has (<c>.claude/rules/messaging.md</c>, "Testing"): <c>SamplePublisher.Pinged.v1</c>
/// is written to the outbox with the ping and never without it.
/// </summary>
public sealed class PingPublishingTests : IAsyncLifetime
{
    private ServiceTestHost<SamplePublisherDbContext> host = null!;

    public async ValueTask InitializeAsync() =>
        host = await ServiceTestHost<SamplePublisherDbContext>.CreateAsync(
            SamplePublisherDomain.ServiceName, services => SamplePublisherDomain.AddLayers(services));

    public ValueTask DisposeAsync() => host.DisposeAsync();

    private Task<BuildingBlocks.Results.OperationResult<PingServiceModel>> CreateAsync(string? message) =>
        host.InScopeAsync(provider =>
            provider.GetRequiredService<IPingFacade>().CreateAsync(new CreatePingViewModel(message), CancellationToken.None));

    [Fact]
    public async Task A_ping_is_recorded_with_its_event_and_the_event_is_sent_with_the_envelope()
    {
        var created = await CreateAsync("  hello  ");

        Assert.True(created.Succeeded);
        Assert.Equal("hello", created.Value.Message);

        await host.DispatchAsync();
        var sent = Assert.Single(host.Published);
        var pinged = JsonSerializer.Deserialize<PingedV1>(sent.Body, MessageEnvelope.JsonOptions)!;

        Assert.Equal("samplepublisher-events", sent.Destination);
        Assert.Equal("SamplePublisher.Pinged.v1", sent.EventType);
        Assert.Equal(created.Value.PingId, pinged.PingId);
        Assert.Equal("hello", pinged.Message);
        Assert.Equal("SamplePublisher", sent.Properties[MessageEnvelope.Producer]);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public async Task A_ping_that_is_refused_writes_neither_the_ping_nor_its_event(string? message)
    {
        var refused = await CreateAsync(message);

        Assert.Equal(PingErrorCodes.MessageInvalid, refused.Error!.Code);
        Assert.Equal(0, await host.QueryAsync(context => context.Pings.CountAsync()));
        Assert.Empty(await host.OutboxAsync());
    }

    [Fact]
    public async Task A_ping_rolled_back_takes_its_event_with_it()
    {
        await host.InScopeAsync(async provider =>
        {
            var context = provider.GetRequiredService<SamplePublisherDbContext>();
            await using var transaction = await context.Database.BeginTransactionAsync();
            await provider.GetRequiredService<IPingFacade>().CreateAsync(new CreatePingViewModel("lost"), CancellationToken.None);
            await transaction.RollbackAsync();
        });

        Assert.Equal(0, await host.QueryAsync(context => context.Pings.CountAsync()));
        Assert.Empty(await host.OutboxAsync());
    }

    [Fact]
    public async Task An_unknown_ping_is_not_found()
    {
        var result = await host.InScopeAsync(provider =>
            provider.GetRequiredService<IPingFacade>().GetAsync(Guid.NewGuid(), CancellationToken.None));

        Assert.Equal(PingErrorCodes.NotFound, result.Error!.Code);
    }
}
