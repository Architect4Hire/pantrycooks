using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace PantryCooks.Recipes.Domain.Managers.Recipes;

/// <summary>
/// What a slug may be, and how one is taken from a title (RC-01, NF-06). Deterministic domain code: the same title
/// gives the same slug on every host, so the web, the SSR host and the apps never disagree about a URL.
/// </summary>
/// <remarks>
/// <para>
/// A slug is lower-case ASCII letters, digits and single hyphens, and it neither begins nor ends with one. Accents
/// are folded to their base letters, so "Soupe à l'oignon" becomes <c>soupe-a-l-oignon</c> rather than losing the
/// word; anything else — punctuation, emoji, a script with no ASCII form — becomes a separator, and a title that
/// leaves nothing behind is refused rather than silently given a slug of its own id.
/// </para>
/// <para>
/// An <b>editor's</b> slug is never generated with a numeric suffix to dodge a collision: a taken slug is refused,
/// with the error an editor can act on. A URL is part of the content, so a machine is not the one to decide it. A
/// <b>member's submission</b> is the one exception, and the reason is the same one read the other way round: the
/// author is given no slug field at all, so there is no error they could act on, and two cooks both writing "Banana
/// bread" must both be able to write it. There the server takes the first free slug from the title — the root, then
/// the root and a number — and the author neither chooses it nor is shown it (RP.3.5, PC-306).
/// </para>
/// </remarks>
public static partial class RecipeSlugs
{
    /// <summary>Whether <paramref name="slug"/> is a slug as PantryCooks writes them.</summary>
    public static bool IsWellFormed(string? slug) =>
        !string.IsNullOrEmpty(slug) && slug.Length <= RecipeLengths.Slug && SlugShape().IsMatch(slug);

    /// <summary>
    /// The slug for <paramref name="title"/>, or null when the title has nothing a slug can be made of (a title of
    /// punctuation alone, or of a script with no ASCII form).
    /// </summary>
    public static string? FromTitle(string? title)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return null;
        }

        // Decomposed, so an accent is a separate mark that can be dropped and its base letter kept.
        var decomposed = title.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);

        foreach (var character in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            var lower = char.ToLowerInvariant(character);
            builder.Append(char.IsAsciiLetterOrDigit(lower) ? lower : '-');
        }

        var collapsed = Separators().Replace(builder.ToString(), "-").Trim('-');

        if (collapsed.Length == 0)
        {
            return null;
        }

        // Cut to the column, then back to a word boundary, so a long title does not end in half a word or a hyphen.
        return collapsed.Length <= RecipeLengths.Slug
            ? collapsed
            : collapsed[..RecipeLengths.Slug].TrimEnd('-') is { Length: > 0 } cut ? cut : null;
    }

    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$")]
    private static partial Regex SlugShape();

    [GeneratedRegex("-{2,}")]
    private static partial Regex Separators();
}
