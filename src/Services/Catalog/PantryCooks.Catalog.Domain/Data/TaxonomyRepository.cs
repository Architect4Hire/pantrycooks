using Microsoft.EntityFrameworkCore;
using PantryCooks.Catalog.Domain.Managers.Ingredients;
using PantryCooks.Catalog.Domain.Managers.Taxonomy;

namespace PantryCooks.Catalog.Domain.Data;

/// <summary>
/// The taxonomy's EF Core queries and staged writes (RP.1.6). A write is staged here and committed by the DataLayer,
/// which puts each term's event in the outbox before the one <c>SaveChanges</c> that writes both.
/// </summary>
internal interface ITaxonomyRepository
{
    /// <summary>Active terms of <paramref name="facets"/>, each with its name in <paramref name="locale"/> or the default's.</summary>
    Task<IReadOnlyList<OfferedTermRecord>> ListOfferedAsync(
        IReadOnlyList<string> facets, string locale, string defaultLocale, CancellationToken cancellationToken);

    /// <summary>Every term in every state, with all its names, by facet and key.</summary>
    Task<IReadOnlyList<TaxonomyTermRecord>> ListAllAsync(CancellationToken cancellationToken);

    Task<bool> IsImportedAsync(string version, CancellationToken cancellationToken);

    /// <summary>Which (facet, key) pairs already have a term.</summary>
    Task<HashSet<(string Facet, string Key)>> ExistingKeysAsync(CancellationToken cancellationToken);

    /// <summary>Stages one new term at version 1. Not saved.</summary>
    TaxonomyTermRecord StageTerm(TaxonomyTermDraft draft, DateTimeOffset now);

    /// <summary>Stages the record that <paramref name="version"/> was loaded. Not saved.</summary>
    void StageImport(string version, int added, int skipped, DateTimeOffset now);
}

internal sealed class TaxonomyRepository(CatalogDbContext context) : ITaxonomyRepository
{
    public async Task<IReadOnlyList<OfferedTermRecord>> ListOfferedAsync(
        IReadOnlyList<string> facets, string locale, string defaultLocale, CancellationToken cancellationToken)
    {
        var wanted = facets.ToList();

        var rows = await context.TaxonomyTerms.AsNoTracking()
            .Where(term => term.State == Contracts.TaxonomyTermStates.Active && wanted.Contains(term.Facet))
            .Select(term => new
            {
                term.Facet,
                term.Key,
                Name = term.Names.Where(name => name.Locale == locale).Select(name => name.Name).FirstOrDefault()
                    ?? term.Names.Where(name => name.Locale == defaultLocale).Select(name => name.Name).FirstOrDefault(),
            })
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        // A term always has its default locale's words (Business refuses one without), so the fallback is the key only
        // for a row an editor's tool wrote around that rule.
        return [.. rows.Select(row => new OfferedTermRecord(row.Facet, row.Key, row.Name ?? row.Key))];
    }

    public async Task<IReadOnlyList<TaxonomyTermRecord>> ListAllAsync(CancellationToken cancellationToken)
    {
        var terms = await context.TaxonomyTerms.AsNoTracking()
            .Include(term => term.Names)
            .OrderBy(term => term.Facet).ThenBy(term => term.Key)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        return [.. terms.Select(ToRecord)];
    }

    public Task<bool> IsImportedAsync(string version, CancellationToken cancellationToken) =>
        context.StarterImports.AnyAsync(import => import.Version == version, cancellationToken);

    public async Task<HashSet<(string Facet, string Key)>> ExistingKeysAsync(CancellationToken cancellationToken) =>
        (await context.TaxonomyTerms.AsNoTracking()
            .Select(term => new { term.Facet, term.Key })
            .ToListAsync(cancellationToken).ConfigureAwait(false))
        .Select(term => (term.Facet, term.Key))
        .ToHashSet();

    public TaxonomyTermRecord StageTerm(TaxonomyTermDraft draft, DateTimeOffset now)
    {
        var term = new TaxonomyTerm
        {
            Id = draft.Id,
            Facet = draft.Facet,
            Key = draft.Key,
            State = Contracts.TaxonomyTermStates.Active,
            Version = 1,
            CreatedAt = now,
            UpdatedAt = now,
        };

        foreach (var name in draft.Names)
        {
            term.Names.Add(new TaxonomyTermName { TermId = draft.Id, Locale = name.Locale, Name = name.Name });
        }

        context.TaxonomyTerms.Add(term);
        return ToRecord(term);
    }

    public void StageImport(string version, int added, int skipped, DateTimeOffset now) =>
        context.StarterImports.Add(new StarterImport { Version = version, AppliedAt = now, Added = added, Skipped = skipped });

    private static TaxonomyTermRecord ToRecord(TaxonomyTerm term) => new(
        term.Id,
        term.Facet,
        term.Key,
        term.State,
        term.Version,
        [.. term.Names.OrderBy(name => name.Locale, StringComparer.Ordinal).Select(name => new TaxonomyNameRecord(name.Locale, name.Name))]);
}
