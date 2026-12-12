namespace PantryCooks.Recipes.Domain.Managers.Scaling;

/// <summary>
/// A counted word in the number its amount needs (RP.2.1, PC-230): "1 clove", "2 cloves"; "1 red onion", "2 red
/// onions"; "½ lemon". One at most is singular. Fixed English rules and a short list of exceptions, deterministic on
/// every host, and never a guess: a word that is not plain letters is left exactly as its author wrote it.
/// </summary>
internal static class EnglishCount
{
    private static readonly Dictionary<string, string> IrregularPlurals = new(StringComparer.Ordinal)
    {
        ["leaf"] = "leaves",
        ["loaf"] = "loaves",
        ["half"] = "halves",
        ["knife"] = "knives",
        ["calf"] = "calves",
        ["potato"] = "potatoes",
        ["tomato"] = "tomatoes",
        ["mango"] = "mangoes",
        ["tuna"] = "tuna",
        ["fish"] = "fish",
    };

    private static readonly Dictionary<string, string> IrregularSingulars =
        IrregularPlurals.ToDictionary(pair => pair.Value, pair => pair.Key, StringComparer.Ordinal);

    /// <summary>The word in the number <paramref name="plural"/> asks for, in its author's capitals.</summary>
    public static string Inflect(string word, bool plural)
    {
        if (word.Length < 2 || !word.All(char.IsAsciiLetter))
        {
            return word;
        }

        var lower = word.ToLowerInvariant();
        var singular = Singular(lower);
        var inflected = plural ? Plural(singular) : singular;

        return word.All(char.IsAsciiLetterUpper)
            ? inflected.ToUpperInvariant()
            : char.IsAsciiLetterUpper(word[0]) ? char.ToUpperInvariant(inflected[0]) + inflected[1..] : inflected;
    }

    /// <summary>Whether an amount reads with a plural: more than one.</summary>
    public static bool IsPlural(Exact amount) => amount > Exact.One;

    private static string Singular(string word)
    {
        if (IrregularSingulars.TryGetValue(word, out var irregular))
        {
            return irregular;
        }

        if (IrregularPlurals.ContainsKey(word) || word.EndsWith("ss", StringComparison.Ordinal)
            || word.EndsWith("us", StringComparison.Ordinal) || word.EndsWith("is", StringComparison.Ordinal))
        {
            return word;
        }

        // "cherries", "fries"; but "pies" is a pie.
        if (word.Length > 4 && word.EndsWith("ies", StringComparison.Ordinal))
        {
            return word[..^3] + "y";
        }

        if (word.EndsWith("sses", StringComparison.Ordinal) || word.EndsWith("xes", StringComparison.Ordinal)
            || word.EndsWith("ches", StringComparison.Ordinal) || word.EndsWith("shes", StringComparison.Ordinal)
            || word.EndsWith("zzes", StringComparison.Ordinal))
        {
            return word[..^2];
        }

        return word.EndsWith('s') ? word[..^1] : word;
    }

    private static string Plural(string word)
    {
        if (IrregularPlurals.TryGetValue(word, out var irregular))
        {
            return irregular;
        }

        if (word.EndsWith('s') || word.EndsWith('x') || word.EndsWith('z')
            || word.EndsWith("ch", StringComparison.Ordinal) || word.EndsWith("sh", StringComparison.Ordinal))
        {
            return word + "es";
        }

        return word.EndsWith('y') && word.Length > 1 && !"aeiou".Contains(word[^2], StringComparison.Ordinal)
            ? word[..^1] + "ies"
            : word + "s";
    }
}
