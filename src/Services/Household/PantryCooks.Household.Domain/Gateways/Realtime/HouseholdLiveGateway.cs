using Microsoft.Extensions.Logging;
using PantryCooks.Household.Domain.Managers.Realtime;

namespace PantryCooks.Household.Domain.Gateways.Realtime;

/// <summary>
/// The household's open pages (SL-06, NF-05, RP.5.7): a gateway like any other, because the connected browsers are an
/// external system and the transport that reaches them is infrastructure (<c>.claude/rules/backend.md</c>, "Repository
/// and Gateway"). A facade tells it what changed, after the change has been written.
/// </summary>
public interface IHouseholdLive
{
    /// <summary>
    /// Tells every page open on <paramref name="householdId"/>. It should neither throw nor wait long: a cook's tick is
    /// saved whether or not the other devices hear of it, and the next read is what puts them right. What it does
    /// anyway is caught where it is called (<see cref="HouseholdLive.Quietly"/>), so no implementation of this can
    /// cost a write.
    /// </summary>
    Task AnnounceAsync(Guid householdId, HouseholdLiveNotice notice, CancellationToken cancellationToken);
}

/// <summary>How a facade tells the household's pages: never at the cost of the write that has already been made.</summary>
public static class HouseholdLive
{
    /// <summary>
    /// Announces, and swallows whatever the transport does. The change is committed by the time this runs, so there is
    /// nothing to undo and nothing to report: the pages' next read is what puts them right. A cancelled request is the
    /// same — the cook has gone, and their tick is saved.
    /// </summary>
    public static async Task Quietly(
        this IHouseholdLive live, Guid householdId, HouseholdLiveNotice notice, ILogger logger, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(live);
        ArgumentNullException.ThrowIfNull(logger);

        try
        {
            await live.AnnounceAsync(householdId, notice, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception problem)
        {
            logger.LogWarning(problem, "Household {HouseholdId} was not told about a change that was made.", householdId);
        }
    }
}

/// <summary>
/// The default, for a host with no real-time transport — the domain test host, and a worker or consumer host that
/// answers no request. Nothing is connected to it, so there is nobody to tell.
/// </summary>
internal sealed class SilentHouseholdLive(ILogger<SilentHouseholdLive> logger) : IHouseholdLive
{
    public Task AnnounceAsync(Guid householdId, HouseholdLiveNotice notice, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notice);
        logger.LogDebug("No real-time transport here: {Change} went unannounced.", notice.Change);
        return Task.CompletedTask;
    }
}
