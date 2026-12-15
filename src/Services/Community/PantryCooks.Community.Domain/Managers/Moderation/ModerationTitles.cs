using System.Globalization;
using System.Text;

namespace PantryCooks.Community.Domain.Managers.Moderation;

/// <summary>
/// How a title is reduced before two of them are compared (AI-07, RP.3.4).
/// </summary>
/// <remarks>
/// <para>
/// Deterministic, and deliberately dull: it folds case, strips accents, drops everything that is not a letter or a
/// digit, and collapses the spaces. "Grandma's Soda Bread!!" and "grandma s soda bread" reduce to the same string.
/// Nothing clever — no stemming, no synonyms, no edit distance — because every one of those turns a fact a moderator
/// can check ("these two titles are the same") into a judgement they cannot.
/// </para>
/// <para>
/// It runs in code and in SQL the same way only because the comparison is an exact match on a stored column. A
/// reduction that happened in the query would have to agree with the database's collation about case and accents,
/// and the two do not have to agree with each other.
/// </para>
/// <para>
/// A title that reduces to nothing at all — punctuation, emoji — reduces to the empty string, which is never matched
/// against: an empty title is not a duplicate of every other empty title, it is a producer that sent nothing worth
/// comparing.
/// </para>
/// </remarks>
internal static class ModerationTitles
{
    /// <summary>The reduced form of <paramref name="title"/>, bounded to the column.</summary>
    public static string Normalize(string? title)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return string.Empty;
        }

        var folded = title.Normalize(NormalizationForm.FormD);
        var reduced = new StringBuilder(folded.Length);
        var pendingSpace = false;

        foreach (var character in folded)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) is UnicodeCategory.NonSpacingMark)
            {
                // An accent dropped from the letter it sat on, so "crème" and "creme" are the same title.
                continue;
            }

            if (char.IsLetterOrDigit(character))
            {
                if (pendingSpace && reduced.Length > 0)
                {
                    reduced.Append(' ');
                }

                pendingSpace = false;
                reduced.Append(char.ToLowerInvariant(character));
                continue;
            }

            // Everything else is a separator, however it was written: a space, a hyphen, an apostrophe, an emoji.
            pendingSpace = true;
        }

        var normalized = reduced.ToString();

        return normalized.Length <= ModerationLengths.NormalizedTitle
            ? normalized
            : normalized[..ModerationLengths.NormalizedTitle];
    }
}
