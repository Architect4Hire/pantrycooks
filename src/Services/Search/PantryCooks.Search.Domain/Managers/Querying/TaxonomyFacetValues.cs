using PantryCooks.BuildingBlocks.Time;

namespace PantryCooks.Search.Domain.Managers.Querying;

/// <summary>
/// The active terms the taxonomy facets offer, held for a moment between searches (RP.1.16, PC-199).
/// </summary>
/// <remarks>
/// <para>
/// Every search needs them twice — to say which values a request may name, and to put a word beside each count — and
/// they are a few hundred rows that change when an editor changes a term, which is rarely. Reading them on every
/// search would be one more database round trip on the hottest route in the product, for an answer that is the same
/// every time; the budget is 300 ms at p95 and it is not spent on this.
/// </para>
/// <para>
/// The staleness it buys is <see cref="Life"/> seconds of it, on top of the lag the projection already has: a term an
/// editor has just retired may be offered for that long. It is the same kind of lag as the term's own event, and the
/// recipes it describes are re-indexed by the same event, so the panel catches up with the library.
/// </para>
/// <para>
/// One instance per service, so the hold is shared by every request. The data layer owns the read behind it
/// (<c>.claude/rules/backend.md</c>: the DataLayer implements the cache-first workflow).
/// </para>
/// </remarks>
internal sealed class TaxonomyFacetValues(IClock clock)
{
    /// <summary>How long a reading is used before it is taken again.</summary>
    public static readonly TimeSpan Life = TimeSpan.FromSeconds(30);

    private readonly SemaphoreSlim gate = new(1, 1);
    private IReadOnlyList<TaxonomyFacetValue> held = [];
    private DateTimeOffset? readAt;

    /// <summary>
    /// The terms, from the hold when it is fresh and from <paramref name="read"/> when it is not. One reader takes the
    /// reading; the rest wait for it rather than each making the same query.
    /// </summary>
    public async Task<IReadOnlyList<TaxonomyFacetValue>> GetAsync(
        Func<CancellationToken, Task<IReadOnlyList<TaxonomyFacetValue>>> read, CancellationToken cancellationToken)
    {
        if (Fresh())
        {
            return held;
        }

        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // Another request may have taken the reading while this one waited.
            if (Fresh())
            {
                return held;
            }

            held = await read(cancellationToken).ConfigureAwait(false);
            readAt = clock.UtcNow;
            return held;
        }
        finally
        {
            gate.Release();
        }
    }

    private bool Fresh() => readAt is { } at && clock.UtcNow - at < Life;
}

/// <summary>One active taxonomy term a facet offers: its facet, its key and the words Catalog gave it.</summary>
/// <param name="Facet">Catalog's taxonomy facet.</param>
/// <param name="Key">Its key.</param>
/// <param name="Name">Its words, or null where Catalog has named it in no locale Search holds.</param>
/// <param name="FormerKeys">
/// The keys of the terms merged into it (RP.4.5): a search that still names one means this.
/// </param>
internal sealed record TaxonomyFacetValue(string Facet, string Key, string? Name, IReadOnlyList<string> FormerKeys);
