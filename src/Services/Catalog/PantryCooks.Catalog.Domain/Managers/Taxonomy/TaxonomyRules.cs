using System.Globalization;
using System.Text.RegularExpressions;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Catalog.Domain.Managers.Ingredients;
using PantryCooks.Catalog.Domain.Managers.Reference;

namespace PantryCooks.Catalog.Domain.Managers.Taxonomy;

/// <summary>
/// What a taxonomy term and its hub's copy may be (RP.1.6, RP.4.5): the rules an editor's change and the starter copy
/// are both held to, so nothing reaches the taxonomy by a path that checks less. A refusal names the field and the rule.
/// </summary>
/// <remarks>
/// The copy is plain text: a page draws it as text and never as markup, so nothing written here can become a link or
/// a script. What it <i>says</i> is the editor's to answer for — that a hub is a label and never a claim about
/// allergens, health or religious rules is told to them beside the field, because no code can check it.
/// </remarks>
internal static partial class TaxonomyRules
{
    private const string Unreadable = "Use letters, digits and punctuation only.";

    public static bool IsFacet(string? facet) => TaxonomyFacets.All.Contains(facet, StringComparer.Ordinal);

    /// <summary>Whether a facet's terms each have a public hub, and so may carry its copy (PC-390).</summary>
    public static bool HasHub(string facet) => TaxonomyFacets.WithHubs.Contains(facet, StringComparer.Ordinal);

    public static bool IsKey(string? key) =>
        IngredientRules.IsValidKey(key) && key!.Length <= TaxonomyLimits.KeyMaxLength;

    /// <summary>The names to store, with every problem added to <paramref name="errors"/>.</summary>
    public static IReadOnlyList<TaxonomyNameRecord> Names(
        IReadOnlyList<TaxonomyNameViewModel?>? given, IReadOnlyList<string> locales, List<(string Field, string Message)> errors)
    {
        var before = errors.Count;
        var names = new List<TaxonomyNameRecord>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        for (var index = 0; index < (given?.Count ?? 0); index++)
        {
            var path = $"names[{index}]";
            if (Locale(given![index]?.Locale, path, locales, seen, errors) is { } locale
                && Line(given[index]!.Name, $"{path}.name", TaxonomyLimits.NameMaxLength, errors) is { } name)
            {
                names.Add(new TaxonomyNameRecord(locale, name));
            }
        }

        // Said only when nothing already said about the names explains why it is missing.
        if (errors.Count == before && names.All(name => name.Locale != CatalogVocabulary.DefaultLocale))
        {
            errors.Add(("names", $"Give it a name in {CatalogVocabulary.DefaultLocale}."));
        }

        return names;
    }

    /// <summary>
    /// The copy to store, with every problem added to <paramref name="errors"/>: null when none was sent, which keeps
    /// what is there, and empty when an empty list was, which clears it.
    /// </summary>
    public static IReadOnlyList<TaxonomyLandingRecord>? Landing(
        string facet, IReadOnlyList<TaxonomyLandingViewModel?>? given, IReadOnlyList<string> locales, List<(string Field, string Message)> errors)
    {
        if (given is null)
        {
            return null;
        }

        if (given.Count > 0 && !HasHub(facet))
        {
            errors.Add(("landing", "Only a cuisine, a main ingredient or an occasion has a page of its own to write for."));
            return [];
        }

        var landing = new List<TaxonomyLandingRecord>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        for (var index = 0; index < given.Count; index++)
        {
            var path = $"landing[{index}]";
            if (Locale(given[index]?.Locale, path, locales, seen, errors) is not { } locale)
            {
                continue;
            }

            // Both read, so a form shows what is wrong with each of its two fields at once.
            var lede = Line(given[index]!.Lede, $"{path}.lede", TaxonomyLimits.LedeMaxLength, errors);
            var body = Body(given[index]!.Body, $"{path}.body", errors);
            if (lede is not null && body is not null)
            {
                landing.Add(new TaxonomyLandingRecord(locale, lede, body));
            }
        }

        return landing;
    }

    /// <summary>A body's paragraphs, in order: what stands between its blank lines.</summary>
    public static IReadOnlyList<string> Paragraphs(string body) =>
    [
        .. BlankLine().Split(body.ReplaceLineEndings("\n"))
            // A line broken inside a paragraph is how it was typed, not how it is read: a page wraps its own lines.
            .Select(OneLine)
            .Where(paragraph => paragraph.Length > 0),
    ];

    public static string BodyOf(IEnumerable<string> paragraphs) => string.Join("\n\n", paragraphs);

    private static string? Body(string? given, string path, List<(string Field, string Message)> errors)
    {
        var paragraphs = Paragraphs(given ?? string.Empty);
        var body = BodyOf(paragraphs);

        var problem = paragraphs.Count == 0 ? "Write at least one paragraph, or leave the page's words out altogether."
            : paragraphs.Count > TaxonomyLimits.MaxParagraphs ? $"Keep it to {TaxonomyLimits.MaxParagraphs} paragraphs."
            : body.Length > TaxonomyLimits.BodyMaxLength ? $"Keep it to {TaxonomyLimits.BodyMaxLength} characters."
            : paragraphs.Any(IsUnreadable) ? Unreadable
            : null;

        return Checked(body, problem, path, errors);
    }

    private static string? Line(string? given, string path, int most, List<(string Field, string Message)> errors)
    {
        var line = OneLine(given ?? string.Empty);

        var problem = line.Length == 0 ? "Fill this in."
            : line.Length > most ? $"Keep it to {most} characters."
            : IsUnreadable(line) ? Unreadable
            : null;

        return Checked(line, problem, path, errors);
    }

    private static string? Checked(string text, string? problem, string path, List<(string Field, string Message)> errors)
    {
        if (problem is null)
        {
            return text;
        }

        errors.Add((path, problem));
        return null;
    }

    private static string? Locale(
        string? given, string path, IReadOnlyList<string> locales, HashSet<string> seen, List<(string Field, string Message)> errors)
    {
        var locale = locales.FirstOrDefault(served => string.Equals(served, given?.Trim(), StringComparison.OrdinalIgnoreCase));
        if (locale is null)
        {
            errors.Add(($"{path}.locale", $"Use one of the catalogue's languages: {string.Join(", ", locales)}."));
            return null;
        }

        if (!seen.Add(locale))
        {
            errors.Add(($"{path}.locale", $"{locale} is given twice. Give each language once."));
            return null;
        }

        return locale;
    }

    private static string OneLine(string text) =>
        string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>
    /// Nothing a person can read, or a control or format character, which a page would draw as nothing or as
    /// something it is not.
    /// </summary>
    private static bool IsUnreadable(string text) =>
        !text.Any(char.IsLetterOrDigit)
        || text.Any(character => char.IsControl(character) || char.GetUnicodeCategory(character) == UnicodeCategory.Format);

    [GeneratedRegex(@"\n\s*\n", RegexOptions.CultureInvariant)]
    private static partial Regex BlankLine();
}
