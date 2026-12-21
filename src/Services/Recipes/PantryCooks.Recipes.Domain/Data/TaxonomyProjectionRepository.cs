using Microsoft.EntityFrameworkCore;
using PantryCooks.BuildingBlocks.Persistence.Projections;
using PantryCooks.Recipes.Domain.Managers.Taxonomy;

namespace PantryCooks.Recipes.Domain.Data;

/// <summary>
/// The projection of Catalog's taxonomy (RP.1.6): the terms a recipe's keys are checked against, and the writes an
/// event or the backfill makes. A write is staged here and committed by the DataLayer.
/// </summary>
internal interface ITaxonomyProjectionRepository
{
    /// <summary>
    /// The projected terms the (facet, key) pairs name, in any state; a pair with none is absent. A key whose term was
    /// merged away answers with the term that stands for it (RP.4.5), so a form opened before the merge still saves —
    /// and so no save can put back a reference the merge sweep has just moved.
    /// </summary>
    Task<IReadOnlyList<ProjectedTermRecord>> FindAsync(
        IReadOnlyCollection<(string Facet, string Key)> keys, CancellationToken cancellationToken);

    /// <summary>
    /// Stages <paramref name="update"/> when it is newer than the row it would replace, or when there is none. Not
    /// saved. False when the projection already holds this version or a newer one.
    /// </summary>
    Task<bool> StageAsync(TermUpdate update, CancellationToken cancellationToken);
}

internal sealed class TaxonomyProjectionRepository(RecipesDbContext context) : ITaxonomyProjectionRepository
{
    private const int MaxMergeSteps = 5;

    public async Task<IReadOnlyList<ProjectedTermRecord>> FindAsync(
        IReadOnlyCollection<(string Facet, string Key)> keys, CancellationToken cancellationToken)
    {
        if (keys.Count == 0)
        {
            return [];
        }

        var facets = keys.Select(pair => pair.Facet).Distinct(StringComparer.Ordinal).ToList();
        var names = keys.Select(pair => pair.Key).Distinct(StringComparer.Ordinal).ToList();
        var wanted = keys.ToHashSet();

        // Narrowed in SQL by facet and key separately, then to the exact pairs here: a few dozen rows at most.
        var candidates = await context.TaxonomyTerms.AsNoTracking()
            .Where(term => facets.Contains(term.Facet) && names.Contains(term.Key))
            .Select(term => new { term.Id, term.Facet, term.Key, term.State, term.MergedIntoId })
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var found = candidates
            .Where(term => wanted.Contains((term.Facet, term.Key)))
            .Select(term => (Term: new ProjectedTermRecord(term.Id, term.Facet, term.Key, term.State), term.MergedIntoId))
            .ToList();

        // Catalog names the last survivor, so this is one step; it is followed for a few because two of its events
        // may still be in flight, each true when it was written. A survivor that has not arrived leaves the merged
        // term as it is, which may not be added.
        for (var step = 0; step < MaxMergeSteps && found.Any(each => each.MergedIntoId is not null); step++)
        {
            var survivorIds = found.Select(each => each.MergedIntoId).OfType<Guid>().Distinct().ToList();
            var survivors = await context.TaxonomyTerms.AsNoTracking()
                .Where(term => survivorIds.Contains(term.Id))
                .ToDictionaryAsync(term => term.Id, cancellationToken).ConfigureAwait(false);

            found =
            [
                .. found.Select(each => each.MergedIntoId is { } into && survivors.TryGetValue(into, out var survivor)
                    ? (each.Term with { Id = survivor.Id, State = survivor.State }, survivor.MergedIntoId)
                    : (each.Term, (Guid?)null)),
            ];
        }

        return [.. found.Select(each => each.Term)];
    }

    public async Task<bool> StageAsync(TermUpdate update, CancellationToken cancellationToken)
    {
        var existing = await context.TaxonomyTerms
            .Include(term => term.Names)
            .SingleOrDefaultAsync(term => term.Id == update.TermId, cancellationToken).ConfigureAwait(false);

        // The same version again, or an older one arriving late: nothing to apply. A delivery and the backfill carry
        // the same version for the same term, so whichever comes second does nothing (ProjectionGuard).
        if (!ProjectionGuard.IsNewer(existing?.Version, update.Version))
        {
            return false;
        }

        if (existing is null)
        {
            existing = new TaxonomyTerm { Id = update.TermId };
            context.TaxonomyTerms.Add(existing);
        }

        existing.Facet = update.Facet;
        existing.Key = update.Key;
        existing.State = update.State;
        existing.Version = update.Version;
        existing.MergedIntoId = update.MergedIntoId;

        // Updated in place, so a rename changes one column rather than deleting and adding the row.
        var wanted = update.Names.ToDictionary(name => name.Locale, name => name.Name, StringComparer.Ordinal);

        foreach (var name in existing.Names.ToList())
        {
            if (wanted.Remove(name.Locale, out var words))
            {
                name.Name = words;
            }
            else
            {
                existing.Names.Remove(name);
            }
        }

        foreach (var (locale, words) in wanted)
        {
            existing.Names.Add(new TaxonomyTermName { TermId = update.TermId, Locale = locale, Name = words });
        }

        return true;
    }
}
