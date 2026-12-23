using PantryCooks.BuildingBlocks.Persistence.Outbox;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Catalog.Domain.Managers.Taxonomy;

namespace PantryCooks.Catalog.Domain.Data;

/// <summary>
/// The taxonomy's persistence operations (RP.1.6). A write is one <c>SaveChanges</c> — one transaction — carrying the
/// terms and their <c>Catalog.TaxonomyTermChanged.v1</c> events together, so a consumer is told of exactly the
/// terms that were committed (<c>.claude/rules/messaging.md</c>, "Publishing").
/// </summary>
internal interface ITaxonomyDataLayer
{
    Task<IReadOnlyList<OfferedTermRecord>> ListOfferedAsync(
        IReadOnlyList<string> facets, string locale, string defaultLocale, CancellationToken cancellationToken);

    Task<IReadOnlyList<TaxonomyTermRecord>> ListAllAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Loads one version of the starter taxonomy: each draft whose facet has no term with its key is added with its
    /// event, and the version is recorded, all in one transaction. A version already loaded writes nothing.
    /// </summary>
    Task<TaxonomyImportResult> ImportStarterAsync(
        string version, IReadOnlyList<TaxonomyTermDraft> drafts, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// Loads one version of the starter hub copy (RP.4.5): each term it names that has no copy gets it, with its event,
    /// and the version is recorded, all in one transaction. A version already loaded writes nothing.
    /// </summary>
    Task<TaxonomyImportResult> ImportStarterLandingAsync(
        string version, IReadOnlyList<(string Facet, string Key, TaxonomyLandingRecord Words)> landing, DateTimeOffset now,
        CancellationToken cancellationToken);
}

internal sealed class TaxonomyDataLayer(ITaxonomyRepository taxonomy, CatalogDbContext context, IOutbox outbox) : ITaxonomyDataLayer
{
    public Task<IReadOnlyList<OfferedTermRecord>> ListOfferedAsync(
        IReadOnlyList<string> facets, string locale, string defaultLocale, CancellationToken cancellationToken) =>
        taxonomy.ListOfferedAsync(facets, locale, defaultLocale, cancellationToken);

    public Task<IReadOnlyList<TaxonomyTermRecord>> ListAllAsync(CancellationToken cancellationToken) =>
        taxonomy.ListAllAsync(cancellationToken);

    public async Task<TaxonomyImportResult> ImportStarterAsync(
        string version, IReadOnlyList<TaxonomyTermDraft> drafts, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (await taxonomy.IsImportedAsync(version, cancellationToken).ConfigureAwait(false))
        {
            return new TaxonomyImportResult(AlreadyApplied: true, 0, 0);
        }

        var existing = await taxonomy.ExistingKeysAsync(cancellationToken).ConfigureAwait(false);
        var added = 0;
        var skipped = 0;

        foreach (var draft in drafts)
        {
            // An editor got there first with this key (RP.4.5): theirs stands, and nothing is said about it twice.
            if (!existing.Add((draft.Facet, draft.Key)))
            {
                skipped++;
                continue;
            }

            var term = taxonomy.StageTerm(draft, now);
            outbox.Enqueue(ToEvent(TaxonomyRepository.ToRecord(term)));
            added++;
        }

        taxonomy.StageImport(version, added, skipped, now);

        // The terms, their events and the import record in one save. Two instances loading at once both stage the
        // same version, and the import record's key is what decides between them: the loser's whole save rolls back,
        // its loader tries again and finds the version loaded.
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new TaxonomyImportResult(AlreadyApplied: false, added, skipped);
    }

    public async Task<TaxonomyImportResult> ImportStarterLandingAsync(
        string version, IReadOnlyList<(string Facet, string Key, TaxonomyLandingRecord Words)> landing, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (await taxonomy.IsImportedAsync(version, cancellationToken).ConfigureAwait(false))
        {
            return new TaxonomyImportResult(AlreadyApplied: true, 0, 0);
        }

        var unwritten = (await taxonomy
                .TrackWithoutLandingAsync([.. landing.Select(each => each.Facet).Distinct()], cancellationToken).ConfigureAwait(false))
            .ToDictionary(term => (term.Facet, term.Key));
        var added = 0;

        foreach (var (facet, key, words) in landing)
        {
            // An editor has written for it, or merged it away: theirs stands, and nothing is said about it.
            if (!unwritten.TryGetValue((facet, key), out var term))
            {
                continue;
            }

            var names = TaxonomyRepository.ToRecord(term).Names;
            taxonomy.StageWords(term, names, [words]);

            // A new version, as any change to a term is: it is what makes a consumer that already holds the term
            // take its words, from the event or from its backfill.
            term.Version++;
            term.UpdatedAt = now;
            outbox.Enqueue(ToEvent(TaxonomyRepository.ToRecord(term)));
            added++;
        }

        taxonomy.StageImport(version, added, landing.Count - added, now);

        // One save, as the terms' own load is. An editor's change to one of them meanwhile moves its version, which
        // fails the whole of this; the loader tries again and leaves theirs alone.
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new TaxonomyImportResult(AlreadyApplied: false, added, landing.Count - added);
    }

    /// <summary>The event for a term as it now stands: the whole term, so a consumer needs nothing else.</summary>
    internal static TaxonomyTermChangedV1 ToEvent(TaxonomyTermRecord term) => new(
        term.Id,
        term.Facet,
        term.Key,
        term.State,
        term.Version,
        [.. term.Names.Select(name => new TaxonomyTermNameV1(name.Locale, name.Name))],
        term.MergedIntoId,
        LandingOf(term));

    /// <summary>A term's hub copy as the event and the internal read both carry it; null for none.</summary>
    internal static IReadOnlyList<TaxonomyTermLandingV1>? LandingOf(TaxonomyTermRecord term) =>
        term.Landing.Count == 0
            ? null
            : [.. term.Landing.Select(words => new TaxonomyTermLandingV1(words.Locale, words.Lede, TaxonomyRules.Paragraphs(words.Body)))];
}
