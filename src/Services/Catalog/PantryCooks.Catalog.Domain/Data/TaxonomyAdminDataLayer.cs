using Microsoft.EntityFrameworkCore;
using PantryCooks.BuildingBlocks.Audit;
using PantryCooks.BuildingBlocks.Persistence.Outbox;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Catalog.Domain.Managers.Taxonomy;

namespace PantryCooks.Catalog.Domain.Data;

/// <summary>
/// The taxonomy editors' persistence operations (AD-04, RP.4.5). Each write is one <c>SaveChanges</c> — one
/// transaction — carrying the change, one audit row, and <c>Catalog.TaxonomyTermChanged.v1</c> for every term it
/// touched, so a consumer is told of exactly what was committed and a refused change leaves none of the three.
/// </summary>
internal interface ITaxonomyAdminDataLayer
{
    /// <summary>Terms in facet and key order, narrowed by <paramref name="filter"/>.</summary>
    Task<IReadOnlyList<TaxonomyTermRecord>> ListAsync(TaxonomyListFilter filter, int take, CancellationToken cancellationToken);

    /// <summary>Every offered term of a facet: what a name is checked against.</summary>
    Task<IReadOnlyList<TaxonomyTermRecord>> ListActiveAsync(string facet, CancellationToken cancellationToken);

    Task<TaxonomyTermRecord?> FindAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The terms with these ids: what a page of merged ones stand for.</summary>
    Task<IReadOnlyList<TaxonomyTermRecord>> FindManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    Task<TaxonomyWriteResult> CreateAsync(
        TaxonomyTermDraft draft, DateTimeOffset now, AdminAuditEntryDraft recorded, CancellationToken cancellationToken);

    /// <summary>Replaces the names, and the copy unless <paramref name="landing"/> is null.</summary>
    Task<TaxonomyWriteResult> SaveAsync(
        Guid id, int expectedVersion, IReadOnlyList<TaxonomyNameRecord> names, IReadOnlyList<TaxonomyLandingRecord>? landing,
        DateTimeOffset now, AdminAuditEntryDraft recorded, CancellationToken cancellationToken);

    Task<TaxonomyWriteResult> SetStateAsync(
        Guid id, int expectedVersion, string state, DateTimeOffset now, AdminAuditEntryDraft recorded, CancellationToken cancellationToken);

    /// <summary>
    /// Marks the source as standing for the target, and points every term already merged into the source straight at
    /// the target. Answers the target.
    /// </summary>
    Task<TaxonomyWriteResult> MergeAsync(
        Guid sourceId, int sourceVersion, Guid targetId, int targetVersion, DateTimeOffset now, AdminAuditEntryDraft recorded,
        CancellationToken cancellationToken);
}

internal sealed class TaxonomyAdminDataLayer(
    ITaxonomyRepository taxonomy, CatalogDbContext context, IOutbox outbox, IAdminAuditLog audit) : ITaxonomyAdminDataLayer
{
    public Task<IReadOnlyList<TaxonomyTermRecord>> ListAsync(TaxonomyListFilter filter, int take, CancellationToken cancellationToken) =>
        taxonomy.ListAsync(filter, take, cancellationToken);

    public Task<IReadOnlyList<TaxonomyTermRecord>> ListActiveAsync(string facet, CancellationToken cancellationToken) =>
        taxonomy.ListAsync(new TaxonomyListFilter(facet, TaxonomyTermStates.Active, null, null), take: null, cancellationToken);

    public async Task<TaxonomyTermRecord?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        (await taxonomy.FindManyAsync([id], cancellationToken).ConfigureAwait(false)).SingleOrDefault();

    public Task<IReadOnlyList<TaxonomyTermRecord>> FindManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        taxonomy.FindManyAsync(ids, cancellationToken);

    public async Task<TaxonomyWriteResult> CreateAsync(
        TaxonomyTermDraft draft, DateTimeOffset now, AdminAuditEntryDraft recorded, CancellationToken cancellationToken)
    {
        if (await taxonomy.KeyExistsAsync(draft.Facet, draft.Key, cancellationToken).ConfigureAwait(false))
        {
            return TaxonomyWriteResult.Of(TaxonomyWriteStatus.KeyTaken);
        }

        var term = taxonomy.StageTerm(draft, now);

        try
        {
            return await CommitAsync([term], term, recorded, cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException)
        {
            context.ChangeTracker.Clear();

            // Another editor took the key between the question and the write. Any other failure is a fault, not
            // dressed up as a conflict.
            if (await taxonomy.KeyExistsAsync(draft.Facet, draft.Key, cancellationToken).ConfigureAwait(false))
            {
                return TaxonomyWriteResult.Of(TaxonomyWriteStatus.KeyTaken);
            }

            throw;
        }
    }

    public async Task<TaxonomyWriteResult> SaveAsync(
        Guid id, int expectedVersion, IReadOnlyList<TaxonomyNameRecord> names, IReadOnlyList<TaxonomyLandingRecord>? landing,
        DateTimeOffset now, AdminAuditEntryDraft recorded, CancellationToken cancellationToken)
    {
        var term = await taxonomy.TrackAsync(id, cancellationToken).ConfigureAwait(false);
        if (Refusal(term, expectedVersion) is { } refused)
        {
            return TaxonomyWriteResult.Of(refused);
        }

        taxonomy.StageWords(term!, names, landing);
        Touch(term!, now);
        return await CommitAsync([term!], term!, recorded, cancellationToken).ConfigureAwait(false);
    }

    public async Task<TaxonomyWriteResult> SetStateAsync(
        Guid id, int expectedVersion, string state, DateTimeOffset now, AdminAuditEntryDraft recorded, CancellationToken cancellationToken)
    {
        var term = await taxonomy.TrackAsync(id, cancellationToken).ConfigureAwait(false);
        if (Refusal(term, expectedVersion) is { } refused)
        {
            return TaxonomyWriteResult.Of(refused);
        }

        if (term!.State == state)
        {
            // Already so: nothing happened, so nothing is recorded and nobody is told.
            return new TaxonomyWriteResult(TaxonomyWriteStatus.Saved, TaxonomyRepository.ToRecord(term));
        }

        term.State = state;
        Touch(term, now);
        return await CommitAsync([term], term, recorded, cancellationToken).ConfigureAwait(false);
    }

    public async Task<TaxonomyWriteResult> MergeAsync(
        Guid sourceId, int sourceVersion, Guid targetId, int targetVersion, DateTimeOffset now, AdminAuditEntryDraft recorded,
        CancellationToken cancellationToken)
    {
        var source = await taxonomy.TrackAsync(sourceId, cancellationToken).ConfigureAwait(false);
        if (Refusal(source, sourceVersion) is { } refused)
        {
            return TaxonomyWriteResult.Of(refused);
        }

        // Changed, retired or merged since Business read it: read again and choose.
        var target = await taxonomy.TrackAsync(targetId, cancellationToken).ConfigureAwait(false);
        if (target is null || target.Version != targetVersion || target.State != TaxonomyTermStates.Active)
        {
            return TaxonomyWriteResult.Of(TaxonomyWriteStatus.Stale);
        }

        // Whatever was merged into the source now stands for the target: one step, never a chain, so an old address
        // redirects once however many merges its term has been through.
        var earlier = await taxonomy.TrackMergedIntoAsync(sourceId, cancellationToken).ConfigureAwait(false);
        foreach (var merged in earlier)
        {
            merged.MergedIntoId = targetId;
            Touch(merged, now);
        }

        source!.State = TaxonomyTermStates.Merged;
        source.MergedIntoId = targetId;
        Touch(source, now);

        // The target changes only in its version, and that is the point. Two merges at once — A into B while B goes
        // into C — would each see nothing wrong and leave A standing for a term that is itself gone; moving B's
        // version makes the second of them lose the race and read again.
        Touch(target, now);

        return await CommitAsync([source, target, .. earlier], target, recorded, cancellationToken).ConfigureAwait(false);
    }

    private static TaxonomyWriteStatus? Refusal(TaxonomyTerm? term, int expectedVersion) =>
        term is null ? TaxonomyWriteStatus.NotFound
        : term.State == TaxonomyTermStates.Merged ? TaxonomyWriteStatus.Merged
        : term.Version != expectedVersion ? TaxonomyWriteStatus.Stale
        : null;

    private static void Touch(TaxonomyTerm term, DateTimeOffset now)
    {
        term.Version++;
        term.UpdatedAt = now;
    }

    /// <summary>
    /// Writes the change, each changed term's event and the audit row, all in the one save. A save another editor's
    /// overtook is stale; any other failure is the caller's to read.
    /// </summary>
    private async Task<TaxonomyWriteResult> CommitAsync(
        IReadOnlyList<TaxonomyTerm> changed, TaxonomyTerm answered, AdminAuditEntryDraft recorded, CancellationToken cancellationToken)
    {
        foreach (var term in changed)
        {
            outbox.Enqueue(TaxonomyDataLayer.ToEvent(TaxonomyRepository.ToRecord(term)));
        }

        audit.Record(recorded);

        try
        {
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return new TaxonomyWriteResult(TaxonomyWriteStatus.Saved, TaxonomyRepository.ToRecord(answered));
        }
        catch (DbUpdateConcurrencyException)
        {
            context.ChangeTracker.Clear();
            return TaxonomyWriteResult.Of(TaxonomyWriteStatus.Stale);
        }
    }
}
