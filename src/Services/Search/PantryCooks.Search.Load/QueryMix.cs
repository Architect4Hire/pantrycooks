using PantryCooks.Search.Domain.Managers.Querying;

namespace PantryCooks.Search.Load;

/// <summary>One search as the load sends it.</summary>
/// <param name="Kind">What sort of search it is, for the report's breakdown.</param>
/// <param name="Words">The <c>q</c> parameter.</param>
/// <param name="Sort"><c>relevance</c>, <c>quickest</c> or <c>newest</c>.</param>
/// <param name="Offset">Where in the answer the page starts: 0, or a deep page's offset.</param>
internal sealed record LoadQuery(string Kind, string Words, string Sort, int Offset)
{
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

        return parameters.Count == 0 ? "/api/v1/search/recipes" : $"/api/v1/search/recipes?{string.Join('&', parameters)}";
    }
}

/// <summary>
/// The approved query mix (RP.1.13 PC-183, RP.1.14 PC-184), drawn from the corpus' own vocabulary from a fixed seed:
/// 40% one common word, 20% two, 10% a typo, 10% a synonym, 8% three to five words, 5% nothing matches, 4% no words at
/// all, 3% a deep page; 80% best match, 10% quickest, 10% newest. Twenty-four results a page.
/// </summary>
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
            < 40 => new("one-word", CommonWord(), sort, 0),
            < 60 => new("two-words", $"{CommonWord()} {CommonWord()}", sort, 0),
            < 70 => new("typo", Typo(), sort, 0),
            < 80 => new("synonym", synonyms.Count == 0 ? CommonWord() : synonyms[random.Next(synonyms.Count)], sort, 0),
            < 88 => new("several-words", $"{Phrases[random.Next(Phrases.Length)]} {CommonWord()} {CommonWord()}", sort, 0),
            < 93 => new("no-match", NoMatch[random.Next(NoMatch.Length)], sort, 0),
            < 97 => new("browse", string.Empty, sort, 0),
            _ => new("deep-page", common[random.Next(5)].Name, sort, DeepOffsets[random.Next(DeepOffsets.Length)]),
        };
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
