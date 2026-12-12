using System.Globalization;
using PantryCooks.Search.Domain.Managers.Querying;

namespace PantryCooks.Search.Load;

/// <summary>One search as the load sends it.</summary>
/// <param name="Kind">What sort of search it is, for the report's breakdown.</param>
/// <param name="Words">The <c>q</c> parameter.</param>
/// <param name="Sort"><c>relevance</c>, <c>quickest</c> or <c>newest</c>.</param>
/// <param name="Offset">Where in the answer the page starts: 0, or a deep page's offset.</param>
internal sealed record LoadQuery(string Kind, string Words, string Sort, int Offset)
{
    /// <summary>The ingredients every recipe has (RP.1.15): the <c>include</c> parameters.</summary>
    public IReadOnlyList<string> Include { get; init; } = [];

    /// <summary>The ingredients no recipe has: the <c>exclude</c> parameters.</summary>
    public IReadOnlyList<string> Exclude { get; init; } = [];

    /// <summary>The facets narrowed by (RP.1.16): each facet's parameter name and its chosen values.</summary>
    public IReadOnlyList<FacetSelection> Facets { get; init; } = [];

    /// <summary>The query string Search's API is sent, a deep page's cursor written as the API writes one.</summary>
    public string PathAndQuery()
    {
        var parameters = new List<string>();
        if (Words.Length > 0)
        {
            parameters.Add($"q={Uri.EscapeDataString(Words)}");
        }

        if (Sort != SearchSorts.Relevance)
        {
            parameters.Add($"sort={Sort}");
        }

        if (Offset > 0)
        {
            parameters.Add($"cursor={SearchCursor.Write(Offset)}");
        }

        parameters.AddRange(Include.Select(word => $"include={Uri.EscapeDataString(word)}"));
        parameters.AddRange(Exclude.Select(word => $"exclude={Uri.EscapeDataString(word)}"));
        parameters.AddRange(Facets.SelectMany(facet =>
            facet.Values.Select(value => $"{facet.Facet}={Uri.EscapeDataString(value)}")));

        return parameters.Count == 0 ? "/api/v1/search/recipes" : $"/api/v1/search/recipes?{string.Join('&', parameters)}";
    }
}

/// <summary>
/// The approved query mix (RP.1.13 PC-183, RP.1.14 PC-184, RP.1.15, RP.1.16), drawn from the corpus' own vocabulary from
/// a fixed seed: 22% one common word, 20% two, 10% a typo, 10% a synonym, 10% facets, 8% three to five words, 8%
/// ingredients in and out, 5% nothing matches, 4% no words at all, 3% a deep page; 80% best match, 10% quickest, 10%
/// newest. Twenty-four results a page.
/// </summary>
/// <remarks>
/// <para>
/// RP.1.15 took its 8% from the one-word share: a common ingredient included, with no words half the time and a common
/// word the other half, and half the time another ingredient — named by a synonym where it has one — left out.
/// </para>
/// <para>
/// RP.1.16 took its 10% from the same share. <b>Every</b> search in the mix now carries the facets' counts, because
/// every first page does; the 10% is for the extra engine queries a chosen facet costs — one per facet narrowed by,
/// with its own choice dropped — which is what the panel's honest counts are paid for with. A facet query names one
/// facet half the time and two or three the rest, which is a filters panel in use.
/// </para>
/// </remarks>
internal sealed class QueryMix(SyntheticCorpus corpus, int seed)
{
    private static readonly string[] NoMatch = ["xylophone stew", "quasar tart", "zeppelin casserole", "kumquatzzz", "obsidian pie"];

    private static readonly string[] Phrases = ["one pan", "weeknight", "slow cooker", "crispy", "creamy", "spicy", "lemony"];

    private static readonly int[] DeepOffsets = [240, 480, 720, 960];

    private readonly Random random = new(seed);

    private readonly List<StarterIngredient> common = [.. corpus.Ingredients.Take(30)];

    /// <summary>The common words of six letters or more: what a typo is made from.</summary>
    private readonly List<string> longWords = [.. corpus.Ingredients.Take(30)
        .SelectMany(ingredient => ingredient.Name.Split(' '))
        .Where(part => part.Length >= 6)
        .Distinct(StringComparer.Ordinal)];

    private readonly List<string> synonyms = [.. corpus.Ingredients.SelectMany(ingredient => ingredient.Synonyms).Distinct(StringComparer.Ordinal)];

    public LoadQuery Next()
    {
        var roll = random.Next(100);
        var sort = random.Next(10) switch { 0 => SearchSorts.Quickest, 1 => SearchSorts.Newest, _ => SearchSorts.Relevance };

        return roll switch
        {
            < 22 => new("one-word", CommonWord(), sort, 0),
            < 32 => Facets(sort),
            < 40 => Ingredients(sort),
            < 60 => new("two-words", $"{CommonWord()} {CommonWord()}", sort, 0),
            < 70 => new("typo", Typo(), sort, 0),
            < 80 => new("synonym", synonyms.Count == 0 ? CommonWord() : synonyms[random.Next(synonyms.Count)], sort, 0),
            < 88 => new("several-words", $"{Phrases[random.Next(Phrases.Length)]} {CommonWord()} {CommonWord()}", sort, 0),
            < 93 => new("no-match", NoMatch[random.Next(NoMatch.Length)], sort, 0),
            < 97 => new("browse", string.Empty, sort, 0),
            _ => new("deep-page", common[random.Next(5)].Name, sort, DeepOffsets[random.Next(DeepOffsets.Length)]),
        };
    }

    /// <summary>
    /// An ingredients search (RP.1.15): "chicken breast", or "onion, no zucchini". What is left out is drawn from the
    /// less common ingredients, so the include still finds recipes; it is never the one included.
    /// </summary>
    private LoadQuery Ingredients(string sort)
    {
        var included = common[random.Next(common.Count)];
        var words = random.Next(2) == 0 ? string.Empty : CommonWord();
        if (random.Next(2) == 0)
        {
            return new("ingredients", words, sort, 0) { Include = [included.Name] };
        }

        var left = corpus.Ingredients[common.Count + random.Next(corpus.Ingredients.Count - common.Count)];
        var named = left.Synonyms.Count > 0 ? left.Synonyms[random.Next(left.Synonyms.Count)] : left.Name;
        return new("ingredients", words, sort, 0) { Include = [included.Name], Exclude = [named] };
    }

    /// <summary>
    /// A facets search (RP.1.16): a cook narrowing the library from the filters panel. One facet half the time, two or
    /// three the rest, with a common word about half the time — each value one the corpus really holds, so the answer
    /// is a page of recipes rather than an empty one.
    /// </summary>
    private LoadQuery Facets(string sort)
    {
        var choices = new List<FacetSelection>();
        var wanted = random.Next(2) == 0 ? 1 : 2 + random.Next(2);

        foreach (var facet in Pickable.OrderBy(_ => random.Next()).Take(wanted))
        {
            choices.Add(facet switch
            {
                SearchFacets.Time => new FacetSelection(facet, [Pick(SearchTimeFacet.Bands).ToString(CultureInfo.InvariantCulture)]),
                SearchFacets.Diet => new FacetSelection(facet, [Pick(SearchDietFacet.Keys)]),
                SearchFacets.Without => new FacetSelection(facet, [Pick(SearchAllergenFacet.Keys)]),
                SearchFacets.Difficulty => new FacetSelection(facet, [Pick(SearchDifficultyFacet.Keys)]),
                _ => new FacetSelection(facet, [Pick(corpus.TermKeysOf(SearchFacets.TaxonomyFacetOf[facet]))]),
            });
        }

        var words = random.Next(2) == 0 ? string.Empty : CommonWord();
        return new("facets", words, sort, 0) { Facets = choices };
    }

    /// <summary>The facets a load query may narrow by: every one the panel offers.</summary>
    private static readonly string[] Pickable = [.. SearchFacets.All];

    private T Pick<T>(IReadOnlyList<T> values) => values[random.Next(values.Count)];

    /// <summary>
    /// The engine's filter for <paramref name="query"/>'s ingredients and facets, resolved from the corpus' words and
    /// terms by Search's own rules, for the stage that asks the engine directly.
    /// </summary>
    public IReadOnlyList<FacetFilter> FacetFilters(LoadQuery query) => FacetSelections.Resolve(query.Facets);

    public IReadOnlyList<IngredientFilter> Filters(LoadQuery query)
    {
        var (tokens, _, _) = IngredientTokens.Read(query.Include, query.Exclude);
        var matches = corpus.Ingredients
            .Select(ingredient => new IngredientMatch(
                ingredient.Id, [.. tokens.Select(token => token.Word).Where(ingredient.Words.Contains)], ingredient.Words, []))
            .Where(match => match.NamedBy.Count > 0)
            .ToList();
        return IngredientTokens.Resolve(tokens, matches);
    }

    private string CommonWord() => corpus.Draw(random) is var drawn && common.Contains(drawn) ? drawn.Name : common[random.Next(common.Count)].Name;

    /// <summary>
    /// One letter dropped from the middle of a common word of six letters or more, so what is typed is still five or more:
    /// the engine forgives no typo in a word of four letters or fewer ("onon" is not "onion" to it, or to a reader), and one
    /// in a word of five to eight.
    /// </summary>
    private string Typo()
    {
        var word = longWords[random.Next(longWords.Count)];
        return word.Remove(1 + random.Next(word.Length - 2), 1);
    }
}
