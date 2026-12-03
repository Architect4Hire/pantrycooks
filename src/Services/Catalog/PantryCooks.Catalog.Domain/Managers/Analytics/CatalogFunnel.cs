using PantryCooks.BuildingBlocks.Analytics;

namespace PantryCooks.Catalog.Domain.Managers.Analytics;

/// <summary>
/// What Catalog records in the funnel (RP.0.11, NF-11): one event, for an answered ingredient lookup — a cook or a
/// recipe author asking what a word means.
/// </summary>
/// <remarks>
/// <para>
/// The type-ahead (<c>/ingredients/suggestions</c>) is deliberately **not** recorded: it answers every keystroke,
/// and an event per keystroke would be noise that says nothing a lookup does not.
/// </para>
/// <para>
/// The words typed are never recorded — no field could hold them — only how many there were and whether the
/// catalogue knew them.
/// </para>
/// </remarks>
internal static class CatalogFunnel
{
    /// <summary>Where a Catalog lookup is recorded as happening.</summary>
    public const string Surface = AnalyticsSurfaces.IngredientLookup;

    /// <summary>How many words the query had, counted for the metric and bounded by what the field allows.</summary>
    public static int TermsIn(string? query) =>
        Math.Min(
            (query ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length,
            AnalyticsPolicy.MaxTerms);
}
