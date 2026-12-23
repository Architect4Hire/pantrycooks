using Microsoft.Extensions.Logging;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Recipes.Domain.Data;
using PantryCooks.Recipes.Domain.Managers.Taxonomy;

namespace PantryCooks.Recipes.Domain.Business;

/// <summary>
/// Keeping the projection of Catalog's managed taxonomy (RP.1.6): what a recipe's terms are checked against and drawn
/// from. Two ways in, one rule — a term is applied when its version is newer than what the projection holds.
/// </summary>
internal interface ITaxonomyProjectionBusiness
{
    /// <summary>Applies one <c>Catalog.TaxonomyTermChanged.v1</c>. Idempotent; an older version is ignored.</summary>
    /// <returns>What it did, with the reason when the term cannot be kept.</returns>
    Task<(TermApplication Outcome, string? Problem)> ApplyAsync(TaxonomyTermChangedV1 term, CancellationToken cancellationToken);

    /// <summary>
    /// Reads every term from Catalog and applies each by the same rule, so a message the broker lost is made good
    /// (PC-130). Throws when Catalog cannot be reached; the caller retries.
    /// </summary>
    /// <returns>How many terms were newer than what the projection held.</returns>
    Task<int> BackfillAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Rewrites every recipe that names a merged term to name its survivor, a page at a time (AD-04, RP.4.5).
    /// </summary>
    /// <returns>How many recipes were rewritten.</returns>
    Task<int> SweepMergesAsync(CancellationToken cancellationToken);
}

internal sealed class TaxonomyProjectionBusiness(
    ITaxonomyProjectionDataLayer taxonomy, IRecipeDataLayer recipes, ILogger<TaxonomyProjectionBusiness> logger)
    : ITaxonomyProjectionBusiness
{
    /// <summary>How many recipes one transaction rewrites, and so how many events it writes.</summary>
    internal const int MergePageSize = 100;

    /// <summary>
    /// More pages than a library of a million recipes needs: a pass that does not end is a defect, stopped rather than
    /// left to run.
    /// </summary>
    internal const int MaxMergePages = 10_000;

    public async Task<(TermApplication Outcome, string? Problem)> ApplyAsync(
        TaxonomyTermChangedV1 term, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(term);

        var update = new TermUpdate(
            term.TermId,
            term.Facet,
            term.Key,
            term.State,
            term.Version,
            [.. (term.Names ?? []).Select(name => new TermNameUpdate(name?.Locale ?? string.Empty, name?.Name ?? string.Empty))],
            TermUpdate.SurvivorOf(term.State, term.MergedIntoId));

        if (Problem(update) is { } problem)
        {
            // A producer defect, not a message to retry: the same body will be wrong however often it is delivered.
            // Nothing of it is projected; the consumer dead-letters it with this reason, where the dead-letter
            // monitoring sees it (.claude/rules/messaging.md, "Consuming").
            logger.LogError("A taxonomy term arrived that cannot be projected ({Problem}).", problem);
            return (TermApplication.Unprojectable, problem);
        }

        return await taxonomy.ApplyAsync(update, cancellationToken).ConfigureAwait(false)
            ? (TermApplication.Applied, null)
            : (TermApplication.AlreadyCurrent, null);
    }

    public async Task<int> BackfillAsync(CancellationToken cancellationToken)
    {
        var terms = await taxonomy.ReadCatalogAsync(cancellationToken).ConfigureAwait(false);
        var valid = new List<TermUpdate>(terms.Count);

        foreach (var term in terms)
        {
            if (Problem(term) is { } problem)
            {
                logger.LogError("Catalog listed a taxonomy term that cannot be projected ({Problem}); it is skipped.", problem);
                continue;
            }

            valid.Add(term);
        }

        return await taxonomy.ApplyAllAsync(valid, cancellationToken).ConfigureAwait(false);
    }

    public async Task<int> SweepMergesAsync(CancellationToken cancellationToken)
    {
        var rewritten = 0;

        for (var page = 0; page < MaxMergePages; page++)
        {
            var count = await recipes.RewriteMergedTermsPageAsync(MergePageSize, cancellationToken).ConfigureAwait(false);
            rewritten += count;

            if (count < MergePageSize)
            {
                break;
            }
        }

        return rewritten;
    }

    /// <summary>
    /// What makes a term impossible to project, or null. An id, a facet, a key, a state, a positive version, every
    /// name within the columns that hold them, and a name in the default locale. A facet or a state this service has not been taught is not a problem:
    /// it is kept, and offered nowhere (<c>.claude/rules/messaging.md</c>, "Versioning").
    /// </summary>
    internal static string? Problem(TermUpdate term)
    {
        if (term.TermId == Guid.Empty)
        {
            return "no term id";
        }

        if (string.IsNullOrWhiteSpace(term.Facet) || term.Facet.Length > TaxonomyLengths.Facet
            || string.IsNullOrWhiteSpace(term.Key) || term.Key.Length > TaxonomyLengths.Key
            || string.IsNullOrWhiteSpace(term.State) || term.State.Length > TaxonomyLengths.State)
        {
            return "a facet, key or state that is missing or too long";
        }

        if (term.Version < 1)
        {
            return "no version";
        }

        // A recipe that names it would be rewritten to name it, for ever.
        if (term.MergedIntoId == term.TermId)
        {
            return "it is merged into itself";
        }

        // Nothing would ever move its recipes, and their chip would only disappear.
        if (term.State == TaxonomyTermStates.Merged && term.MergedIntoId is null)
        {
            return "it is merged and names nothing it was merged into";
        }

        if (term.Names.Any(name => string.IsNullOrWhiteSpace(name.Locale) || name.Locale.Length > TaxonomyLengths.Locale
                || string.IsNullOrWhiteSpace(name.Name) || name.Name.Length > TaxonomyLengths.Name)
            || term.Names.Select(name => name.Locale).Distinct(StringComparer.Ordinal).Count() != term.Names.Count)
        {
            return "a name that is missing, too long or given twice";
        }

        // Catalog refuses a term without its default locale's words, and a page shows those: a term without them
        // would be drawn as its bare key.
        return term.Names.Any(name => name.Locale == TaxonomyLocales.Default)
            ? null
            : $"no name in {TaxonomyLocales.Default}";
    }
}
