using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PantryCooks.BuildingBlocks.Persistence.Outbox;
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

    // --- The editors' taxonomy manager (AD-04, RP.4.5) ----------------------------------------------------------

    /// <summary>One page of the editors' list, by facet then key, with each term's name in <paramref name="locale"/>.</summary>
    Task<IReadOnlyList<TaxonomyTermSummaryRecord>> ListForEditorsAsync(
        string? facet, string? state, string? query, string? afterFacet, string? afterKey, int take, string locale,
        string defaultLocale, CancellationToken cancellationToken);

    /// <summary>One term with every locale's words, or null.</summary>
    Task<TaxonomyTermRecord?> FindAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The term a merged one answers as, by its name in <paramref name="locale"/>, or null.</summary>
    Task<MergedIntoTermServiceModel?> FindSurvivorAsync(
        Guid id, string locale, string defaultLocale, CancellationToken cancellationToken);

    /// <summary>Creates the term at version 1, with its event, in one save.</summary>
    Task<TaxonomyWriteResult> CreateAsync(
        Guid id, string facet, string key, TaxonomyTermDraftWords words, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Replaces the term's words, from the version it was read at, with its event, in one save.</summary>
    Task<TaxonomyWriteResult> SaveAsync(
        Guid id, int expectedVersion, TaxonomyTermDraftWords words, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Sets the term's state, from the version it was read at, with its event, in one save.</summary>
    Task<TaxonomyWriteResult> SetStateAsync(
        Guid id, int expectedVersion, string state, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// Merges the term into another of the same facet, both at the versions they were read at: the term's state
    /// becomes <c>merged</c> and its pointer the survivor, with both terms' events, in one save.
    /// </summary>
    Task<TaxonomyWriteResult> MergeAsync(
        Guid sourceId, int sourceVersion, Guid targetId, int targetVersion, DateTimeOffset now, CancellationToken cancellationToken);
}

internal sealed class TaxonomyRepository(CatalogDbContext context, IOutbox outbox) : ITaxonomyRepository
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

        return [.. terms.Select(ToDetail)];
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
        return ToDetail(term);
    }

    public void StageImport(string version, int added, int skipped, DateTimeOffset now) =>
        context.StarterImports.Add(new StarterImport { Version = version, AppliedAt = now, Added = added, Skipped = skipped });

    public async Task<IReadOnlyList<TaxonomyTermSummaryRecord>> ListForEditorsAsync(
        string? facet, string? state, string? query, string? afterFacet, string? afterKey, int take, string locale,
        string defaultLocale, CancellationToken cancellationToken)
    {
        var terms = context.TaxonomyTerms.AsNoTracking();

        if (facet is not null)
        {
            terms = terms.Where(term => term.Facet == facet);
        }

        if (state is not null)
        {
            terms = terms.Where(term => term.State == state);
        }

        if (query is not null)
        {
            // The key, or any locale's name: what an editor types is as likely to be the word on the page as the key
            // under it.
            terms = terms.Where(term => term.Key.Contains(query) || term.Names.Any(name => name.Name.Contains(query)));
        }

        if (afterFacet is not null && afterKey is not null)
        {
            terms = terms.Where(term =>
                string.Compare(term.Facet, afterFacet) > 0
                || (term.Facet == afterFacet && string.Compare(term.Key, afterKey) > 0));
        }

        var rows = await terms
            .OrderBy(term => term.Facet).ThenBy(term => term.Key)
            .Take(take)
            .Select(term => new
            {
                term.Id,
                term.Facet,
                term.Key,
                term.State,
                term.UpdatedAt,
                Name = term.Names.Where(name => name.Locale == locale).Select(name => name.Name).FirstOrDefault()
                    ?? term.Names.Where(name => name.Locale == defaultLocale).Select(name => name.Name).FirstOrDefault(),
                HasCopy = term.Names.Any(name => name.Locale == locale && name.Lede != null),
            })
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        return
        [
            .. rows.Select(row => new TaxonomyTermSummaryRecord(
                row.Id, row.Facet, row.Key, row.Name ?? row.Key, row.State, row.HasCopy, row.UpdatedAt)),
        ];
    }

    public async Task<TaxonomyTermRecord?> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        var term = await context.TaxonomyTerms.AsNoTracking()
            .Include(each => each.Names)
            .SingleOrDefaultAsync(each => each.Id == id, cancellationToken).ConfigureAwait(false);

        return term is null ? null : ToDetail(term);
    }

    public async Task<MergedIntoTermServiceModel?> FindSurvivorAsync(
        Guid id, string locale, string defaultLocale, CancellationToken cancellationToken)
    {
        var row = await context.TaxonomyTerms.AsNoTracking()
            .Where(term => term.Id == id)
            .Select(term => new
            {
                term.Id,
                term.Key,
                Name = term.Names.Where(name => name.Locale == locale).Select(name => name.Name).FirstOrDefault()
                    ?? term.Names.Where(name => name.Locale == defaultLocale).Select(name => name.Name).FirstOrDefault(),
            })
            .SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);

        return row is null ? null : new MergedIntoTermServiceModel(row.Id, row.Key, row.Name ?? row.Key);
    }

    public async Task<TaxonomyWriteResult> CreateAsync(
        Guid id, string facet, string key, TaxonomyTermDraftWords words, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (await KeyExistsAsync(facet, key, cancellationToken).ConfigureAwait(false))
        {
            return TaxonomyWriteResult.Of(TaxonomyWriteStatus.KeyTaken);
        }

        var term = new TaxonomyTerm
        {
            Id = id,
            Facet = facet,
            Key = key,
            State = Contracts.TaxonomyTermStates.Active,
            Version = 1,
            CreatedAt = now,
            UpdatedAt = now,
        };

        context.TaxonomyTerms.Add(term);
        ApplyWords(term, words);
        return await CommitAsync(term, facet, key, cancellationToken).ConfigureAwait(false);
    }

    public async Task<TaxonomyWriteResult> SaveAsync(
        Guid id, int expectedVersion, TaxonomyTermDraftWords words, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var term = await Tracked(id, cancellationToken).ConfigureAwait(false);
        if (Refusal(term, expectedVersion) is { } refused)
        {
            return refused;
        }

        ApplyWords(term!, words);
        Touch(term!, expectedVersion, now);
        return await CommitAsync(term!, facet: null, key: null, cancellationToken).ConfigureAwait(false);
    }

    public async Task<TaxonomyWriteResult> SetStateAsync(
        Guid id, int expectedVersion, string state, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var term = await Tracked(id, cancellationToken).ConfigureAwait(false);
        if (Refusal(term, expectedVersion) is { } refused)
        {
            return refused;
        }

        // Asking for the state it is already in changes nothing, raises no version and publishes no event: a second
        // press of Retire is not a change for every consumer to apply again.
        if (term!.State == state)
        {
            return new TaxonomyWriteResult(TaxonomyWriteStatus.Saved, ToDetail(term));
        }

        term.State = state;
        Touch(term, expectedVersion, now);
        return await CommitAsync(term, facet: null, key: null, cancellationToken).ConfigureAwait(false);
    }

    public async Task<TaxonomyWriteResult> MergeAsync(
        Guid sourceId, int sourceVersion, Guid targetId, int targetVersion, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var source = await Tracked(sourceId, cancellationToken).ConfigureAwait(false);
        var target = await Tracked(targetId, cancellationToken).ConfigureAwait(false);

        if (Refusal(source, sourceVersion) is { } sourceRefused)
        {
            return sourceRefused;
        }

        // The survivor changed since Business read it — retired, merged or edited meanwhile: read both again rather
        // than merging into a term that is no longer the one the editor chose.
        if (Refusal(target, targetVersion) is { } targetRefused)
        {
            return TaxonomyWriteResult.Of(TaxonomyWriteStatus.Stale);
        }

        if (target!.State != Contracts.TaxonomyTermStates.Active || target.Facet != source!.Facet)
        {
            return TaxonomyWriteResult.Of(TaxonomyWriteStatus.Stale);
        }

        source.State = Contracts.TaxonomyTermStates.Merged;
        source.MergedIntoId = targetId;
        Touch(source, sourceVersion, now);

        // The survivor's own version rises too, so a consumer re-reads it beside the term that went: its library has
        // changed even though its words have not.
        Touch(target, targetVersion, now);
        return await CommitAsync(source, facet: null, key: null, cancellationToken).ConfigureAwait(false);
    }

    private Task<TaxonomyTerm?> Tracked(Guid id, CancellationToken cancellationToken) =>
        context.TaxonomyTerms.Include(term => term.Names).SingleOrDefaultAsync(term => term.Id == id, cancellationToken);

    private Task<bool> KeyExistsAsync(string facet, string key, CancellationToken cancellationToken) =>
        context.TaxonomyTerms.AsNoTracking().AnyAsync(term => term.Facet == facet && term.Key == key, cancellationToken);

    private static TaxonomyWriteResult? Refusal(TaxonomyTerm? term, int expectedVersion) =>
        term is null ? TaxonomyWriteResult.Of(TaxonomyWriteStatus.NotFound)
        : term.State == Contracts.TaxonomyTermStates.Merged ? TaxonomyWriteResult.Of(TaxonomyWriteStatus.Merged)
        : term.Version != expectedVersion ? TaxonomyWriteResult.Of(TaxonomyWriteStatus.Stale)
        : null;

    private static void Touch(TaxonomyTerm term, int expectedVersion, DateTimeOffset now)
    {
        term.Version = expectedVersion + 1;
        term.UpdatedAt = now;
    }

    /// <summary>Writes the words onto the term's rows: a changed row is updated, never deleted and added again.</summary>
    private void ApplyWords(TaxonomyTerm term, TaxonomyTermDraftWords words)
    {
        foreach (var gone in term.Names.Where(name => !words.Words.Any(wanted => wanted.Locale == name.Locale)).ToList())
        {
            context.Remove(gone);
            term.Names.Remove(gone);
        }

        foreach (var wanted in words.Words)
        {
            var row = term.Names.FirstOrDefault(name => name.Locale == wanted.Locale);
            if (row is null)
            {
                row = new TaxonomyTermName { TermId = term.Id, Locale = wanted.Locale };
                term.Names.Add(row);
            }

            row.Name = wanted.Name;
            row.Lede = wanted.Lede;

            // Never an empty array: no copy is null, so a consumer reads "nobody has written any" rather than "the
            // copy is nothing".
            row.Paragraphs = wanted.Paragraphs.Count == 0 ? null : JsonSerializer.Serialize(wanted.Paragraphs);
        }
    }

    /// <summary>
    /// The term, its words and its event in one save (PC-141's rule). Every term this save changed is published,
    /// which on a merge is both of them.
    /// </summary>
    private async Task<TaxonomyWriteResult> CommitAsync(
        TaxonomyTerm term, string? facet, string? key, CancellationToken cancellationToken)
    {
        foreach (var changed in context.ChangeTracker.Entries<TaxonomyTerm>()
            .Where(entry => entry.State is EntityState.Added or EntityState.Modified)
            .Select(entry => entry.Entity)
            .ToList())
        {
            outbox.Enqueue(TaxonomyDataLayer.ToEvent(ToDetail(changed)));
        }

        try
        {
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return new TaxonomyWriteResult(TaxonomyWriteStatus.Saved, ToDetail(term));
        }
        catch (DbUpdateConcurrencyException)
        {
            context.ChangeTracker.Clear();
            return TaxonomyWriteResult.Of(TaxonomyWriteStatus.Stale);
        }
        catch (DbUpdateException)
        {
            context.ChangeTracker.Clear();
            if (facet is not null && key is not null && await KeyExistsAsync(facet, key, cancellationToken).ConfigureAwait(false))
            {
                return TaxonomyWriteResult.Of(TaxonomyWriteStatus.KeyTaken);
            }

            throw;
        }
    }

    internal static TaxonomyTermRecord ToDetail(TaxonomyTerm term) => new(
        term.Id,
        term.Facet,
        term.Key,
        term.State,
        term.MergedIntoId,
        term.Version,
        [.. term.Names.OrderBy(name => name.Locale, StringComparer.Ordinal).Select(ToWords)],
        term.CreatedAt,
        term.UpdatedAt);

    private static TaxonomyNameRecord ToWords(TaxonomyTermName name) => new(
        name.Locale,
        name.Name,
        name.Lede,
        name.Paragraphs is null ? [] : JsonSerializer.Deserialize<string[]>(name.Paragraphs) ?? []);



}
