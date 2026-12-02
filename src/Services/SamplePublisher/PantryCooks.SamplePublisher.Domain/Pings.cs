using Microsoft.EntityFrameworkCore;
using PantryCooks.BuildingBlocks.Persistence.Outbox;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.BuildingBlocks.Time;
using PantryCooks.SamplePublisher.Contracts;
using PantryCooks.SamplePublisher.Domain.Managers.Pings;

namespace PantryCooks.SamplePublisher.Domain;

// THROWAWAY (RP.0.3). The seam every service uses (.claude/rules/backend.md), kept to one file for a sample:
// Controller → Facade → Business → DataLayer → Repository.

public interface IPingFacade
{
    Task<OperationResult<PingServiceModel>> CreateAsync(CreatePingViewModel input, CancellationToken cancellationToken);

    Task<OperationResult<PingServiceModel>> GetAsync(Guid pingId, CancellationToken cancellationToken);
}

internal sealed class PingFacade(IPingBusiness business) : IPingFacade
{
    public Task<OperationResult<PingServiceModel>> CreateAsync(CreatePingViewModel input, CancellationToken cancellationToken) =>
        business.CreateAsync(input.Message, cancellationToken);

    public Task<OperationResult<PingServiceModel>> GetAsync(Guid pingId, CancellationToken cancellationToken) =>
        business.GetAsync(pingId, cancellationToken);
}

internal interface IPingBusiness
{
    Task<OperationResult<PingServiceModel>> CreateAsync(string? message, CancellationToken cancellationToken);

    Task<OperationResult<PingServiceModel>> GetAsync(Guid pingId, CancellationToken cancellationToken);
}

internal sealed class PingBusiness(IPingDataLayer data, IClock clock) : IPingBusiness
{
    public async Task<OperationResult<PingServiceModel>> CreateAsync(string? message, CancellationToken cancellationToken)
    {
        var text = message?.Trim();
        if (string.IsNullOrEmpty(text) || text.Length > PingRules.MessageMaxLength)
        {
            return PingErrors.MessageInvalid();
        }

        var now = clock.UtcNow;
        var ping = new Ping { Id = Guid.CreateVersion7(now), Message = text, CreatedAt = now };

        await data.RecordAsync(ping, new PingedV1(ping.Id, ping.Message), cancellationToken).ConfigureAwait(false);
        return ToModel(ping);
    }

    public async Task<OperationResult<PingServiceModel>> GetAsync(Guid pingId, CancellationToken cancellationToken) =>
        await data.FindAsync(pingId, cancellationToken).ConfigureAwait(false) is { } ping
            ? ToModel(ping)
            : PingErrors.NotFound();

    private static PingServiceModel ToModel(Ping ping) => new(ping.Id, ping.Message, ping.CreatedAt);
}

internal interface IPingDataLayer
{
    /// <summary>Records the ping and its event in one save: both commit, or neither does.</summary>
    Task RecordAsync(Ping ping, PingedV1 pinged, CancellationToken cancellationToken);

    Task<Ping?> FindAsync(Guid pingId, CancellationToken cancellationToken);
}

internal sealed class PingDataLayer(IPingRepository pings, IOutbox outbox, SamplePublisherDbContext context) : IPingDataLayer
{
    public async Task RecordAsync(Ping ping, PingedV1 pinged, CancellationToken cancellationToken)
    {
        pings.Add(ping);
        outbox.Enqueue(pinged);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task<Ping?> FindAsync(Guid pingId, CancellationToken cancellationToken) => pings.FindAsync(pingId, cancellationToken);
}

internal interface IPingRepository
{
    void Add(Ping ping);

    Task<Ping?> FindAsync(Guid pingId, CancellationToken cancellationToken);
}

internal sealed class PingRepository(SamplePublisherDbContext context) : IPingRepository
{
    public void Add(Ping ping) => context.Pings.Add(ping);

    public Task<Ping?> FindAsync(Guid pingId, CancellationToken cancellationToken) =>
        context.Pings.AsNoTracking().SingleOrDefaultAsync(ping => ping.Id == pingId, cancellationToken);
}
