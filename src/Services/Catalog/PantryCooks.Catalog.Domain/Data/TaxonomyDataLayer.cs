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
            outbox.Enqueue(ToEvent(term));
            added++;
        }

        taxonomy.StageImport(version, added, skipped, now);

        // The terms, their events and the import record in one save. Two instances loading at once both stage the
        // same version, and the import record's key is what decides between them: the loser's whole save rolls back,
        // its loader tries again and finds the version loaded.
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new TaxonomyImportResult(AlreadyApplied: false, added, skipped);
    }

    /// <summary>The event for a term as it now stands: the whole term, so a consumer needs nothing else.</summary>
    internal static TaxonomyTermChangedV1 ToEvent(TaxonomyTermRecord term) => new(
        term.Id,
        term.Facet,
        term.Key,
        term.State,
        term.Version,
        [.. term.Names.Select(name => new TaxonomyTermNameV1(name.Locale, name.Name))]);
}
