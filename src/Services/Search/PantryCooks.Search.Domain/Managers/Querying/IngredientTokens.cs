using PantryCooks.BuildingBlocks.Text;

namespace PantryCooks.Search.Domain.Managers.Querying;

/// <summary>
/// One active ingredient a search named (RP.1.15): the words of it the search used, every word it has, and the
/// ingredients merged into it.
/// </summary>
/// <param name="IngredientId">The ingredient.</param>
/// <param name="NamedBy">Which of the search's words are this ingredient's.</param>
/// <param name="Words">Every word it has, in matching form: names, plurals, synonyms and their plurals.</param>
/// <param name="MergedIds">Duplicates merged into it, whose id a recipe line may still carry.</param>
internal sealed record IngredientMatch(
    Guid IngredientId, IReadOnlyList<string> NamedBy, IReadOnlyList<string> Words, IReadOnlyList<Guid> MergedIds);

/// <summary>One include or exclude as a search reads it: the word in matching form, and which way it filters.</summary>
internal sealed record IngredientToken(string Word, bool Exclude);

/// <summary>
/// One include or exclude as the index is asked it (RP.1.15): a recipe matches when one of its lines' trusted parses
/// names one of <paramref name="IngredientIds"/>, or one of its lines says one of <paramref name="Phrases"/>. Engine-neutral.
/// </summary>
internal sealed record IngredientFilter(bool Exclude, IReadOnlyList<string> IngredientIds, IReadOnlyList<string> Phrases);

/// <summary>
/// The rules of a search's ingredients (RP.1.15, SR-02): "chicken", "no mushrooms". Pure: what a request asked for in,
/// what the index is asked out.
/// </summary>
/// <remarks>
/// <para>
/// <b>A word that is Catalog's means its ingredient.</b> When the word is one of exactly one active ingredient's
/// words, the token is that ingredient: its id, the ids merged into it, and <b>every</b> word it has — so leaving out
/// "courgette" leaves out zucchini too, which is the prompt's restriction. A word no ingredient holds, or one two
/// hold, is only itself: nothing is guessed.
/// </para>
/// <para>
/// <b>Broad on purpose.</b> A phrase matches any run of words in a line, so "chicken" finds chicken stock and "no
/// butter" leaves out peanut butter. For an exclusion too much is better than too little; it is still never an
/// allergen promise, which is RP.1.16's, through Catalog's allergen answers.
/// </para>
/// </remarks>
internal static class IngredientTokens
{
    /// <summary>The most ingredients one search names, included and left out together.</summary>
    public const int MaxTokens = 10;

    /// <summary>The longest ingredient a search names, in characters, as typed.</summary>
    public const int MaxLength = 60;

    /// <summary>
    /// The longest phrase a line is indexed by, in words (<c>SearchDocuments</c>): the longest word in the starter
    /// catalogue is four ("boneless skinless chicken breast"), and a test holds the two together.
    /// </summary>
    public const int MaxPhraseWords = 4;

    /// <summary>
    /// What was asked for, in matching form and request order, each word once; or the field and the advice when it
    /// cannot be read. An empty value — a form's blank field — is no token.
    /// </summary>
    public static (IReadOnlyList<IngredientToken> Tokens, string? Field, string? Advice) Read(
        IEnumerable<string?>? include, IEnumerable<string?>? exclude)
    {
        var tokens = new List<IngredientToken>();
        foreach (var (values, isExclude, field) in new[] { (include, false, "include"), (exclude, true, "exclude") })
        {
            foreach (var value in values ?? [])
            {
                if (string.IsNullOrWhiteSpace(value))
                {
                    continue;
                }

                if (value.Trim().Length > MaxLength)
                {
                    return ([], field, $"Name an ingredient in at most {MaxLength} characters.");
                }

                var word = MatchingForm.Normalize(value);
                if (word.Length == 0)
                {
                    return ([], field, "Name an ingredient with letters, such as \"chicken\".");
                }

                if (word.Split(' ').Length > MaxPhraseWords)
                {
                    return ([], field, $"Name an ingredient in at most {MaxPhraseWords} words.");
                }

                var same = tokens.FirstOrDefault(token => token.Word == word);
                if (same is not null)
                {
                    if (same.Exclude != isExclude)
                    {
                        return ([], "exclude", $"\"{word}\" is both included and left out. Keep one.");
                    }

                    continue;
                }

                tokens.Add(new IngredientToken(word, isExclude));
            }
        }

        return tokens.Count > MaxTokens
            ? ([], tokens[MaxTokens].Exclude ? "exclude" : "include", $"Include or leave out at most {MaxTokens} ingredients.")
            : (tokens, null, null);
    }

    /// <summary>
    /// Each token as the index is asked it, from the active ingredients that hold its word. Two tokens that resolve
    /// to one ingredient ask the same thing twice, which is harmless.
    /// </summary>
    public static IReadOnlyList<IngredientFilter> Resolve(IReadOnlyList<IngredientToken> tokens, IReadOnlyList<IngredientMatch> matches)
    {
        ArgumentNullException.ThrowIfNull(tokens);
        ArgumentNullException.ThrowIfNull(matches);

        return [.. tokens.Select(token =>
        {
            var owners = matches.Where(match => match.NamedBy.Contains(token.Word, StringComparer.Ordinal)).ToList();
            if (owners.Count != 1)
            {
                // No ingredient, or two that briefly share a word: the word only.
                return new IngredientFilter(token.Exclude, [], [token.Word]);
            }

            var ingredient = owners[0];
            return new IngredientFilter(
                token.Exclude,
                [.. new[] { ingredient.IngredientId }.Concat(ingredient.MergedIds).Distinct().Select(id => id.ToString("D"))],

                // A word longer than a line's longest phrase can never be found in one; the id still finds its lines.
                [.. ingredient.Words.Append(token.Word)
                    .Where(word => word.Length > 0 && word.Split(' ').Length <= MaxPhraseWords)
                    .Distinct(StringComparer.Ordinal)]);
        })];
    }

    /// <summary>
    /// Every run of one to <see cref="MaxPhraseWords"/> words in each line, in matching form, each once (RP.1.15): what
    /// a line is filtered by. The order is the lines' and then the runs', so the same lines always give the same list.
    /// </summary>
    public static IReadOnlyList<string> PhrasesOf(IEnumerable<string> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);

        var phrases = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var line in lines)
        {
            var words = MatchingForm.Normalize(line).Split(' ', StringSplitOptions.RemoveEmptyEntries);
            for (var start = 0; start < words.Length; start++)
            {
                for (var length = 1; length <= MaxPhraseWords && start + length <= words.Length; length++)
                {
                    var phrase = string.Join(' ', words, start, length);
                    if (seen.Add(phrase))
                    {
                        phrases.Add(phrase);
                    }
                }
            }
        }

        return phrases;
    }
}
