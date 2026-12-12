using PantryCooks.BuildingBlocks.Analytics;
using PantryCooks.Search.Domain.Managers.Querying;

namespace PantryCooks.Search.Domain.Managers.Analytics;

/// <summary>
/// What Search records in the funnel (RP.0.11, NF-11): one event, for an answered recipe search.
/// </summary>
/// <remarks>
/// <para>
/// The words searched for are never recorded — no field could hold them (RP.0.11) — only how many there were, how
/// many filters were in force, how many recipes were found and in which order. A refused search records nothing.
/// </para>
/// <para>
/// Search has not declared <c>ErasesAnalyticsAccounts()</c>, so every row is an anonymous count whatever the caller
/// consented to (PC-82). The home feed records nothing: it is a page served, not a question asked.
/// </para>
/// </remarks>
internal static class SearchFunnel
{
    /// <summary>Where a recipe search is recorded as happening.</summary>
    public const string Surface = AnalyticsSurfaces.RecipeSearch;

    /// <summary>How many words the search had, bounded by what the field allows.</summary>
    public static int TermsIn(string? query) =>
        Math.Min(
            (query ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length,
            AnalyticsPolicy.MaxTerms);

    /// <summary>
    /// How many filters were in force: each ingredient named, in or out (RP.1.15), and each facet value chosen
    /// (RP.1.16). Which ones they were is not recorded — a diet or an allergen is never in a funnel row
    /// (<c>.claude/rules/tenancy.md</c>) — only how many.
    /// </summary>
    public static int FiltersIn(RecipeSearchServiceModel answer)
    {
        ArgumentNullException.ThrowIfNull(answer);

        var chosen = answer.Facets.Sum(facet => facet.Values.Count(value => value.Selected));
        return Math.Min(answer.Include.Count + answer.Exclude.Count + chosen, AnalyticsPolicy.MaxFilters);
    }

    /// <summary>
    /// The catalogue's name for the order a search was read in. The catalogue's list is shared across every
    /// surface, so Search's <c>quickest</c> is its <c>time</c>; an order the catalogue does not offer is left unset
    /// rather than squeezed into the nearest one.
    /// </summary>
    public static string? SortOf(string sort) => sort switch
    {
        SearchSorts.Relevance => "relevance",
        SearchSorts.Newest => "newest",
        SearchSorts.Quickest => "time",
        _ => null,
    };
}
