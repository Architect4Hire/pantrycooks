using Microsoft.EntityFrameworkCore;
using PantryCooks.Catalog.Domain.Managers.Ingredients;
using PantryCooks.Catalog.Domain.Managers.Taxonomy;

namespace PantryCooks.Catalog.Domain.Data;

/// <summary>
/// The taxonomy's EF Core queries and staged writes (RP.1.6, RP.4.5). A write is staged here and committed by the DataLayer,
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

    /// <summary>
    /// Terms by facet and key, narrowed by <paramref name="filter"/>, with all their words (RP.4.5); every one of
    /// them when <paramref name="take"/> is null.
    /// </summary>
    Task<IReadOnlyList<TaxonomyTermRecord>> ListAsync(TaxonomyListFilter filter, int? take, CancellationToken cancellationToken);

    Task<IReadOnlyList<TaxonomyTermRecord>> FindManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>Whether the facet has a term with that key, in any state: a key is never used twice (PC-391).</summary>
    Task<bool> KeyExistsAsync(string facet, string key, CancellationToken cancellationToken);

    /// <summary>One term, tracked, with all its words; null when there is none.</summary>
    Task<TaxonomyTerm?> TrackAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Every term merged into <paramref name="survivorId"/>, tracked, with all their words.</summary>
    Task<IReadOnlyList<TaxonomyTerm>> TrackMergedIntoAsync(Guid survivorId, CancellationToken cancellationToken);

    /// <summary>The terms of <paramref name="facets"/> nobody has written hub copy for and nobody has merged away, tracked.</summary>
    Task<IReadOnlyList<TaxonomyTerm>> TrackWithoutLandingAsync(IReadOnlyCollection<string> facets, CancellationToken cancellationToken);

    /// <summary>Stages one new term at version 1. Not saved.</summary>
    TaxonomyTerm StageTerm(TaxonomyTermDraft draft, DateTimeOffset now);

    /// <summary>
    /// Makes the term's names exactly <paramref name="names"/>, and its copy exactly <paramref name="landing"/> unless
    /// that is null, which leaves it alone. Not saved.
    /// </summary>
    void StageWords(TaxonomyTerm term, IReadOnlyList<TaxonomyNameRecord> names, IReadOnlyList<TaxonomyLandingRecord>? landing);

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
        var terms = await WithWords(context.TaxonomyTerms.AsNoTracking())
            .OrderBy(term => term.Facet).ThenBy(term => term.Key)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        return [.. terms.Select(ToRecord)];
    }

    public async Task<IReadOnlyList<TaxonomyTermRecord>> ListAsync(
        TaxonomyListFilter filter, int? take, CancellationToken cancellationToken)
    {
        IQueryable<TaxonomyTerm> terms = context.TaxonomyTerms.AsNoTracking();

        if (filter.Facet is { } facet)
        {
            terms = terms.Where(term => term.Facet == facet);
        }

        if (filter.State is { } state)
        {
            terms = terms.Where(term => term.State == state);
        }

        if (filter.Query is { } query)
        {
            // Text a person typed: a percent sign of theirs is a percent sign.
            var pattern = $"%{string.Concat(query.Select(character => character is '%' or '_' or '[' or '\\' ? $"\\{character}" : $"{character}"))}%";
            terms = terms.Where(term => EF.Functions.Like(term.Key, pattern, "\\")
                || term.Names.Any(name => EF.Functions.Like(name.Name, pattern, "\\")));
        }

        if (filter.After is { } after)
        {
            var (afterFacet, afterKey) = after;
            terms = terms.Where(term => string.Compare(term.Facet, afterFacet) > 0
                || (term.Facet == afterFacet && string.Compare(term.Key, afterKey) > 0));
        }

        terms = terms.OrderBy(term => term.Facet).ThenBy(term => term.Key);
        if (take is { } most)
        {
            terms = terms.Take(most);
        }

        var rows = await WithWords(terms).ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. rows.Select(ToRecord)];
    }

    public async Task<IReadOnlyList<TaxonomyTermRecord>> FindManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
        {
            return [];
        }

        var wanted = ids.ToList();
        var terms = await WithWords(context.TaxonomyTerms.AsNoTracking().Where(term => wanted.Contains(term.Id)))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        return [.. terms.Select(ToRecord)];
    }

    public Task<bool> KeyExistsAsync(string facet, string key, CancellationToken cancellationToken) =>
        context.TaxonomyTerms.AsNoTracking().AnyAsync(term => term.Facet == facet && term.Key == key, cancellationToken);

    public Task<TaxonomyTerm?> TrackAsync(Guid id, CancellationToken cancellationToken) =>
        WithWords(context.TaxonomyTerms).SingleOrDefaultAsync(term => term.Id == id, cancellationToken);

    public async Task<IReadOnlyList<TaxonomyTerm>> TrackMergedIntoAsync(Guid survivorId, CancellationToken cancellationToken) =>
        await WithWords(context.TaxonomyTerms.Where(term => term.MergedIntoId == survivorId))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<TaxonomyTerm>> TrackWithoutLandingAsync(
        IReadOnlyCollection<string> facets, CancellationToken cancellationToken)
    {
        var wanted = facets.ToList();
        return await WithWords(context.TaxonomyTerms.Where(term => wanted.Contains(term.Facet)
                && term.State != Contracts.TaxonomyTermStates.Merged
                && !term.Landings.Any()))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task<bool> IsImportedAsync(string version, CancellationToken cancellationToken) =>
        context.StarterImports.AnyAsync(import => import.Version == version, cancellationToken);

    public async Task<HashSet<(string Facet, string Key)>> ExistingKeysAsync(CancellationToken cancellationToken) =>
        (await context.TaxonomyTerms.AsNoTracking()
            .Select(term => new { term.Facet, term.Key })
            .ToListAsync(cancellationToken).ConfigureAwait(false))
        .Select(term => (term.Facet, term.Key))
        .ToHashSet();

    public TaxonomyTerm StageTerm(TaxonomyTermDraft draft, DateTimeOffset now)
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

        StageWords(term, draft.Names, draft.Landing);
        context.TaxonomyTerms.Add(term);
        return term;
    }

    public void StageWords(TaxonomyTerm term, IReadOnlyList<TaxonomyNameRecord> names, IReadOnlyList<TaxonomyLandingRecord>? landing)
    {
        // Changed in place, so a rename writes one column rather than deleting a row and adding it again.
        var newNames = names.ToDictionary(name => name.Locale, StringComparer.Ordinal);
        foreach (var held in term.Names.ToList())
        {
            if (newNames.Remove(held.Locale, out var name))
            {
                held.Name = name.Name;
            }
            else
            {
                term.Names.Remove(held);
            }
        }

        foreach (var name in newNames.Values)
        {
            term.Names.Add(new TaxonomyTermName { TermId = term.Id, Locale = name.Locale, Name = name.Name });
        }

        if (landing is null)
        {
            return;
        }

        var newLanding = landing.ToDictionary(words => words.Locale, StringComparer.Ordinal);
        foreach (var held in term.Landings.ToList())
        {
            if (newLanding.Remove(held.Locale, out var words))
            {
                held.Lede = words.Lede;
                held.Body = words.Body;
            }
            else
            {
                term.Landings.Remove(held);
            }
        }

        foreach (var words in newLanding.Values)
        {
            term.Landings.Add(new TaxonomyTermLanding { TermId = term.Id, Locale = words.Locale, Lede = words.Lede, Body = words.Body });
        }
    }

    public void StageImport(string version, int added, int skipped, DateTimeOffset now) =>
        context.StarterImports.Add(new StarterImport { Version = version, AppliedAt = now, Added = added, Skipped = skipped });

    /// <summary>
    /// Terms with everything their event carries. Two collections read by two queries, rather than one that repeats
    /// every paragraph for every name.
    /// </summary>
    private static IQueryable<TaxonomyTerm> WithWords(IQueryable<TaxonomyTerm> terms) =>
        terms.Include(term => term.Names).Include(term => term.Landings).AsSplitQuery();

    internal static TaxonomyTermRecord ToRecord(TaxonomyTerm term) => new(
        term.Id,
        term.Facet,
        term.Key,
        term.State,
        term.Version,
        [.. term.Names.OrderBy(name => name.Locale, StringComparer.Ordinal).Select(name => new TaxonomyNameRecord(name.Locale, name.Name))],
        term.MergedIntoId,
        [.. term.Landings.OrderBy(words => words.Locale, StringComparer.Ordinal)
            .Select(words => new TaxonomyLandingRecord(words.Locale, words.Lede, words.Body))],
        term.CreatedAt,
        term.UpdatedAt);
}
