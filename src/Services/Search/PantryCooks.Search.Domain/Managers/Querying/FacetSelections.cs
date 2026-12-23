namespace PantryCooks.Search.Domain.Managers.Querying;

/// <summary>One facet's chosen values as a search read them (RP.1.16), in the facet's own form and request order.</summary>
internal sealed record FacetSelection(string Facet, IReadOnlyList<string> Values);

/// <summary>
/// The rules of a search's facets (RP.1.16, SR-03): what a request may name, and what the index is asked for it.
/// Pure — the values a facet offers are <see cref="SearchFacets"/>'s and Catalog's terms, and nothing here reads the
/// index or the copy.
/// </summary>
/// <remarks>
/// A value the facet does not offer is <b>refused</b>, as every other bound of a search is (PC-183), rather than
/// quietly ignored: a cook who follows a stale link should be told the filter is not a filter, not shown an answer
/// that looks narrowed and is not. A retired taxonomy term is not offered, so a search cannot start using one — a
/// recipe that already has one keeps it and is never shown it (PC-132). A term merged into another is not offered
/// either, but its key still means something: a saved link that names it is read as the one that stands for it
/// (RP.4.5, PC-393), and the answer says which value it used.
/// </remarks>
internal static class FacetSelections
{
    /// <summary>
    /// What was asked for, each value once and in request order; or the facet whose value cannot be read and the
    /// advice for it. A blank value — a form's empty select — is no choice at all.
    /// </summary>
    /// <param name="asked">Each facet's raw values, as the request gave them.</param>
    /// <param name="offered">Each facet's values in the order it offers them, taxonomy terms included.</param>
    public static (IReadOnlyList<FacetSelection> Selections, string? Facet, string? Advice) Read(
        IReadOnlyDictionary<string, IReadOnlyList<string?>> asked,
        IReadOnlyDictionary<string, IReadOnlyList<FacetValue>> offered)
    {
        var selections = new List<FacetSelection>();

        foreach (var facet in SearchFacets.All)
        {
            if (!asked.TryGetValue(facet, out var given))
            {
                continue;
            }

            var values = new List<string>();
            foreach (var asking in given.Select(value => (value ?? string.Empty).Trim()).Where(value => value.Length > 0))
            {
                // A key a term has now comes before one it used to have, which Catalog never lets collide.
                var value = (offered[facet].FirstOrDefault(available => string.Equals(available.Value, asking, StringComparison.Ordinal))
                    ?? offered[facet].FirstOrDefault(available => available.FormerValues.Contains(asking, StringComparer.Ordinal)))?.Value;

                if (value is null)
                {
                    return ([], facet, $"Narrow by one of: {string.Join(", ", offered[facet].Select(available => available.Value))}.");
                }

                if (!values.Contains(value, StringComparer.Ordinal))
                {
                    values.Add(value);
                }
            }

            if (values.Count == 0)
            {
                continue;
            }

            var most = SearchFacets.MaxValues(facet);
            if (values.Count > most)
            {
                return ([], facet, most == 1
                    ? "Narrow by one value of this filter at a time."
                    : $"Narrow by at most {most.ToString(System.Globalization.CultureInfo.InvariantCulture)} values of this filter.");
            }

            selections.Add(new FacetSelection(facet, values));
        }

        return (selections, null, null);
    }

    /// <summary>
    /// What the index is asked for the selections: each facet's values in the index's own form, and whether a recipe
    /// must carry every one of them or one of them.
    /// </summary>
    /// <remarks>
    /// A diet asked for and an allergen left out <b>stack</b>: "vegan and gluten-free" means both, and "no milk, no
    /// wheat" means neither, because every one of those is a thing a cook cannot eat. A time band, a cuisine, a
    /// course, a main ingredient, an occasion, a piece of equipment or a difficulty answers one question, so one
    /// value is all a search may name.
    /// </remarks>
    public static IReadOnlyList<FacetFilter> Resolve(IReadOnlyList<FacetSelection> selections) =>
        [.. selections.Select(selection => new FacetFilter(
            selection.Facet,
            SearchFacets.FieldOf(selection.Facet),
            [.. selection.Values.Select(value => SearchFacets.IndexValue(selection.Facet, value))],
            All: selection.Facet is SearchFacets.Diet or SearchFacets.Without))];
}

/// <summary>One value a facet offers: its own form and the words a page shows for it.</summary>
/// <param name="Value">Its own form, as a request names it and the answer gives it back.</param>
/// <param name="Label">The words beside it.</param>
internal sealed record FacetValue(string Value, string Label)
{
    /// <summary>What else a request may call it: the keys of the taxonomy terms merged into this one (RP.4.5).</summary>
    public IReadOnlyList<string> FormerValues { get; init; } = [];
}
