using PantryCooks.Catalog.Contracts;
using PantryCooks.Search.Domain.Managers.Querying;

namespace PantryCooks.Search.Domain.Managers.Hubs;

/// <summary>
/// The three kinds of category hub (RP.1.18, BR-02): what each is called in a URL, which of Catalog's taxonomy facets
/// it browses, and which search parameter narrows a search by it.
/// </summary>
/// <remarks>
/// <para>
/// A kind's name <b>is</b> its URL segment, so <c>/cuisines/italian</c> and
/// <c>GET /api/v1/search/hubs/cuisines/italian</c> say the same word, and a page builds a hub's address from the
/// answer without a table of its own.
/// </para>
/// <para>
/// An ingredient hub is Catalog's <b>main ingredient</b> facet, not a canonical ingredient: a main ingredient is a
/// label to browse by, and nothing about allergens or a pantry is ever decided from it
/// (<c>.claude/rules/recipes.md</c>). A hub per canonical ingredient would be thousands of thin pages that could
/// never carry copy of their own, which is what RP.1.18's restriction asks for.
/// </para>
/// <para>
/// The list is closed. A fourth kind — a technique, a course — is a line here, a group of written copy, and nothing
/// else: the route, the page and the sitemap are all written against this list.
/// </para>
/// </remarks>
public static class HubKinds
{
    /// <summary>Where a dish is from: Catalog's cuisine terms.</summary>
    public const string Cuisines = "cuisines";

    /// <summary>What a dish is mostly made of: Catalog's main-ingredient terms.</summary>
    public const string Ingredients = "ingredients";

    /// <summary>Why someone is cooking: Catalog's occasion terms.</summary>
    public const string Occasions = "occasions";

    /// <summary>Every kind, in the order the browse page shows them.</summary>
    public static IReadOnlyList<string> All { get; } = [Cuisines, Ingredients, Occasions];

    /// <summary>The taxonomy facet a kind browses.</summary>
    public static IReadOnlyDictionary<string, string> FacetOf { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [Cuisines] = TaxonomyFacets.Cuisine,
        [Ingredients] = TaxonomyFacets.MainIngredient,
        [Occasions] = TaxonomyFacets.Occasion,
    };

    /// <summary>
    /// The search parameter that narrows a search to one of a kind's terms (RP.1.16's facets, with occasion and main
    /// ingredient added by this prompt): what a hub's "See all" link is built from, so every hub leads into the
    /// search where paging, sorting and the rest of the filters already live.
    /// </summary>
    public static IReadOnlyDictionary<string, string> SearchFacetOf { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [Cuisines] = SearchFacets.Cuisine,
        [Ingredients] = SearchFacets.MainIngredient,
        [Occasions] = SearchFacets.Occasion,
    };

    /// <summary>The kind a taxonomy facet is browsed as, or null for a facet no hub is built from.</summary>
    public static string? OfFacet(string facet) =>
        All.FirstOrDefault(kind => string.Equals(FacetOf[kind], facet, StringComparison.Ordinal));

    /// <summary>Whether <paramref name="kind"/> is one of the three.</summary>
    public static bool Known(string? kind) => kind is not null && All.Contains(kind, StringComparer.Ordinal);

    /// <summary>Every taxonomy facet the hubs are built from, for one read of Search's copy.</summary>
    public static IReadOnlyList<string> Facets { get; } = [.. All.Select(kind => FacetOf[kind])];

    /// <summary>The words above a kind's group on the browse page.</summary>
    public static string Heading(string kind) => kind switch
    {
        Cuisines => "By cuisine",
        Ingredients => "By main ingredient",
        _ => "By occasion",
    };

    /// <summary>What a kind's group says about itself, in one sentence.</summary>
    public static string Lede(string kind) => kind switch
    {
        Cuisines => "Where a dish comes from, as our editors tag it.",
        Ingredients => "What a dish is mostly made of. A label to browse by, not an allergen or a diet.",
        _ => "A reason to cook: a weeknight, a holiday, a crowd to feed.",
    };

    /// <summary>
    /// The words above one hub: the term's own name and what it is a library of. "Italian recipes", "Chicken
    /// recipes", "Thanksgiving recipes" — the same shape for all three kinds, because all three answer "recipes
    /// like this".
    /// </summary>
    public static string HubHeading(string name) => $"{name} recipes";

    /// <summary>How many recipes a hub shows before it sends a cook into the search (PC-211).</summary>
    public const int PageSize = 24;

    /// <summary>How many sibling hubs one hub links to: enough to browse sideways, not a second directory.</summary>
    public const int Siblings = 12;
}
