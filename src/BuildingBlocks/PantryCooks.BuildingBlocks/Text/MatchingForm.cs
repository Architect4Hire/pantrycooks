using System.Globalization;
using System.Text;

namespace PantryCooks.BuildingBlocks.Text;

/// <summary>
/// The matching form of an ingredient word (RP.0.9's lookup rules): what an editor's names and synonyms are stored
/// under and what a cook's typing is compared with. Deterministic and the same everywhere; the words a person sees are
/// always the editor's own.
/// </summary>
/// <remarks>
/// <para>
/// Here rather than in Catalog because two services compare words by it: Catalog stores every word in this form and
/// publishes it so (<c>Catalog.IngredientChanged.v1</c>), and Recipes' ingredient line parser puts a line's words in
/// the same form before it looks them up (RP.1.8, PC-140). Two copies of one rule would drift, and a drift would be
/// an ingredient the parser silently stopped recognising.
/// </para>
/// <list type="number">
/// <item>Unicode compatibility decomposition (NFKD), then every combining mark dropped, so <c>jalapeño</c> and
/// <c>jalapeno</c>, <c>crème fraîche</c> and <c>creme fraiche</c> are the same word.</item>
/// <item>Lower case, invariant.</item>
/// <item>Apostrophes removed (<c>confectioners' sugar</c> is <c>confectioners sugar</c>).</item>
/// <item>Anything else that is not a letter or a digit is a space (<c>half-and-half</c> is <c>half and half</c>).</item>
/// <item>Spaces collapsed to one, and trimmed.</item>
/// </list>
/// </remarks>
public static class MatchingForm
{
    public static string Normalize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var decomposed = text.Normalize(NormalizationForm.FormKD);
        var builder = new StringBuilder(decomposed.Length);
        var pendingSpace = false;

        foreach (var character in decomposed)
        {
            var category = CharUnicodeInfo.GetUnicodeCategory(character);
            if (category is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark
                || character is '\'' or '’' or 'ʼ' or '‘')
            {
                continue;
            }

            if (char.IsLetterOrDigit(character))
            {
                if (pendingSpace && builder.Length > 0)
                {
                    builder.Append(' ');
                }

                pendingSpace = false;
                builder.Append(char.ToLowerInvariant(character));
            }
            else
            {
                pendingSpace = true;
            }
        }

        return builder.ToString();
    }

    /// <summary>
    /// The singular forms a plural might have, by the fixed English rules — tried only after the stored names and
    /// plurals have not matched, and kept only when one is exactly a word the catalogue knows. Only the last word
    /// changes ("cherry tomatoes" → "cherry tomato"). Nothing is guessed beyond these rules.
    /// </summary>
    /// <param name="normalized">A matching form, from <see cref="Normalize"/>.</param>
    /// <param name="locale">The lookup's locale: the rules are English only.</param>
    public static IReadOnlyList<string> SingularCandidates(string normalized, string locale)
    {
        if (!locale.StartsWith("en", StringComparison.OrdinalIgnoreCase) || normalized.Length < 3)
        {
            return [];
        }

        var lastSpace = normalized.LastIndexOf(' ');
        var head = lastSpace < 0 ? string.Empty : normalized[..(lastSpace + 1)];
        var word = normalized[(lastSpace + 1)..];

        var candidates = new List<string>();

        void Add(string singular)
        {
            var candidate = head + singular;
            if (singular.Length >= 2 && !candidates.Contains(candidate, StringComparer.Ordinal))
            {
                candidates.Add(candidate);
            }
        }

        if (word.EndsWith("ies", StringComparison.Ordinal) && word.Length > 4)
        {
            Add(word[..^3] + "y");                  // berries → berry
        }

        if (word.EndsWith("ves", StringComparison.Ordinal) && word.Length > 4)
        {
            Add(word[..^3] + "f");                  // leaves → leaf
            Add(word[..^3] + "fe");                 // knives → knife
        }

        if (word.EndsWith("oes", StringComparison.Ordinal) && word.Length > 4)
        {
            Add(word[..^2]);                        // tomatoes → tomato
        }

        if (word.EndsWith("es", StringComparison.Ordinal) && word.Length > 3
            && (word.EndsWith("ches", StringComparison.Ordinal) || word.EndsWith("shes", StringComparison.Ordinal)
                || word.EndsWith("sses", StringComparison.Ordinal) || word.EndsWith("xes", StringComparison.Ordinal)
                || word.EndsWith("zes", StringComparison.Ordinal)))
        {
            Add(word[..^2]);                        // radishes → radish, peaches → peach
        }

        if (word.EndsWith('s') && !word.EndsWith("ss", StringComparison.Ordinal) && word.Length > 3)
        {
            Add(word[..^1]);                        // carrots → carrot
        }

        return candidates;
    }
}
