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

/// <summary>
/// What a queue row says a review is about (CM-03, RP.3.7).
/// </summary>
/// <remarks>
/// A review has no title of its own, so its opening stands in for one: the queue's row needs something a moderator
/// can recognise, and the queue's column is bounded (<see cref="ModerationLengths.Title"/>). The whole of the words
/// is read from Community's own review store by the moderators' detail read — Community owns the review, so there is
/// no other service to call and no copy of anybody's content in the queue (PC-259).
/// </remarks>
internal static partial class ModerationReviewTitles
{
    /// <summary>The opening of <paramref name="words"/>, on one line, bounded by the queue's own column.</summary>
    public static string Opening(string words)
    {
        var folded = Whitespace().Replace(words ?? string.Empty, " ").Trim();

        return folded.Length <= ModerationLengths.Title ? folded : folded[..ModerationLengths.Title];
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"\s+")]
    private static partial System.Text.RegularExpressions.Regex Whitespace();
}
