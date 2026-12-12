namespace PantryCooks.Recipes.Domain.Managers.Parsing;

/// <summary>
/// The words a line's unit is written in, and which of Catalog's measurement units each means (RP.1.8, PC-143).
/// </summary>
/// <remarks>
/// <para>
/// The keys are Catalog's unit vocabulary (RP.0.9, PC-63), which is also the family schema's (<c>vocabulary.json</c>);
/// a test holds <see cref="Keys"/> to it. A word Catalog has no unit for — clove, can, pinch — is still a unit word
/// the parser recognises, so it is not read as part of the ingredient, but the line keeps it as the author's own word
/// (<c>unitText</c>) with no unit key: the family schema's rule for a unit the vocabulary lacks.
/// </para>
/// <para>
/// One word is read by its case: <c>T</c> is a tablespoon and <c>t</c> a teaspoon, the convention a hand-written card
/// follows. Every other word is read whatever its case.
/// </para>
/// </remarks>
public static class IngredientUnits
{
    /// <summary>Catalog's measurement unit keys, every one of them.</summary>
    public static IReadOnlyList<string> Keys { get; } =
        ["g", "kg", "oz", "lb", "ml", "l", "tsp", "tbsp", "fl-oz", "cup", "pint", "quart", "gallon", "each"];

    /// <summary>Words read by their exact case.</summary>
    private static readonly Dictionary<string, string> CaseSensitive = new(StringComparer.Ordinal)
    {
        ["T"] = "tbsp",
        ["T."] = "tbsp",
        ["t"] = "tsp",
        ["t."] = "tsp",
        ["C"] = "cup",
        ["C."] = "cup",
        ["c"] = "cup",
        ["c."] = "cup",
        ["L"] = "l",
        ["L."] = "l",
        ["l"] = "l",
        ["l."] = "l",
    };

    /// <summary>Words read whatever their case, with or without a closing full stop.</summary>
    private static readonly Dictionary<string, string> Vocabulary = new(StringComparer.OrdinalIgnoreCase)
    {
        ["tsp"] = "tsp",
        ["tsps"] = "tsp",
        ["teaspoon"] = "tsp",
        ["teaspoons"] = "tsp",
        ["tbsp"] = "tbsp",
        ["tbsps"] = "tbsp",
        ["tbs"] = "tbsp",
        ["tbl"] = "tbsp",
        ["tblsp"] = "tbsp",
        ["tablespoon"] = "tbsp",
        ["tablespoons"] = "tbsp",
        ["cup"] = "cup",
        ["cups"] = "cup",
        ["oz"] = "oz",
        ["ounce"] = "oz",
        ["ounces"] = "oz",
        ["lb"] = "lb",
        ["lbs"] = "lb",
        ["pound"] = "lb",
        ["pounds"] = "lb",
        ["g"] = "g",
        ["gram"] = "g",
        ["grams"] = "g",
        ["gramme"] = "g",
        ["grammes"] = "g",
        ["kg"] = "kg",
        ["kilogram"] = "kg",
        ["kilograms"] = "kg",
        ["kilo"] = "kg",
        ["kilos"] = "kg",
        ["ml"] = "ml",
        ["milliliter"] = "ml",
        ["milliliters"] = "ml",
        ["millilitre"] = "ml",
        ["millilitres"] = "ml",
        ["liter"] = "l",
        ["liters"] = "l",
        ["litre"] = "l",
        ["litres"] = "l",
        ["pt"] = "pint",
        ["pint"] = "pint",
        ["pints"] = "pint",
        ["qt"] = "quart",
        ["quart"] = "quart",
        ["quarts"] = "quart",
        ["gal"] = "gallon",
        ["gallon"] = "gallon",
        ["gallons"] = "gallon",
    };

    /// <summary>Two-word units, tried before one word is: "fl oz" is not an ounce of mass.</summary>
    private static readonly (string First, string Second, string Key)[] TwoWords =
    [
        ("fl", "oz", "fl-oz"),
        ("fl.", "oz", "fl-oz"),
        ("fl", "oz.", "fl-oz"),
        ("fl.", "oz.", "fl-oz"),
        ("fluid", "ounce", "fl-oz"),
        ("fluid", "ounces", "fl-oz"),
    ];

    /// <summary>
    /// Counts and containers Catalog has no unit for. Recognised so they are never read as the ingredient, and kept
    /// as the author's word. Not <c>leaf</c> or <c>leaves</c>: "2 bay leaves" is two of an ingredient.
    /// </summary>
    private static readonly HashSet<string> CountWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "clove", "cloves", "can", "cans", "tin", "tins", "jar", "jars", "package", "packages", "pkg", "pkgs",
        "packet", "packets", "box", "boxes", "bag", "bags", "bottle", "bottles", "carton", "cartons", "container",
        "containers", "envelope", "envelopes", "stick", "sticks", "slice", "slices", "piece", "pieces", "pinch",
        "pinches", "dash", "dashes", "drop", "drops", "splash", "splashes", "handful", "handfuls", "bunch", "bunches",
        "sprig", "sprigs", "head", "heads", "stalk", "stalks", "rib", "ribs", "sheet", "sheets", "cube", "cubes",
        "knob", "knobs", "ear", "ears", "fillet", "fillets", "strip", "strips", "bulb", "bulbs", "wedge", "wedges",
        "scoop", "scoops", "loaf", "loaves",
    };

    /// <summary>The count words a line may begin with, amount unsaid: "Pinch of salt", "Dash hot sauce".</summary>
    private static readonly HashSet<string> BareCountWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "pinch", "dash", "splash", "handful",
    };

    /// <summary>The containers a canned food comes in: what makes "canned" worth trying first.</summary>
    private static readonly HashSet<string> CanWords = new(StringComparer.OrdinalIgnoreCase) { "can", "cans", "tin", "tins" };

    /// <summary>
    /// The unit at the start of <paramref name="words"/>: how many words it took, Catalog's key (null for a count
    /// word Catalog has no unit for), and the author's own words for it. Null when the line has no unit there.
    /// </summary>
    internal static (int Taken, string? Key, string Text)? Read(IReadOnlyList<string> words, bool amountGiven)
    {
        if (words.Count == 0)
        {
            return null;
        }

        if (words.Count > 1)
        {
            foreach (var (first, second, key) in TwoWords)
            {
                if (string.Equals(words[0], first, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(words[1], second, StringComparison.OrdinalIgnoreCase))
                {
                    return (2, key, $"{words[0]} {words[1]}");
                }
            }
        }

        var word = words[0];

        if (CaseSensitive.TryGetValue(word, out var exact))
        {
            return (1, exact, word);
        }

        var bare = word.EndsWith('.') ? word[..^1] : word;

        if (Vocabulary.TryGetValue(bare, out var key2))
        {
            return (1, key2, word);
        }

        if (CountWords.Contains(bare) && (amountGiven || BareCountWords.Contains(bare)))
        {
            return (1, null, word);
        }

        return null;
    }

    /// <summary>Whether the author's unit word is a can or a tin.</summary>
    internal static bool IsCan(string? unitText) =>
        unitText is not null && CanWords.Contains(unitText.TrimEnd('.'));

    /// <summary>
    /// Whether the author's unit word is a pinch, a dash, a splash or a handful: an amount a cook judges rather than
    /// measures, and so one scaling never multiplies (RP.2.1, PC-228).
    /// </summary>
    internal static bool IsJudged(string? unitWord) =>
        unitWord is not null && JudgedWords.Contains(unitWord.TrimEnd('.'));

    /// <summary>The judged amounts, one and several: "a pinch", "2 pinches".</summary>
    private static readonly HashSet<string> JudgedWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "pinch", "pinches", "dash", "dashes", "splash", "splashes", "handful", "handfuls",
    };

    /// <summary>Whether <paramref name="word"/> is any unit word the parser knows, in any case.</summary>
    internal static bool IsUnitWord(string word)
    {
        var bare = word.EndsWith('.') ? word[..^1] : word;
        return CaseSensitive.ContainsKey(word) || Vocabulary.ContainsKey(bare) || CountWords.Contains(bare);
    }
}
