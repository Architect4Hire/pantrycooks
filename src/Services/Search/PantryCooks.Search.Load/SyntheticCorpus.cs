using System.Text.Json;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Search.Domain.Managers.Documents;
using PantryCooks.Search.Domain.Managers.Projection;
using PantryCooks.Search.Domain.Managers.Querying;

namespace PantryCooks.Search.Load;

/// <summary>One of Catalog's starter ingredients: its key and its words, singular and plural, names and synonyms.</summary>
internal sealed record StarterIngredient(Guid Id, string Key, string Name, IReadOnlyList<string> Words, IReadOnlyList<string> Synonyms);

/// <summary>
/// The synthetic recipe library the budget is measured on (RP.1.14): a million recipes from a fixed seed, so every run —
/// on this machine or in CI — indexes the same thing. Each is built with Search's own <see cref="SearchDocuments"/> from
/// the same copy shape the Worker reads, so the index is shaped exactly as production's is.
/// </summary>
/// <remarks>
/// The words are real: every ingredient line names one of Catalog's 351 starter ingredients (copied into
/// <c>starter-words.json</c>, so a change to Catalog's starter does not change the library), and the index's synonyms
/// are their words (PC-180), so a typo or a synonym query costs what it would in production. Ingredients are drawn with
/// a skew, as real recipes are — onion and garlic in many, saffron in few — so a common word matches a large share of
/// the library, which is the expensive case.
/// </remarks>
internal sealed class SyntheticCorpus
{
    public const int Seed = 1314;

    /// <summary>
    /// The library's version. Raised whenever what <see cref="Recipes"/> builds changes, so figures from two versions
    /// are never read as one trend.
    /// </summary>
    /// <remarks>
    /// 2: RP.1.14's library. 3: the same recipes, their documents carrying RP.1.15's ingredient phrases. 4: the same
    /// recipes again, with RP.1.16's facet fields — time bands, the diets each suits and the allergens each is
    /// confirmed free of — and equipment terms, so the facets have something to filter and count.
    /// </remarks>
    public const int Version = 4;

    private static readonly string[] Adjectives =
    [
        "Weeknight", "Easy", "Crispy", "Creamy", "Smoky", "Lemony", "Spicy", "Classic", "One-Pan", "Slow-Cooker",
        "Herby", "Golden", "Rustic", "Quick", "Hearty", "Roasted", "Grilled", "Sticky", "Fresh", "Cozy",
    ];

    private static readonly string[] Dishes =
    [
        "Traybake", "Soup", "Stew", "Salad", "Pasta", "Curry", "Tacos", "Bowl", "Pie", "Risotto", "Stir-Fry", "Bake",
        "Sandwich", "Skillet", "Fritters", "Casserole", "Tart", "Noodles", "Chili", "Flatbread",
    ];

    private static readonly string[] Quantities = ["1", "2", "3", "4", "1/2", "1/4", "1 1/2", "6", "8", "12"];

    private static readonly string[] Units = ["", "", "cup", "cups", "tbsp", "tsp", "oz", "lb", "g", "cloves", "cans"];

    private static readonly string[] Preparations = ["", "", "", ", chopped", ", sliced", ", grated", ", minced", ", diced"];

    private static readonly (string Facet, string Name)[] TermNames =
    [
        ("cuisine", "Italian"), ("cuisine", "Indian"), ("cuisine", "Mexican"), ("cuisine", "Thai"), ("cuisine", "Chinese"),
        ("cuisine", "Japanese"), ("cuisine", "French"), ("cuisine", "Greek"), ("cuisine", "American"), ("cuisine", "Korean"),
        ("course", "Main dish"), ("course", "Side dish"), ("course", "Dessert"), ("course", "Breakfast"), ("course", "Snack"),
        ("occasion", "Weeknight"), ("occasion", "Holiday"), ("occasion", "Picnic"), ("season", "Summer"), ("season", "Winter"),
        ("equipment", "Sheet pan"), ("equipment", "Slow cooker"), ("equipment", "Air fryer"), ("equipment", "Wok"),
        ("equipment", "Blender"),
    ];

    private static readonly string[] Sources = ["community", "editorial", "pantrypress", "creatorpantry"];

    private readonly double[] cumulative;
    private readonly SearchTerm[] terms;

    private SyntheticCorpus(IReadOnlyList<StarterIngredient> ingredients)
    {
        Ingredients = ingredients;

        // A skew like real recipes': the ingredient at rank r is drawn with weight 1/(r+4).
        cumulative = new double[ingredients.Count];
        var sum = 0.0;
        for (var rank = 0; rank < ingredients.Count; rank++)
        {
            sum += 1.0 / (rank + 4);
            cumulative[rank] = sum;
        }

        for (var rank = 0; rank < cumulative.Length; rank++)
        {
            cumulative[rank] /= sum;
        }

        terms = [.. TermNames.Select(term => new SearchTerm
        {
            TermId = StableId($"{term.Facet}:{term.Name}"),
            Facet = term.Facet,
            Key = term.Name.ToLowerInvariant().Replace(' ', '-'),
            State = TaxonomyTermStates.Active,
            Version = 1,
            Name = term.Name,
        })];
    }

    /// <summary>The starter ingredients, most common first.</summary>
    public IReadOnlyList<StarterIngredient> Ingredients { get; }

    /// <summary>Loads the starter words fixture beside the harness, the ingredients ranked commonest first.</summary>
    public static SyntheticCorpus Load()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "starter-words.json")));

        var ingredients = new List<StarterIngredient>();
        foreach (var ingredient in document.RootElement.GetProperty("ingredients").EnumerateArray())
        {
            var key = ingredient.GetProperty("key").GetString()!;
            var names = Words(ingredient.GetProperty("names"));
            var synonyms = Words(ingredient.GetProperty("synonyms"));
            ingredients.Add(new StarterIngredient(
                StableId(key), key, names[0], [.. names.Concat(synonyms).Distinct(StringComparer.Ordinal)], synonyms));
        }

        // Everyday ingredients first, then the rest in a seeded order: the rank decides how often each is drawn.
        string[] everyday =
        [
            "onion", "garlic", "olive-oil", "salt", "butter", "egg", "chicken-breast", "chicken-thigh", "tomato",
            "lemon", "flour", "carrot", "potato", "rice", "milk", "black-pepper", "parsley", "cheddar", "zucchini",
        ];
        var random = new Random(Seed);
        var ranked = ingredients
            .OrderBy(ingredient => Array.IndexOf(everyday, ingredient.Key) is var at && at >= 0 ? at : everyday.Length)
            .ThenBy(_ => random.Next())
            .ToList();

        return new SyntheticCorpus(ranked);
    }

    /// <summary>The index's synonyms, built from the starter words by the production rule (PC-180).</summary>
    public Dictionary<string, IEnumerable<string>> Synonyms() =>
        SynonymSets.Build(Ingredients.Select(ingredient =>
            new IngredientWords(ingredient.Id, IngredientStates.Active, ingredient.Words)));

    /// <summary>Recipes <paramref name="from"/> to <paramref name="from"/> + <paramref name="count"/>, the same every time.</summary>
    public IEnumerable<IndexedRecipe> Recipes(int from, int count)
    {
        for (var number = from; number < from + count; number++)
        {
            yield return SearchDocuments.Build(Source(number));
        }
    }

    /// <summary>An ingredient by its skewed draw.</summary>
    public StarterIngredient Draw(Random random)
    {
        var at = Array.BinarySearch(cumulative, random.NextDouble());
        return Ingredients[Math.Min(at < 0 ? ~at : at, Ingredients.Count - 1)];
    }

    private DocumentSource Source(int number)
    {
        // One generator per recipe, seeded by its number, so a batch can be built again on its own. Mixed arithmetically:
        // HashCode is seeded afresh in every process, and would build a different library each run.
        var random = new Random(RecipeSeed(number));
        var main = Draw(random);
        var title = random.Next(5) == 0
            ? $"{Capital(main.Name)} and {Capital(Draw(random).Name)} {Pick(random, Dishes)}"
            : $"{Pick(random, Adjectives)} {Capital(main.Name)} {Pick(random, Dishes)}";

        var lines = new List<DocumentLine> { Line(random, main) };
        var lineCount = random.Next(6, 19);
        while (lines.Count < lineCount)
        {
            lines.Add(Line(random, Draw(random)));
        }

        var recipe = new RecipeDocument
        {
            RecipeId = new Guid(BitConverter.GetBytes(number).Concat(new byte[12]).ToArray()),
            Revision = 1,
            Slug = $"synthetic-{number}",
            Title = title,
            Summary = random.Next(10) < 6 ? $"A {Pick(random, Adjectives).ToLowerInvariant()} {Pick(random, Dishes).ToLowerInvariant()} with {main.Name} and {Draw(random).Name}." : null,
            Source = Sources[random.Next(100) switch { < 70 => 0, < 95 => 1, < 99 => 2, _ => 3 }],
            TotalMinutes = random.Next(10) == 0 ? null : random.Next(5, 481),
            Difficulty = Pick(random, ["easy", "medium", "hard"]),
            Tested = random.Next(10) == 0,
            PublishedAt = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero).AddSeconds(-number),
            UpdatedAt = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero),
        };

        var termCount = random.Next(5);
        var chosen = Enumerable.Range(0, termCount).Select(_ => terms[random.Next(terms.Length)]).Distinct().ToList();

        DocumentPicture? picture = null;
        if (random.Next(10) < 7)
        {
            picture = new DocumentPicture(
                recipe.RecipeId,
                1600,
                1200,
                "A plate of food on a table.",
                [.. new[] { "avif", "webp", "jpeg" }.SelectMany(format => new[] { 400, 800, 1600 }.Select(width =>
                    new DocumentRendition(NextGuid(random), format, $"image/{format}", width, width * 3 / 4)))]);
        }

        // The tags Recipes would compute (RP.1.16). About a third of the library suits each diet and is confirmed free
        // of each allergen; the rest is not confirmed, which is what most of a real library is, and which no facet
        // answers. Drawn from this recipe's own generator, so the library is the same every run.
        var diets = Tags(random, SearchDietFacet.Keys, SearchDietFacet.Suitable);
        var allergens = Tags(random, SearchAllergenFacet.Keys, SearchAllergenFacet.DoesNotContain);

        return new DocumentSource(recipe, lines, picture, chosen, diets, allergens);
    }

    /// <summary>One state per tag, as Recipes publishes them: the permissive one about a third of the time.</summary>
    private static IReadOnlyList<DocumentTag> Tags(Random random, IReadOnlyList<string> keys, string permissive) =>
        [.. keys.Select(key => new DocumentTag(key, random.Next(3) == 0 ? permissive : "not-confirmed"))];

    /// <summary>The keys of one taxonomy facet's terms, for the mix to narrow by.</summary>
    public IReadOnlyList<string> TermKeysOf(string facet) =>
        [.. terms.Where(term => term.Facet == facet).Select(term => term.Key)];

    private static DocumentLine Line(Random random, StarterIngredient ingredient)
    {
        var unit = Pick(random, Units);
        var word = ingredient.Words[random.Next(ingredient.Words.Count)];
        var text = $"{Pick(random, Quantities)} {(unit.Length == 0 ? string.Empty : unit + " ")}{word}{Pick(random, Preparations)}";
        return new DocumentLine(text, ingredient.Id);
    }

    private static T Pick<T>(Random random, IReadOnlyList<T> from) => from[random.Next(from.Count)];

    private static string Capital(string word) =>
        string.Join(' ', word.Split(' ').Select(part => part.Length == 0 ? part : char.ToUpperInvariant(part[0]) + part[1..]));

    /// <summary>A recipe's own seed: SplitMix64 of the library's seed and the recipe's number, the same in every process.</summary>
    public static int RecipeSeed(int number)
    {
        var mixed = unchecked(((ulong)(uint)Seed << 32 | (uint)number) + 0x9E3779B97F4A7C15UL);
        mixed = unchecked((mixed ^ (mixed >> 30)) * 0xBF58476D1CE4E5B9UL);
        mixed = unchecked((mixed ^ (mixed >> 27)) * 0x94D049BB133111EBUL);
        return (int)((mixed ^ (mixed >> 31)) & int.MaxValue);
    }

    private static List<string> Words(JsonElement list) => [.. list.EnumerateArray().Select(word => word.GetString()!)];

    private static Guid NextGuid(Random random)
    {
        Span<byte> bytes = stackalloc byte[16];
        random.NextBytes(bytes);
        return new Guid(bytes);
    }

    private static Guid StableId(string key)
    {
        var bytes = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(key));
        return new Guid(bytes.AsSpan(0, 16));
    }
}
