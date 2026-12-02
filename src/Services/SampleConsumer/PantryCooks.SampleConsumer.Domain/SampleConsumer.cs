using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.BuildingBlocks.Persistence.Projections;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.BuildingBlocks.Time;
using PantryCooks.SamplePublisher.Contracts;

namespace PantryCooks.SampleConsumer.Domain;

// THROWAWAY (RP.0.3): the sample consumer, deleted by the first real service (RP.0.5). It keeps a projection of the
// publisher's pings fed by SamplePublisher.Pinged.v1, and makes the one synchronous internal read the rules allow.
// The seam (.claude/rules/backend.md) is kept to one file for a sample.

/// <summary>The consumer's context: its projection of pings, and its inbox.</summary>
public sealed class SampleConsumerDbContext(DbContextOptions<SampleConsumerDbContext> options) : ServiceDbContext(options)
{
    public const string SchemaName = "sampleconsumer";

    public override string Schema => SchemaName;

    public DbSet<Pong> Pongs => Set<Pong>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfiguration(new PongConfiguration());
    }
}

internal sealed class SampleConsumerDesignTimeFactory : ServiceDesignTimeDbContextFactory<SampleConsumerDbContext>;

/// <summary>A projection row: the publisher's ping, as of the newest event this service has applied.</summary>
public class Pong
{
    public Guid PingId { get; set; }

    public string Message { get; set; } = string.Empty;

    /// <summary>The source event's <c>OccurredAt</c>: an older event never overwrites a newer one.</summary>
    public DateTimeOffset SourceOccurredAt { get; set; }

    public DateTimeOffset ReceivedAt { get; set; }
}

internal sealed class PongConfiguration : IEntityTypeConfiguration<Pong>
{
    public void Configure(EntityTypeBuilder<Pong> builder)
    {
        builder.ToTable("Pongs");
        builder.HasKey(pong => pong.PingId);
        builder.Property(pong => pong.PingId).ValueGeneratedNever();
        builder.Property(pong => pong.Message).IsRequired().HasMaxLength(200);
    }
}

public static class PongErrorCodes
{
    public const string NotFound = "sample.pong.not_found";

    /// <summary>The publisher did not answer the internal read in time. Nothing was written; try again later.</summary>
    public const string OriginUnavailable = "sample.pong.origin.unavailable";
}

public sealed record PongServiceModel(Guid PingId, string Message, DateTimeOffset SourceOccurredAt);

/// <summary>The pong beside the ping as its owner reports it now, read through one internal call.</summary>
public sealed record PongOriginServiceModel(Guid PingId, string ProjectedMessage, string OriginMessage, DateTimeOffset OriginCreatedAt);

public interface IPongFacade
{
    /// <summary>Applies a ping event to the projection, unless what it holds is newer.</summary>
    Task ApplyPingedAsync(Guid pingId, string message, DateTimeOffset occurredAt, CancellationToken cancellationToken);

    Task<OperationResult<PongServiceModel>> GetAsync(Guid pingId, CancellationToken cancellationToken);

    Task<OperationResult<PongOriginServiceModel>> GetWithOriginAsync(Guid pingId, CancellationToken cancellationToken);
}

internal sealed class PongFacade(IPongBusiness business) : IPongFacade
{
    public Task ApplyPingedAsync(Guid pingId, string message, DateTimeOffset occurredAt, CancellationToken cancellationToken) =>
        business.ApplyPingedAsync(pingId, message, occurredAt, cancellationToken);

    public Task<OperationResult<PongServiceModel>> GetAsync(Guid pingId, CancellationToken cancellationToken) =>
        business.GetAsync(pingId, cancellationToken);

    public Task<OperationResult<PongOriginServiceModel>> GetWithOriginAsync(Guid pingId, CancellationToken cancellationToken) =>
        business.GetWithOriginAsync(pingId, cancellationToken);
}

internal interface IPongBusiness
{
    Task ApplyPingedAsync(Guid pingId, string message, DateTimeOffset occurredAt, CancellationToken cancellationToken);

    Task<OperationResult<PongServiceModel>> GetAsync(Guid pingId, CancellationToken cancellationToken);

    Task<OperationResult<PongOriginServiceModel>> GetWithOriginAsync(Guid pingId, CancellationToken cancellationToken);
}

internal sealed class PongBusiness(IPongDataLayer data, IClock clock) : IPongBusiness
{
    public async Task ApplyPingedAsync(Guid pingId, string message, DateTimeOffset occurredAt, CancellationToken cancellationToken)
    {
        var held = await data.FindAsync(pingId, cancellationToken).ConfigureAwait(false);
        if (!ProjectionGuard.IsNewer(held?.SourceOccurredAt, occurredAt))
        {
            return;
        }

        await data.UpsertAsync(pingId, message, occurredAt, clock.UtcNow, cancellationToken).ConfigureAwait(false);
    }

    public async Task<OperationResult<PongServiceModel>> GetAsync(Guid pingId, CancellationToken cancellationToken) =>
        await data.FindAsync(pingId, cancellationToken).ConfigureAwait(false) is { } pong
            ? new PongServiceModel(pong.PingId, pong.Message, pong.SourceOccurredAt)
            : NotFound();

    public async Task<OperationResult<PongOriginServiceModel>> GetWithOriginAsync(Guid pingId, CancellationToken cancellationToken)
    {
        if (await data.FindAsync(pingId, cancellationToken).ConfigureAwait(false) is not { } pong)
        {
            return NotFound();
        }

        var origin = await data.ReadOriginAsync(pingId, cancellationToken).ConfigureAwait(false);
        return origin switch
        {
            OriginRead.Found(var found) => new PongOriginServiceModel(pong.PingId, pong.Message, found.Message, found.CreatedAt),
            OriginRead.Missing => NotFound(),
            _ => OperationError.Of(PongErrorCodes.OriginUnavailable, "The ping's owner did not answer. Try again later."),
        };
    }

    private static OperationError NotFound() => OperationError.Of(PongErrorCodes.NotFound, "There is no such pong.");
}

/// <summary>The outcome of the one internal read: the ping, none, or no answer.</summary>
internal abstract record OriginRead
{
    public sealed record Found(InternalPingModel Ping) : OriginRead;

    public sealed record Missing : OriginRead;

    public sealed record Unavailable : OriginRead;
}

internal interface IPongDataLayer
{
    Task<Pong?> FindAsync(Guid pingId, CancellationToken cancellationToken);

    Task UpsertAsync(Guid pingId, string message, DateTimeOffset occurredAt, DateTimeOffset receivedAt, CancellationToken cancellationToken);

    Task<OriginRead> ReadOriginAsync(Guid pingId, CancellationToken cancellationToken);
}

internal sealed class PongDataLayer(IPongRepository pongs, ISamplePublisherGateway publisher) : IPongDataLayer
{
    public Task<Pong?> FindAsync(Guid pingId, CancellationToken cancellationToken) => pongs.FindAsync(pingId, cancellationToken);

    public Task UpsertAsync(Guid pingId, string message, DateTimeOffset occurredAt, DateTimeOffset receivedAt, CancellationToken cancellationToken) =>
        pongs.UpsertAsync(pingId, message, occurredAt, receivedAt, cancellationToken);

    public Task<OriginRead> ReadOriginAsync(Guid pingId, CancellationToken cancellationToken) => publisher.ReadPingAsync(pingId, cancellationToken);
}

internal interface IPongRepository
{
    Task<Pong?> FindAsync(Guid pingId, CancellationToken cancellationToken);

    Task UpsertAsync(Guid pingId, string message, DateTimeOffset occurredAt, DateTimeOffset receivedAt, CancellationToken cancellationToken);
}

internal sealed class PongRepository(SampleConsumerDbContext context) : IPongRepository
{
    public Task<Pong?> FindAsync(Guid pingId, CancellationToken cancellationToken) =>
        context.Pongs.SingleOrDefaultAsync(pong => pong.PingId == pingId, cancellationToken);

    public async Task UpsertAsync(Guid pingId, string message, DateTimeOffset occurredAt, DateTimeOffset receivedAt, CancellationToken cancellationToken)
    {
        // The newer-than check is in the UPDATE itself, not only in the read before it: two deliveries handled at
        // once both read the same row, and a read-then-write would let the older one land last. Inside the consumer
        // host's transaction, so the projection and the inbox row still commit together.
        var updated = await context.Pongs
            .Where(pong => pong.PingId == pingId && pong.SourceOccurredAt < occurredAt)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(pong => pong.Message, message)
                    .SetProperty(pong => pong.SourceOccurredAt, occurredAt)
                    .SetProperty(pong => pong.ReceivedAt, receivedAt),
                cancellationToken)
            .ConfigureAwait(false);

        if (updated > 0 || await context.Pongs.AnyAsync(pong => pong.PingId == pingId, cancellationToken).ConfigureAwait(false))
        {
            // Updated, or the row holds something as new or newer: either way, nothing more to write.
            return;
        }

        // The first event for this ping. Two firsts racing meet on the primary key; the loser is retried by the
        // consumer host and then takes the UPDATE path above.
        context.Pongs.Add(new Pong { PingId = pingId, Message = message, SourceOccurredAt = occurredAt, ReceivedAt = receivedAt });
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>The publisher, as an external system (<c>.claude/rules/backend.md</c>, "Repository and Gateway").</summary>
internal interface ISamplePublisherGateway
{
    Task<OriginRead> ReadPingAsync(Guid pingId, CancellationToken cancellationToken);
}

internal sealed class SamplePublisherGateway(SamplePublisherInternalClient client) : ISamplePublisherGateway
{
    public async Task<OriginRead> ReadPingAsync(Guid pingId, CancellationToken cancellationToken)
    {
        try
        {
            var ping = await client.GetPingAsync(pingId, cancellationToken).ConfigureAwait(false);
            return ping is null ? new OriginRead.Missing() : new OriginRead.Found(ping);
        }
        catch (HttpRequestException)
        {
            return new OriginRead.Unavailable();
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // The resilience pipeline's timeout, not the caller giving up.
            return new OriginRead.Unavailable();
        }
    }
}

public static class SampleConsumerDomain
{
    public const string ServiceName = "SampleConsumer";

    public static TBuilder AddSampleConsumerDomain<TBuilder>(this TBuilder builder) where TBuilder : IHostApplicationBuilder
    {
        builder.AddServiceDbContext<SampleConsumerDbContext, TBuilder>(ServiceName);
        AddLayers(builder.Services);
        ProblemResults.RegisterCodes(typeof(PongErrorCodes).Assembly);
        return builder;
    }

    internal static IServiceCollection AddLayers(IServiceCollection services)
    {
        services.AddScoped<IPongFacade, PongFacade>();
        services.AddScoped<IPongBusiness, PongBusiness>();
        services.AddScoped<IPongDataLayer, PongDataLayer>();
        services.AddScoped<IPongRepository, PongRepository>();
        services.AddScoped<ISamplePublisherGateway, SamplePublisherGateway>();
        return services;
    }
}
