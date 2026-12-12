namespace PantryCooks.Search.Domain.Managers.Documents;

/// <summary>One ingredient's words, as Search's copy holds them, for building synonyms.</summary>
internal sealed record IngredientWords(Guid IngredientId, string State, IReadOnlyList<string> Words);

/// <summary>
/// The index's synonyms, from Catalog's ingredients (RP.1.13, PC-180): every word of one active ingredient means each of
/// its other words — "courgette" and "zucchini", "courgettes" and "zucchini" — so there is one list of synonyms in
/// PantryCooks, Catalog's, and its editors keep it.
/// </summary>
/// <remarks>
/// <para>
/// A word under two active ingredients means neither: Catalog never holds one so, but a copy applying two messages out
/// of order can for a moment, and a synonym that joined two ingredients would be a wrong answer rather than a missing
/// one (<c>Catalog.IngredientChanged.v1</c>'s own rule).
/// </para>
/// <para>
/// A retired or merged ingredient contributes nothing. A word's synonyms are capped at the engine's limit, in order, so
/// the list the engine is sent is the list it uses.
/// </para>
/// </remarks>
internal static class SynonymSets
{
    /// <summary>The engine reads at most 50 synonyms of one word and ignores the rest.</summary>
    public const int MaxPerWord = 50;

    public static Dictionary<string, IEnumerable<string>> Build(IEnumerable<IngredientWords> ingredients)
    {
        ArgumentNullException.ThrowIfNull(ingredients);

        var active = ingredients
            .Where(ingredient => ingredient.State == Catalog.Contracts.IngredientStates.Active)
            .Select(ingredient => (ingredient.IngredientId, Words: ingredient.Words
                .Select(word => word.Trim())
                .Where(word => word.Length > 0)
                .Distinct(StringComparer.Ordinal)
                .ToList()))
            .ToList();

        var owners = active
            .SelectMany(ingredient => ingredient.Words.Select(word => (Word: word, ingredient.IngredientId)))
            .GroupBy(pair => pair.Word, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Select(pair => pair.IngredientId).Distinct().Count(), StringComparer.Ordinal);

        var synonyms = new Dictionary<string, IEnumerable<string>>(StringComparer.Ordinal);

        foreach (var (_, words) in active)
        {
            var unshared = words.Where(word => owners[word] == 1).ToList();
            if (unshared.Count < 2)
            {
                continue;
            }

            foreach (var word in unshared)
            {
                synonyms[word] = [.. unshared.Where(other => !string.Equals(other, word, StringComparison.Ordinal)).Take(MaxPerWord)];
            }
        }

        return synonyms;
    }
}
