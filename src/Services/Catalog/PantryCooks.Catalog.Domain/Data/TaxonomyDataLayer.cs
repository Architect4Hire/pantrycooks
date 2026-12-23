using PantryCooks.BuildingBlocks.Audit;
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

    // --- The editors' taxonomy manager (AD-04, RP.4.5). Each write records the admin action Business decided,
    // immediately before the write that commits it and inside its transaction (RP.3.1, AD-09).

    Task<IReadOnlyList<TaxonomyTermSummaryRecord>> ListForEditorsAsync(
        string? facet, string? state, string? query, string? afterFacet, string? afterKey, int take, string locale,
        string defaultLocale, CancellationToken cancellationToken);

    Task<TaxonomyTermRecord?> FindAsync(Guid id, CancellationToken cancellationToken);

    Task<MergedIntoTermServiceModel?> FindSurvivorAsync(
        Guid id, string locale, string defaultLocale, CancellationToken cancellationToken);

    Task<TaxonomyWriteResult> CreateAsync(
        Guid id, string facet, string key, TaxonomyTermDraftWords words, DateTimeOffset now, AdminAuditEntryDraft audit,
        CancellationToken cancellationToken);

    Task<TaxonomyWriteResult> SaveAsync(
        Guid id, int expectedVersion, TaxonomyTermDraftWords words, DateTimeOffset now, AdminAuditEntryDraft audit,
        CancellationToken cancellationToken);

    Task<TaxonomyWriteResult> SetStateAsync(
        Guid id, int expectedVersion, string state, DateTimeOffset now, AdminAuditEntryDraft audit,
        CancellationToken cancellationToken);

    Task<TaxonomyWriteResult> MergeAsync(
        Guid sourceId, int sourceVersion, Guid targetId, int targetVersion, DateTimeOffset now, AdminAuditEntryDraft audit,
        CancellationToken cancellationToken);
}

internal sealed class TaxonomyDataLayer(
    ITaxonomyRepository taxonomy, CatalogDbContext context, IOutbox outbox, IAdminAuditLog audit) : ITaxonomyDataLayer
{
    public Task<IReadOnlyList<TaxonomyTermSummaryRecord>> ListForEditorsAsync(
        string? facet, string? state, string? query, string? afterFacet, string? afterKey, int take, string locale,
        string defaultLocale, CancellationToken cancellationToken) =>
        taxonomy.ListForEditorsAsync(facet, state, query, afterFacet, afterKey, take, locale, defaultLocale, cancellationToken);

    public Task<TaxonomyTermRecord?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        taxonomy.FindAsync(id, cancellationToken);

    public Task<MergedIntoTermServiceModel?> FindSurvivorAsync(
        Guid id, string locale, string defaultLocale, CancellationToken cancellationToken) =>
        taxonomy.FindSurvivorAsync(id, locale, defaultLocale, cancellationToken);

    public Task<TaxonomyWriteResult> CreateAsync(
        Guid id, string facet, string key, TaxonomyTermDraftWords words, DateTimeOffset now, AdminAuditEntryDraft recorded,
        CancellationToken cancellationToken)
    {
        audit.Record(recorded);
        return taxonomy.CreateAsync(id, facet, key, words, now, cancellationToken);
    }

    public Task<TaxonomyWriteResult> SaveAsync(
        Guid id, int expectedVersion, TaxonomyTermDraftWords words, DateTimeOffset now, AdminAuditEntryDraft recorded,
        CancellationToken cancellationToken)
    {
        audit.Record(recorded);
        return taxonomy.SaveAsync(id, expectedVersion, words, now, cancellationToken);
    }

    public Task<TaxonomyWriteResult> SetStateAsync(
        Guid id, int expectedVersion, string state, DateTimeOffset now, AdminAuditEntryDraft recorded,
        CancellationToken cancellationToken)
    {
        audit.Record(recorded);
        return taxonomy.SetStateAsync(id, expectedVersion, state, now, cancellationToken);
    }

    public Task<TaxonomyWriteResult> MergeAsync(
        Guid sourceId, int sourceVersion, Guid targetId, int targetVersion, DateTimeOffset now, AdminAuditEntryDraft recorded,
        CancellationToken cancellationToken)
    {
        audit.Record(recorded);
        return taxonomy.MergeAsync(sourceId, sourceVersion, targetId, targetVersion, now, cancellationToken);
    }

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
        [
            .. term.Names.Select(name => new TaxonomyTermNameV1(
                name.Locale, name.Name, name.Lede, name.Paragraphs.Count == 0 ? null : name.Paragraphs)),
        ],
        term.MergedIntoId);
}
