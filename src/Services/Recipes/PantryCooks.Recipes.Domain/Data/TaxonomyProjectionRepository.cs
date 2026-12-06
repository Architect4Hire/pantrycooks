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
    /// <summary>The projected terms the (facet, key) pairs name, in any state; a pair with none is absent.</summary>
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
            .Select(term => new ProjectedTermRecord(term.Id, term.Facet, term.Key, term.State))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        return [.. candidates.Where(term => wanted.Contains((term.Facet, term.Key)))];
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

        // Updated in place, so a rename (RP.4.5) changes one column rather than deleting and adding the row.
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
