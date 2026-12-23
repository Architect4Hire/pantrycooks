using Microsoft.Extensions.Options;
using PantryCooks.BuildingBlocks.Time;

namespace PantryCooks.Search.Domain.Managers.Hubs;

/// <summary>One hub's words: the sentence under its title, and the paragraphs of its "About" section.</summary>
/// <param name="Lede">One sentence, under the title and in the page's description.</param>
/// <param name="Paragraphs">What the hub is, in prose. Never a list of the recipes: the grid below it is that.</param>
public sealed record HubWords(string Lede, IReadOnlyList<string> Paragraphs);

/// <summary>The offered term a hub's address names (RP.4.5), read on every request rather than held.</summary>
/// <param name="Key">Its own key, which is not the one asked for when that term was merged into it.</param>
/// <param name="Name">Its words, or null where Catalog has named it in no locale Search holds.</param>
/// <param name="Words">The copy its editors wrote, or null when nobody has.</param>
internal sealed record HubTerm(string Key, string? Name, HubWords? Words);

/// <summary>One term's hub, as the counting read answers it.</summary>
/// <param name="Facet">Catalog's taxonomy facet.</param>
/// <param name="Key">Its key within that facet.</param>
/// <param name="Name">Its words, or null where Catalog has named it in no locale Search holds.</param>
/// <param name="Recipes">How many published recipes in Search's copy carry it.</param>
/// <param name="Tested">How many of those the test kitchen has tested.</param>
/// <param name="Quick">How many have a total time within the quick threshold.</param>
/// <param name="LastModified">When one of them last changed, or null when none carries it.</param>
public sealed record HubCount(
    string Facet,
    string Key,
    string? Name,
    int Recipes,
    int Tested,
    int Quick,
    DateTimeOffset? LastModified);

/// <summary>
/// Every hub's figures, held for a moment between requests (RP.1.18, PC-212), as the taxonomy facets' values are
/// (PC-199).
/// </summary>
/// <remarks>
/// <para>
/// Counting the published recipes behind every active cuisine, main-ingredient and occasion term is one grouped read
/// over the recipes' terms. Every hub needs it — for its own figures and for its siblings' — and so does the browse
/// page and the sitemap, so a crawler walking 61 hubs would ask for the same answer 61 times.
/// </para>
/// <para>
/// <b>A reading already held is served while the next one is being taken.</b> Only a request that finds nothing held
/// waits for a read; the rest answer from the reading in hand, a few minutes old, rather than queueing behind a scan
/// of the library. That is what keeps one slow read from becoming a queue of slow requests, and keeps a request that
/// gives up from cancelling the read every later request is waiting on (the review).
/// </para>
/// <para>
/// <b>A failed read is remembered too.</b> Without that, a database that is refusing would be asked for the same
/// grouped scan by every hub request; with it, the next attempt waits <see cref="Backoff"/>, and a reading in hand
/// goes on being served meanwhile.
/// </para>
/// <para>
/// One instance per service, so the hold is shared by every request. The data layer owns the read behind it
/// (<c>.claude/rules/backend.md</c>).
/// </para>
/// </remarks>
internal sealed class HubCounts(IClock clock, IOptions<HubOptions> options)
{
    /// <summary>How long after a read that failed the next attempt is made.</summary>
    public static readonly TimeSpan Backoff = TimeSpan.FromSeconds(15);

    private readonly SemaphoreSlim gate = new(1, 1);

    /// <summary>The reading and its instant as one value, so a reader never sees one without the other.</summary>
    private Reading? held;

    /// <summary>When a read last failed, so a service that is refusing is not asked once per request.</summary>
    private DateTimeOffset? failedAt;

    /// <summary>
    /// The figures. From the hold while it is fresh; from <paramref name="read"/> when there is nothing to serve;
    /// and from the hold, stale, while another request is taking the reading or a failed read is backing off.
    /// </summary>
    public async Task<IReadOnlyList<HubCount>> GetAsync(
        Func<CancellationToken, Task<IReadOnlyList<HubCount>>> read, CancellationToken cancellationToken)
    {
        var reading = held;
        if (Fresh(reading))
        {
            return reading!.Counts;
        }

        // Something in hand, and someone else already reading, or a read that has just failed: answer with what is
        // held rather than waiting. A hub's figures are allowed to be a few minutes old (PC-212); a hub's page is
        // not allowed to wait on a scan of the library.
        if (reading is not null && (gate.CurrentCount == 0 || BackingOff()))
        {
            return reading.Counts;
        }

        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // Another request may have taken the reading while this one waited.
            reading = held;
            if (Fresh(reading))
            {
                return reading!.Counts;
            }

            if (reading is not null && BackingOff())
            {
                return reading.Counts;
            }

            try
            {
                held = new Reading(await read(cancellationToken).ConfigureAwait(false), clock.UtcNow);
                failedAt = null;
                return held.Counts;
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // The caller decides what a failure means — a hub's page says it could not be loaded. Remembering
                // it is what stops the next request repeating the scan.
                failedAt = clock.UtcNow;
                throw;
            }
        }
        finally
        {
            gate.Release();
        }
    }

    private bool Fresh(Reading? reading) =>
        reading is not null && clock.UtcNow - reading.At < options.Value.CountsLife;

    private bool BackingOff() => failedAt is { } at && clock.UtcNow - at < Backoff;

    private sealed record Reading(IReadOnlyList<HubCount> Counts, DateTimeOffset At);
}
