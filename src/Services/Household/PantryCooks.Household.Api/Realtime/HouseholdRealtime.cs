using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;
using PantryCooks.Household.Domain.Gateways.Realtime;
using PantryCooks.Household.Domain.Managers.Realtime;

namespace PantryCooks.Household.Api.Realtime;

/// <summary>What the household's live connections are bounded by (SL-06, NF-05, RP.5.7).</summary>
public sealed class HouseholdRealtimeOptions
{
    public const string SectionName = "Realtime";

    /// <summary>
    /// How long one connection lives before it is closed and the page connects again. A connection is authorised at its
    /// handshake and not afterwards, so this is how long a session and a membership go unchecked; a reconnect is
    /// invisible to the cook, and every page re-reads when it reconnects anyway.
    /// </summary>
    [Range(1, 120)]
    public int ConnectionMinutes { get; set; } = 10;

    /// <summary>
    /// How often an open connection's membership is checked again. A connection is authorised at its handshake, and a
    /// notice names a member by the name they chose in the household, so somebody removed from it must stop being told
    /// — not in ten minutes, when their connection would have closed anyway, but within this. The check is one read of
    /// the household's own membership, in its own scope, per open page.
    /// </summary>
    [Range(5, 300)]
    public int RecheckSeconds { get; set; } = 30;

    /// <summary>
    /// How long a notice may take before it is given up on. It is sent on the write's own response path, so a backplane
    /// that has stalled would otherwise hold a cook's tick until the transport itself timed out. Liveness is what is
    /// lost when it expires, and never the write.
    /// </summary>
    [Range(100, 10_000)]
    public int AnnounceMilliseconds { get; set; } = 1_500;
}

/// <summary>
/// The household's open pages over SignalR (RP.5.7), with Redis as the backplane where one is configured, so two
/// instances of this service reach one household (<c>.claude/rules/aspire.md</c>).
/// </summary>
/// <remarks>
/// Announcing never fails a request: a cook's tick is saved whether or not the other devices hear of it, and the next
/// read is what puts them right. A broker that is down therefore costs liveness, never a write.
/// </remarks>
internal sealed class SignalRHouseholdLive(
    IHubContext<HouseholdHub> hub, IOptions<HouseholdRealtimeOptions> options, ILogger<SignalRHouseholdLive> logger)
    : IHouseholdLive
{
    public async Task AnnounceAsync(Guid householdId, HouseholdLiveNotice notice, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notice);

        // Bounded, because this runs on the write's own response path: a backplane that has stalled must not hold a
        // cook's tick open until the transport gives up on it.
        using var sending = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        sending.CancelAfter(TimeSpan.FromMilliseconds(options.Value.AnnounceMilliseconds));

        try
        {
            await hub.Clients.Group(HouseholdHub.GroupFor(householdId))
                .SendAsync(HouseholdHub.ChangedMethod, notice, sending.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // The request ended, or the send took too long. The change is written and the next read will show it.
            logger.LogDebug("Telling household {HouseholdId} about a {Change} was given up on.", householdId, notice.Change);
        }
        catch (Exception problem)
        {
            logger.LogWarning(problem, "Could not tell household {HouseholdId} about a {Change}.", householdId, notice.Change);
        }
    }
}
