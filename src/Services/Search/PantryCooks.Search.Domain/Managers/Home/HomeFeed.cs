using PantryCooks.Catalog.Contracts;

namespace PantryCooks.Search.Domain.Managers.Home;

/// <summary>
/// The rows of the public home feed (RP.1.17, BR-01), in the order the page draws them: what each is called, the
/// words above it, and the search it stands for.
/// </summary>
/// <remarks>
/// <para>
/// Every row is published recipes out of Search's own copy, so a row says nothing a visitor may not read and nothing
/// personal reaches the server's HTML (<c>.claude/rules/seo-ssr.md</c>). None of them asks the engine: a row is a
/// read of Search's own tables, so the home page still draws when the engine is down, which the recipe search
/// cannot (PC-205).
/// </para>
/// <para>
/// The row keys are a closed list. A row a later prompt adds — Editorial's curation (RP.10.23, AD-07), a hub's
/// (RP.1.18) — is added here and to the page, and the answer's shape takes it without a breaking change.
/// </para>
/// </remarks>
public static class HomeFeedRows
{
    /// <summary>The most-viewed published recipes of the last week, as Recipes' funnel counted them (PC-202).</summary>
    public const string Trending = "trending";

    /// <summary>
    /// The first row as a signed-in visitor is shown it (PC-204). It holds the trending recipes until Search has a
    /// signal of its own to rank by — the fallback the restriction names — and it is said in words rather than
    /// implied, both in the row's own lede and in <c>fallbackOf</c>.
    /// </summary>
    public const string ForYou = "for-you";

    /// <summary>Published recipes carrying the season Catalog's taxonomy names for today.</summary>
    public const string Seasonal = "seasonal";

    /// <summary>Recipes the test kitchen has tested, and the editors' own.</summary>
    public const string Picks = "picks";

    /// <summary>Every row a home feed can carry, in the page's order.</summary>
    public static IReadOnlyList<string> All { get; } = [Trending, ForYou, Seasonal, Picks];

    /// <summary>How many recipes one row carries. Enough for a grid two rows deep on a wide screen.</summary>
    public const int RowSize = 8;
}

/// <summary>
/// Which of Catalog's four season terms today falls in (RP.1.17), and the hemisphere that is read for.
/// </summary>
/// <remarks>
/// <para>
/// Meteorological seasons on the server's own calendar: March to May spring, June to August summer, September to
/// November fall, December to February winter, which is how a recipe library's seasons are usually meant. The
/// southern hemisphere's are the opposite, and one home page cannot be both — so the hemisphere is configuration
/// (<c>Search:Home:Hemisphere</c>), northern by default, and the page is the same for every visitor, which is what
/// lets the edge cache it (PC-206). Reading it from a visitor's address would make the page vary by visitor and is
/// not something any field of ours may hold.
/// </para>
/// <para>
/// The season is a label to browse by. Nothing is decided from it.
/// </para>
/// </remarks>
public static class HomeSeasons
{
    public const string Spring = "spring";
    public const string Summer = "summer";
    public const string Fall = "fall";
    public const string Winter = "winter";

    /// <summary>The taxonomy facet the season term belongs to.</summary>
    public const string Facet = TaxonomyFacets.Season;

    /// <summary>The season <paramref name="instant"/> falls in, in the hemisphere asked for.</summary>
    public static string Of(DateTimeOffset instant, bool southern = false)
    {
        var northern = instant.Month switch
        {
            3 or 4 or 5 => Spring,
            6 or 7 or 8 => Summer,
            9 or 10 or 11 => Fall,
            _ => Winter,
        };

        return southern ? Opposite(northern) : northern;
    }

    /// <summary>The words a page puts above a season's row.</summary>
    public static string Heading(string season) => season switch
    {
        Spring => "In season this spring",
        Summer => "In season this summer",
        Fall => "In season this fall",
        _ => "In season this winter",
    };

    private static string Opposite(string season) => season switch
    {
        Spring => Fall,
        Summer => Winter,
        Fall => Spring,
        _ => Summer,
    };
}

/// <summary>
/// How the trending row is ordered (RP.1.17, PC-203): the week's views, weighted so a recipe published a few days
/// ago is not buried by one that has had the whole week to be read.
/// </summary>
/// <remarks>
/// <para>
/// Deterministic arithmetic in domain code, never a model (<c>.claude/rules/ai.md</c>). A score is
/// <c>views × (1 + freshness)</c>, where freshness falls linearly from 1 for a recipe published today to 0 for one
/// published <see cref="FreshDays"/> days ago or earlier — so a brand-new recipe needs half the views of an
/// established one to stand beside it, and an established one is never pushed out by age alone.
/// </para>
/// <para>
/// Equal scores are settled by the recipe published more recently, then by its id: one pass and the next put the
/// same recipes in the same order, which is what makes the row stable between passes and a test able to assert it.
/// </para>
/// <para>
/// The views are a count of pages served, and the funnel is approximate by design (RP.0.11). This is a popularity
/// order, never a figure anyone is shown.
/// </para>
/// </remarks>
public static class TrendingScore
{
    /// <summary>Over how many days a recipe's freshness weight falls to nothing.</summary>
    public const double FreshDays = 14;

    /// <summary>The score of one recipe: its views, weighted by how recently it was published.</summary>
    public static double Of(int views, DateTimeOffset publishedAt, DateTimeOffset now)
    {
        var age = (now - publishedAt).TotalDays;
        var freshness = age <= 0 ? 1 : age >= FreshDays ? 0 : 1 - (age / FreshDays);
        return views * (1 + freshness);
    }
}
