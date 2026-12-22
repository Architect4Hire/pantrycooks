using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using PantryCooks.BuildingBlocks.Kitchen;
using PantryCooks.BuildingBlocks.Text;

namespace PantryCooks.Recipes.Domain.Managers.Parsing;

/// <summary>
/// One word form to look up in the ingredient projection, and what it costs the parse if it is the one that matches.
/// </summary>
/// <param name="Form">A matching form (<see cref="MatchingForm"/>).</param>
/// <param name="Reasons">The reasons a match on this form adds.</param>
public sealed record FormCandidate(string Form, IReadOnlyList<string> Reasons);

/// <summary>
/// What the grammar made of a line before any ingredient is looked up: its structure, the reasons for doubt it has
/// already found, and the forms to look the item up by, in the order they are tried.
/// </summary>
/// <param name="Quantity">The amount, or null when the line gives none the grammar can read.</param>
/// <param name="UnitKey">Catalog's unit key, or null.</param>
/// <param name="UnitText">The author's own word for the unit, or null.</param>
/// <param name="Item">The ingredient as the author named it, or null.</param>
/// <param name="Preparation">Everything the author said about it beyond its name, or null.</param>
/// <param name="Optional">Whether the author marked it optional.</param>
/// <param name="Reasons">The reasons for doubt the grammar found.</param>
/// <param name="Candidates">The forms to look the item up by, best first.</param>
/// <param name="HasAlternatives">Whether the item names two ingredients unless the catalogue knows the whole phrase.</param>
/// <param name="Others">
/// The other phrases in the line that may name an ingredient: each alternative offered after "or", and each part
/// after the item's comma. The matcher checks them against the item's match (PC-144).
/// </param>
public sealed record LineReading(
    LineQuantity? Quantity,
    string? UnitKey,
    string? UnitText,
    string? Item,
    string? Preparation,
    bool Optional,
    IReadOnlyList<string> Reasons,
    IReadOnlyList<FormCandidate> Candidates,
    bool HasAlternatives,
    IReadOnlyList<OtherPhrase>? Others = null);

/// <summary>Another phrase in a line that may name an ingredient, and the forms to look it up by.</summary>
/// <param name="IsAlternative">
/// True for an alternative offered after "or" — "(or margarine)" — which costs the parse unless it is the item's own
/// ingredient by another name; false for a part after the item's comma — "salt, black pepper" — which costs it only when
/// it is a different ingredient.
/// </param>
/// <param name="Candidates">The forms to look it up by, best first.</param>
public sealed record OtherPhrase(bool IsAlternative, IReadOnlyList<FormCandidate> Candidates);

/// <summary>
/// The ingredient line grammar (RP.1.8, RC-02, PC-143): deterministic, English, and the same on every host. It reads a
/// line as the author typed it into its parts and never changes the text itself, which is kept beside the parse.
/// </summary>
/// <remarks>
/// <code>
/// line      := [label ":"] [quantity] [aside] [unit] [aside] ["of"] item [, preparation] [(aside)] [optional]
/// quantity  := amount | amount ("-" | "–" | "to" | "or") amount | "to taste"
/// amount    := 2 | 1.5 | .5 | ½ | 1½ | 1 ½ | 1/2 | 1 1/2 | 1-1/2 | one … twelve | a | an (before a unit)
/// unit      := one of Catalog's units in any of its words, or a count word Catalog lacks (clove, can, pinch …)
/// item      := up to the first comma, semicolon or dash outside brackets
/// </code>
/// The item is looked up whole first, then by the fixed English plural rules, then with describing words set aside
/// one at a time from the front ("large", "low-sodium", "chopped") and form words from the back ("chunks",
/// "florets"). The describing words are a closed list with no food in it, so "peanut butter" can never become
/// "butter". A phrase joining two foods with "and" or "or" is looked up whole and never split: unless the catalogue
/// knows "half-and-half", it goes to a person.
/// </remarks>
public static partial class IngredientLineGrammar
{
    /// <summary>The locale the grammar reads: English only, and the lookup's words are <c>en-US</c>.</summary>
    public const string Locale = "en-US";

    /// <summary>The family schema's bound on an item and a preparation note (PF-04's <c>shortText</c>).</summary>
    public const int MaxNote = 200;

    private const string Vulgar = "½⅓⅔¼¾⅕⅖⅗⅘⅙⅚⅛⅜⅝⅞⅐⅑⅒";

    private static readonly Dictionary<char, (int Numerator, int Denominator)> VulgarValues = new()
    {
        ['½'] = (1, 2),
        ['⅓'] = (1, 3),
        ['⅔'] = (2, 3),
        ['¼'] = (1, 4),
        ['¾'] = (3, 4),
        ['⅕'] = (1, 5),
        ['⅖'] = (2, 5),
        ['⅗'] = (3, 5),
        ['⅘'] = (4, 5),
        ['⅙'] = (1, 6),
        ['⅚'] = (5, 6),
        ['⅛'] = (1, 8),
        ['⅜'] = (3, 8),
        ['⅝'] = (5, 8),
        ['⅞'] = (7, 8),
        ['⅐'] = (1, 7),
        ['⅑'] = (1, 9),
        ['⅒'] = (1, 10),
    };

    /// <summary>Fractions written in words, by their words with any hyphen a space.</summary>
    private static readonly Dictionary<string, (int Numerator, int Denominator)> FractionWords = new(StringComparer.OrdinalIgnoreCase)
    {
        ["half a"] = (1, 2),
        ["half an"] = (1, 2),
        ["one half"] = (1, 2),
        ["a half"] = (1, 2),
        ["half"] = (1, 2),
        ["one third"] = (1, 3),
        ["a third"] = (1, 3),
        ["two thirds"] = (2, 3),
        ["one quarter"] = (1, 4),
        ["a quarter"] = (1, 4),
        ["one fourth"] = (1, 4),
        ["three quarters"] = (3, 4),
        ["three fourths"] = (3, 4),
    };

    private static readonly Dictionary<string, int> NumberWords = new(StringComparer.OrdinalIgnoreCase)
    {
        ["one"] = 1,
        ["two"] = 2,
        ["three"] = 3,
        ["four"] = 4,
        ["five"] = 5,
        ["six"] = 6,
        ["seven"] = 7,
        ["eight"] = 8,
        ["nine"] = 9,
        ["ten"] = 10,
        ["eleven"] = 11,
        ["twelve"] = 12,
    };

    /// <summary>
    /// Words that describe an ingredient without being one, in their matching form: size, freshness, a diet label, a
    /// preparation done before measuring. Set aside one at a time, from the front, only after the whole phrase has
    /// not matched. Deliberately not here: <c>ground</c>, <c>dried</c>, <c>frozen</c>, <c>canned</c>, <c>smoked</c>,
    /// a colour, <c>sweet</c>, <c>hot</c> — each can make a different ingredient, and a different pantry item.
    /// </summary>
    private static readonly string[] Modifiers =
    [
        "extra large", "extra lean", "low sodium", "reduced sodium", "no salt added", "low fat", "reduced fat",
        "fat free", "non fat", "no sugar added", "sugar free", "salt free", "skin on", "bone in", "room temperature",
        "small", "medium", "large", "jumbo", "big", "fresh", "freshly", "ripe", "raw", "organic", "tart", "nonfat",
        "lite", "light", "lean", "unsweetened", "unsalted", "unbleached", "plain", "chopped", "diced", "minced",
        "sliced", "shredded", "grated", "crushed", "crumbled", "mashed", "cooked", "uncooked", "peeled", "pitted",
        "seeded", "cubed", "halved", "quartered", "julienned", "packed", "sifted", "softened", "melted", "beaten",
        "toasted", "roasted", "grilled", "boneless", "skinless", "trimmed", "rinsed", "drained", "thawed", "finely",
        "coarsely", "roughly", "thinly", "very", "lightly", "well", "dry", "instant", "whole", "seedless", "golden",
        "dark", "chunky", "granulated", "cold", "warm", "chilled", "percent",
    ];

    /// <summary>Words naming the shape a food is cut into, set aside from the back: "zucchini chunks" is zucchini.</summary>
    private static readonly HashSet<string> FormWords = new(StringComparer.Ordinal)
    {
        "chunks", "pieces", "caps", "florets", "wedges", "halves", "slices", "cubes", "strips", "spears", "leaves",
        "sprigs",
    };

    /// <summary>Sizes that may stand before a unit: "2 medium stalks".</summary>
    private static readonly HashSet<string> SizeWords = new(StringComparer.OrdinalIgnoreCase) { "small", "medium", "large" };

    /// <summary>Words after "a" that make it no amount at all.</summary>
    private static readonly HashSet<string> VagueWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "few", "little", "bit", "couple", "lot", "generous", "good",
    };

    /// <summary>Containers whose size in brackets is a package size rather than a second measure.</summary>
    private static readonly HashSet<string> Containers = new(StringComparer.OrdinalIgnoreCase)
    {
        "can", "cans", "tin", "tins", "jar", "jars", "package", "packages", "pkg", "packet", "packets", "box", "boxes",
        "bag", "bags", "bottle", "bottles", "carton", "cartons", "container", "containers", "envelope", "envelopes",
    };

    /// <summary>Reads one line. Never throws for any text; a line it cannot read says so in its reasons.</summary>
    public static LineReading Read(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return Read(text, inner: false);
    }

    /// <summary>
    /// Reads one line, or — <paramref name="inner"/> — one alternative inside a line, whose own neighbours are not
    /// looked at again.
    /// </summary>
    private static LineReading Read(string text, bool inner)
    {
        var reasons = new List<string>();
        var work = Clean(text);

        // "For garnish: 1 Tbsp parsley" — a label glued to the line, which belongs in a group's name.
        if (LabelPattern().Match(work) is { Success: true } label && label.Length < work.Length)
        {
            work = work[label.Length..].Trim();
            reasons.Add(ParseReasons.LabelPrefix);
        }

        // "For the sauce:" — the whole line is a heading.
        if (work.EndsWith(':') && !work.Any(char.IsDigit))
        {
            return new LineReading(null, null, null, null, null, false, [ParseReasons.Heading], [], false);
        }

        var optional = false;
        if (OptionalPattern().IsMatch(work))
        {
            optional = true;
            work = Collapse(OptionalPattern().Replace(work, " ")).Trim(' ', ',');
        }

        var toTaste = false;
        if (ToTastePattern().IsMatch(work))
        {
            toTaste = true;
            work = Collapse(ToTastePattern().Replace(work, " ")).Trim(' ', ',');
        }

        var position = 0;
        LineQuantity? quantity = null;
        var article = false;

        if (ReadQuantity(work, ref position, reasons) is { } read)
        {
            quantity = read.Quantity;
            article = read.Article;
        }
        else if (position == 0 && work.Length > 0 && (char.IsDigit(work[0]) || Vulgar.Contains(work[0], StringComparison.Ordinal)))
        {
            // A figure at the start that is not an amount: "6-inch skewers", "1/0 cup".
            reasons.Add(ParseReasons.UnreadableAmount);
        }

        var asides = new List<string>();
        var rest = work[position..].TrimStart();

        rest = ReadAside(rest, asides, reasons, precedingUnit: null);

        string? unitKey = null;
        string? unitText = null;
        var words = rest.Split(' ', 3, StringSplitOptions.RemoveEmptyEntries);

        // "2 medium stalks celery", "1 large can tomatoes": a size before the unit is the unit's.
        string? size = null;
        if (quantity is not null && words.Length >= 2 && SizeWords.Contains(words[0]) && IngredientUnits.IsUnitWord(words[1]))
        {
            size = words[0];
            words = rest[words[0].Length..].TrimStart().Split(' ', 3, StringSplitOptions.RemoveEmptyEntries);
        }

        if (IngredientUnits.Read(words, amountGiven: quantity is not null) is { } unit)
        {
            unitKey = unit.Key;
            unitText = size is null ? unit.Text : $"{size} {unit.Text}";
            rest = string.Join(' ', words.Skip(unit.Taken)).TrimStart();
            rest = ReadAside(rest, asides, reasons, unit.Text);
        }
        else if (size is not null)
        {
            // The size was not a unit's after all: it stays with the item.
            words = rest.Split(' ', 3, StringSplitOptions.RemoveEmptyEntries);
        }
        else if (article && words.Length > 0 && VagueWords.Contains(words[0]))
        {
            // "A few sprigs", "a little oil": the article is not one of anything.
            quantity = null;
        }

        // "1 cup plus 2 tablespoons flour": two units in one amount. The figures are not kept.
        if (CompoundPattern().Match(rest) is { Success: true } compound)
        {
            reasons.Add(ParseReasons.CompoundAmount);
            var after = rest[compound.Length..].TrimStart();
            var secondPosition = 0;
            ReadQuantity(after, ref secondPosition, []);
            var secondWords = after[secondPosition..].TrimStart().Split(' ', 3, StringSplitOptions.RemoveEmptyEntries);
            rest = IngredientUnits.Read(secondWords, amountGiven: true) is { } second
                ? string.Join(' ', secondWords.Skip(second.Taken))
                : after[secondPosition..];
            quantity = null;
            unitKey = null;
            unitText = null;
        }

        if (rest.StartsWith("of ", StringComparison.OrdinalIgnoreCase))
        {
            rest = rest[3..].TrimStart();
        }

        // "Juice of 1 lemon": the amount is the lemon's, and the line is the juice. A person decides.
        if (quantity is null && unitText is null && OfPattern().IsMatch(rest))
        {
            reasons.Add(ParseReasons.OfConstruction);
            return new LineReading(null, null, null, null, Note(rest, reasons), optional, reasons, [], false);
        }

        if (toTaste && quantity is null)
        {
            quantity = LineQuantity.ToTaste;
        }

        var (item, itemAsides, tailSegments) = SplitItem(rest);
        var tail = string.Join(", ", tailSegments);

        var noteParts = asides.Concat(itemAsides).ToList();
        var note = string.Join(' ', noteParts);
        if (tail.Length > 0)
        {
            note = note.Length > 0 ? $"{note}, {tail}" : tail;
        }

        // The other phrases that may name an ingredient: every alternative offered after "or" — "(or margarine)",
        // ", or ⅛ tsp garlic powder", "(or 1 tsp dried)" — and every part after the item's comma, "salt, black pepper".
        // The matcher decides what each costs, because only it knows whether one is the item's own ingredient.
        var others = new List<OtherPhrase>();
        if (!inner)
        {
            foreach (Match alternative in AlternativePhrasePattern().Matches(note))
            {
                others.Add(new OtherPhrase(true, Read(alternative.Groups["phrase"].Value.Trim(), inner: true).Candidates));
            }

            foreach (var segment in tailSegments.Where(segment => !segment.StartsWith("or ", StringComparison.OrdinalIgnoreCase)))
            {
                var segmentForm = MatchingForm.Normalize(WithoutBrackets(segment, []));
                var segmentTokens = segmentForm.Length == 0 ? [] : segmentForm.Split(' ');
                others.Add(new OtherPhrase(false, Candidates(segmentForm, false, segmentTokens.Contains("or") || segmentTokens.Contains("and"))));
            }
        }

        var preparation = Note(note, reasons);

        if (item.Length > MaxNote)
        {
            item = string.Empty;
        }

        var form = MatchingForm.Normalize(item);
        var tokens = form.Length == 0 ? [] : form.Split(' ');
        var alternatives = tokens.Contains("or") || tokens.Contains("and") || item.Contains('&', StringComparison.Ordinal)
            || SlashBetweenWordsPattern().IsMatch(item);

        return new LineReading(
            quantity,
            unitKey,
            unitText,
            item.Length == 0 ? null : item,
            preparation,
            optional,
            reasons,
            Candidates(form, IngredientUnits.IsCan(unitText), alternatives),
            alternatives,
            others);
    }

    /// <summary>
    /// The forms to look the item up by, best first: the whole phrase (as canned food first when it came in a can),
    /// its singular by the English plural rules, then with describing words set aside one at a time, each again by
    /// the plural rules. A phrase that joins two foods is looked up whole only.
    /// </summary>
    internal static IReadOnlyList<FormCandidate> Candidates(string form, bool canned, bool alternatives)
    {
        var candidates = new List<FormCandidate>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        void Add(string candidate, params string[] reasons)
        {
            if (candidate.Length > 0 && seen.Add(candidate))
            {
                candidates.Add(new FormCandidate(candidate, reasons));
            }
        }

        void Tier(string phrase, params string[] reasons)
        {
            if (canned)
            {
                Add($"canned {phrase}", reasons);
            }

            Add(phrase, reasons);

            foreach (var singular in MatchingForm.SingularCandidates(phrase, Locale))
            {
                if (canned)
                {
                    Add($"canned {singular}", [.. reasons, ParseReasons.Inflected]);
                }

                Add(singular, [.. reasons, ParseReasons.Inflected]);
            }
        }

        if (form.Length == 0)
        {
            return candidates;
        }

        Tier(form);

        if (alternatives)
        {
            return candidates;
        }

        foreach (var shorter in Shortened(form))
        {
            Tier(shorter, ParseReasons.ModifiersDropped);
        }

        return candidates;
    }

    /// <summary>
    /// The phrase with describing words set aside: from the back first (form words), then one at a time from the
    /// front, each step a candidate of its own, so "nonfat plain yogurt" is tried as "plain yogurt" before "yogurt".
    /// Figures go with the words they describe ("99 percent lean").
    /// </summary>
    internal static IEnumerable<string> Shortened(string form)
    {
        var tokens = form.Split(' ').ToList();

        while (tokens.Count > 1 && FormWords.Contains(tokens[^1]))
        {
            tokens.RemoveAt(tokens.Count - 1);
            yield return string.Join(' ', tokens);
        }

        while (tokens.Count > 1)
        {
            var taken = LeadingModifier(tokens);
            if (taken == 0)
            {
                yield break;
            }

            tokens.RemoveRange(0, Math.Min(taken, tokens.Count - 1));
            yield return string.Join(' ', tokens);
        }
    }

    /// <summary>How many tokens at the front of <paramref name="tokens"/> are one describing word or figure; 0 when none.</summary>
    private static int LeadingModifier(IReadOnlyList<string> tokens)
    {
        if (tokens[0].All(char.IsDigit))
        {
            return 1;
        }

        foreach (var modifier in Modifiers.OrderByDescending(phrase => phrase.Length))
        {
            var parts = modifier.Split(' ');
            if (parts.Length <= tokens.Count && parts.Select((part, index) => tokens[index] == part).All(same => same))
            {
                return parts.Length;
            }
        }

        return 0;
    }

    /// <summary>Whether every word of the phrase describes and none names a food: "boneless", "fat-free".</summary>
    private static bool IsOnlyModifiers(string text)
    {
        var tokens = MatchingForm.Normalize(text).Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        if (tokens.Count == 0)
        {
            return false;
        }

        while (tokens.Count > 0)
        {
            var taken = LeadingModifier(tokens);
            if (taken == 0)
            {
                return false;
            }

            tokens.RemoveRange(0, taken);
        }

        return true;
    }

    /// <summary>
    /// The item, the bracketed asides inside it, and everything after it. The item runs to the first comma,
    /// semicolon or dash outside brackets — except that a first part made only of describing words joins the next,
    /// so "boneless, skinless chicken breast" is one item.
    /// </summary>
    private static (string Item, List<string> Asides, List<string> Tail) SplitItem(string rest)
    {
        var segments = TopLevelSegments(rest);
        if (segments.Count == 0)
        {
            return (string.Empty, [], []);
        }

        var first = segments[0];
        var used = 1;

        while (used < segments.Count && IsOnlyModifiers(WithoutBrackets(first, [])))
        {
            first = $"{first}, {segments[used]}";
            used++;
        }

        var asides = new List<string>();
        var item = Collapse(WithoutBrackets(first, asides)).Trim(' ', ',', '.');
        List<string> tail = [.. segments.Skip(used).Select(segment => segment.Trim()).Where(segment => segment.Length > 0)];

        return (item, asides, tail);
    }

    /// <summary>Splits on commas, semicolons and dashes that are not inside brackets.</summary>
    private static List<string> TopLevelSegments(string text)
    {
        var segments = new List<string>();
        var current = new StringBuilder();
        var depth = 0;

        foreach (var character in text)
        {
            switch (character)
            {
                case '(':
                    depth++;
                    break;
                case ')':
                    depth = Math.Max(0, depth - 1);
                    break;
            }

            if (depth == 0 && character is ',' or ';' or '—')
            {
                segments.Add(current.ToString().Trim());
                current.Clear();
                continue;
            }

            current.Append(character);
        }

        segments.Add(current.ToString().Trim());
        return [.. segments.Where(segment => segment.Length > 0)];
    }

    /// <summary>The text with every bracketed part taken out and added to <paramref name="asides"/>, brackets kept.</summary>
    private static string WithoutBrackets(string text, List<string> asides)
    {
        var outside = new StringBuilder();
        var inside = new StringBuilder();
        var depth = 0;

        foreach (var character in text)
        {
            if (character == '(')
            {
                depth++;
            }

            if (depth > 0)
            {
                inside.Append(character);
            }
            else
            {
                outside.Append(character);
            }

            if (character == ')' && depth > 0)
            {
                depth--;
                if (depth == 0)
                {
                    asides.Add(inside.ToString());
                    inside.Clear();
                }
            }
        }

        if (inside.Length > 0)
        {
            asides.Add(inside.ToString());
        }

        return outside.ToString();
    }

    /// <summary>
    /// A bracketed aside, or a hyphenated size such as "8-oz", at the front of <paramref name="rest"/>: taken off
    /// into <paramref name="asides"/>, with the reason it gives when it holds an amount of its own.
    /// </summary>
    private static string ReadAside(string rest, List<string> asides, List<string> reasons, string? precedingUnit)
    {
        while (true)
        {
            if (rest.StartsWith('(') && rest.IndexOf(')', StringComparison.Ordinal) is var close and > 0)
            {
                var aside = rest[..(close + 1)];
                asides.Add(aside);
                rest = rest[(close + 1)..].TrimStart();

                if (HasAmountAndUnit(aside[1..^1]))
                {
                    // "1 can (15 oz)" and "1 (15 oz) can": a container's size. "8 C (2 quarts)": a second measure.
                    var following = rest.Split(' ', 2)[0].TrimEnd('.', ',');
                    reasons.Add(Containers.Contains(following) || (precedingUnit is not null && Containers.Contains(precedingUnit.TrimEnd('.')))
                        ? ParseReasons.PackageSize
                        : ParseReasons.AsideAmount);
                }

                continue;
            }

            if (HyphenatedSizePattern().Match(rest) is { Success: true } size)
            {
                asides.Add(size.Value.Trim());
                rest = rest[size.Length..].TrimStart();
                reasons.Add(ParseReasons.PackageSize);
                continue;
            }

            return rest;
        }
    }

    /// <summary>Whether bracketed text holds an amount followed by a unit word: "15 oz", "about 2 C", "10 oz each".</summary>
    private static bool HasAmountAndUnit(string inner)
    {
        var words = inner.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (var index = 0; index < words.Length - 1; index++)
        {
            var word = words[index];
            if (word.Length > 0 && (char.IsDigit(word[^1]) || Vulgar.Contains(word[^1], StringComparison.Ordinal))
                && IngredientUnits.IsUnitWord(words[index + 1].TrimEnd(',', ';')))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The preparation note, or null; one longer than the family schema keeps is dropped with its reason.</summary>
    private static string? Note(string note, List<string> reasons)
    {
        var trimmed = Collapse(note).Trim(' ', ',', ';');
        if (trimmed.Length == 0)
        {
            return null;
        }

        if (trimmed.Length > MaxNote)
        {
            reasons.Add(ParseReasons.NoteTooLong);
            return null;
        }

        return trimmed;
    }

    /// <summary>
    /// The amount at <paramref name="position"/>: one amount, or a range of two. Moves <paramref name="position"/>
    /// past it. Null, position unmoved, when there is none — and a reversed range is no quantity, with its reason.
    /// </summary>
    private static (LineQuantity? Quantity, bool Article)? ReadQuantity(string text, ref int position, List<string> reasons)
    {
        var start = position;
        Rational low;

        if (ReadAmount(text, ref position) is { } figure)
        {
            low = figure;
        }
        else if (WordAmount(text, ref position) is { } word)
        {
            // "A" and "an" are one, and never the start of a range.
            if (word.Article)
            {
                return (LineQuantity.Amount(word.Value), true);
            }

            low = word.Value;
        }
        else
        {
            position = start;
            return null;
        }

        // "6-inch", "8-oz": the figure is a size, not an amount.
        if (position < text.Length && text[position] == '-' && position + 1 < text.Length && char.IsLetter(text[position + 1]))
        {
            position = start;
            return null;
        }

        var afterLow = position;
        if (RangeConnectorPattern().Match(text, position) is { Success: true } connector && connector.Index == position)
        {
            var highStart = position + connector.Length;
            var highPosition = highStart;

            // "2-3", "2 to 3", "two to three": the high is a figure or a word, never an article.
            var high = ReadAmount(text, ref highPosition)
                ?? (WordAmount(text, ref highPosition) is { Article: false } highWord ? highWord.Value : null);

            if (high is { } highValue)
            {
                position = highPosition;

                if (LineQuantity.Range(low, highValue) is { } range)
                {
                    return (range, false);
                }

                reasons.Add(ParseReasons.RangeReversed);
                return (null, false);
            }
        }

        position = afterLow;
        return (LineQuantity.Amount(low), false);
    }

    /// <summary>One figure: whole, decimal, typed or unicode fraction, or a mixed number in any of those.</summary>
    private static Rational? ReadAmount(string text, ref int position)
    {
        var start = position;

        if (position >= text.Length)
        {
            return null;
        }

        if (VulgarValues.TryGetValue(text[position], out var alone))
        {
            position++;
            return Rational.Of(alone.Numerator, alone.Denominator);
        }

        if (text[position] == '.' && position + 1 < text.Length && char.IsDigit(text[position + 1]))
        {
            var digits = Digits(text, position + 1);
            position = position + 1 + digits.Length;
            return Rational.FromDecimal("." + digits);
        }

        if (!char.IsDigit(text[position]))
        {
            return null;
        }

        var whole = Digits(text, position);
        position += whole.Length;

        // "1,000 g": a thousands separator, followed by exactly three figures.
        while (whole.Length <= 9 && position < text.Length && text[position] == ','
            && Digits(text, position + 1) is { Length: 3 } group)
        {
            whole += group;
            position += 4;
        }

        if (whole.Length > 9)
        {
            position = start;
            return null;
        }

        var wholeValue = long.Parse(whole, NumberStyles.None, CultureInfo.InvariantCulture);

        // 1.5
        if (position + 1 < text.Length && text[position] == '.' && char.IsDigit(text[position + 1]))
        {
            var fraction = Digits(text, position + 1);
            position += 1 + fraction.Length;
            return Rational.FromDecimal($"{whole}.{fraction}") is { } value ? value : Fail(ref position, start);
        }

        // 1/2
        if (Fraction(text, position) is { } typed)
        {
            position = typed.End;
            return Rational.Of(wholeValue, typed.Denominator) ?? Fail(ref position, start);
        }

        // 1½ or 1 ½
        var next = position;
        if (next < text.Length && text[next] == ' ')
        {
            next++;
        }

        if (next < text.Length && VulgarValues.TryGetValue(text[next], out var part))
        {
            position = next + 1;
            return Rational.Mixed(wholeValue, part.Numerator, part.Denominator);
        }

        // 1 1/2 or 1-1/2: a mixed number only when the fraction is a proper one.
        if (position < text.Length && text[position] is ' ' or '-'
            && position + 1 < text.Length && char.IsDigit(text[position + 1]))
        {
            var numeratorText = Digits(text, position + 1);
            var fractionStart = position + 1;
            if (numeratorText.Length <= 9 && Fraction(text, fractionStart + numeratorText.Length, numeratorText) is { } mixed
                && mixed.Numerator < mixed.Denominator)
            {
                position = mixed.End;
                return Rational.Mixed(wholeValue, mixed.Numerator, mixed.Denominator);
            }
        }

        return wholeValue == 0 ? Fail(ref position, start) : Rational.Of(wholeValue, 1);
    }

    /// <summary>A "/denominator" at <paramref name="position"/> after a numerator already read.</summary>
    private static (long Numerator, long Denominator, int End)? Fraction(string text, int position, string? numeratorText = null)
    {
        if (position + 1 >= text.Length || text[position] != '/' || !char.IsDigit(text[position + 1]))
        {
            return null;
        }

        var denominator = Digits(text, position + 1);
        if (denominator.Length > 9)
        {
            return null;
        }

        var numerator = numeratorText is null ? 0 : long.Parse(numeratorText, NumberStyles.None, CultureInfo.InvariantCulture);
        return (numerator, long.Parse(denominator, NumberStyles.None, CultureInfo.InvariantCulture), position + 1 + denominator.Length);
    }

    /// <summary>"one" … "twelve", "a dozen", or "a"/"an" — which the caller keeps only before a unit.</summary>
    private static (Rational Value, bool Article)? WordAmount(string text, ref int position)
    {
        var match = WordAmountPattern().Match(text, position);
        if (!match.Success || match.Index != position)
        {
            return null;
        }

        position += match.Length;
        var word = match.Groups["word"].Value;

        if (word.StartsWith("a dozen", StringComparison.OrdinalIgnoreCase) || word.Equals("dozen", StringComparison.OrdinalIgnoreCase))
        {
            return (Rational.Of(12, 1)!.Value, false);
        }

        if (FractionWords.TryGetValue(MultipleSpacesPattern().Replace(word.Replace('-', ' '), " "), out var fraction))
        {
            return (Rational.Of(fraction.Numerator, fraction.Denominator)!.Value, false);
        }

        return word.Equals("a", StringComparison.OrdinalIgnoreCase) || word.Equals("an", StringComparison.OrdinalIgnoreCase)
            ? (Rational.Of(1, 1)!.Value, true)
            : (Rational.Of(NumberWords[word], 1)!.Value, false);
    }

    private static Rational? Fail(ref int position, int start)
    {
        position = start;
        return null;
    }

    private static string Digits(string text, int position)
    {
        var end = position;
        while (end < text.Length && char.IsDigit(text[end]))
        {
            end++;
        }

        return text[position..end];
    }

    /// <summary>
    /// The line in one form whatever the keyboard: no-break spaces as spaces, the fraction slash as a slash, a
    /// unicode fraction after a digit and a space kept as typed, runs of space collapsed.
    /// </summary>
    private static string Clean(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var character in text)
        {
            builder.Append(character switch
            {
                ' ' or ' ' or ' ' or '\t' => ' ',
                '⁄' or '∕' => '/',
                _ => character,
            });
        }

        return Collapse(builder.ToString()).Trim();
    }

    private static string Collapse(string text) => MultipleSpacesPattern().Replace(text, " ");

    [GeneratedRegex(@"^\s*(for\s+[^:]{1,40}):\s*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LabelPattern();

    [GeneratedRegex(@"\(\s*optional\s*\)|,\s*optional\s*$|^\s*optional\s*:?\s*|,?\s*\bif desired\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OptionalPattern();

    [GeneratedRegex(@",?\s*\(?\s*(?:or\s+)?\bto taste\b\s*\)?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ToTastePattern();

    [GeneratedRegex(@"^\s*plus\s+(?=[\d½⅓⅔¼¾⅕⅖⅗⅘⅙⅚⅛⅜⅝⅞⅐⅑⅒.])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CompoundPattern();

    [GeneratedRegex(@"^[a-z][^,(]*?\bof\s+(?:[\d½⅓⅔¼¾⅕⅖⅗⅘⅙⅚⅛⅜⅝⅞⅐⅑⅒]|a\b|an\b|one\b|two\b|three\b|four\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OfPattern();

    [GeneratedRegex(@"\s*(?:-|–|—|\bto\b|\bor\b)\s*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RangeConnectorPattern();

    [GeneratedRegex(@"(?<word>half[ -]an?|(?:one|a)[ -]half|half|(?:one|a)[ -]third|two[ -]thirds|(?:one|a)[ -]quarter|one[ -]fourth|three[ -]quarters|three[ -]fourths|a dozen|dozen|one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve|an|a)(?=\s|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex WordAmountPattern();

    [GeneratedRegex(@"^[\d½⅓⅔¼¾⅕⅖⅗⅘⅙⅚⅛⅜⅝⅞⅐⅑⅒./]+-(?:oz|ounce|ounces|lb|lbs|pound|pounds|g|gram|grams|ml|fl\s?oz)\b\.?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex HyphenatedSizePattern();

    [GeneratedRegex(@"(?:^|[(,;]\s*)or\s+(?<phrase>[^(),;]+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AlternativePhrasePattern();

    [GeneratedRegex(@"[A-Za-z]\s*/\s*[A-Za-z]", RegexOptions.CultureInvariant)]
    private static partial Regex SlashBetweenWordsPattern();

    [GeneratedRegex(@"\s{2,}", RegexOptions.CultureInvariant)]
    private static partial Regex MultipleSpacesPattern();
}
