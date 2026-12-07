namespace PantryCooks.Recipes.Domain.Managers.Parsing;

/// <summary>
/// The ingredient line parser's confidence rule (RP.1.8, PC-144): every parse starts at 100, and each thing that makes
/// it less certain takes off a fixed amount and is recorded by its code, so an editor sees <em>why</em> a line was
/// sent to them. A parse at <see cref="Threshold"/> or above is <c>parsed</c>; below it, <c>needs-review</c>.
/// </summary>
/// <remarks>
/// <para>
/// Versioned with the grammar (<see cref="ParserVersion"/>), never configuration: the threshold says what a stored
/// <c>parsed</c> means, and a different number on another host would make the same line mean two things.
/// </para>
/// <para>
/// The weights were set so that one thing the parser cannot know — an ingredient it does not recognise, two
/// ingredients where one was expected, an amount it cannot read — sends the line to a person on its own, while the
/// small uncertainties a cook would not notice (a plural, an adjective dropped, a can size in brackets) do not, unless
/// several meet in one line.
/// </para>
/// </remarks>
public static class ParseReasons
{
    /// <summary>The grammar and the rule this code implements: a line parsed by an older one is parsed again on its next save.</summary>
    public const string ParserVersion = "2026.12.1";

    /// <summary>At or above: <c>parsed</c>, used without a person. Below: <c>needs-review</c>.</summary>
    public const int Threshold = 80;

    /// <summary>No ingredient in the catalogue is the item: an unknown stays unknown, never a nearest match.</summary>
    public const string NoIngredient = "no-ingredient";

    /// <summary>"Butter or margarine", "salt and pepper": two ingredients where one was expected. Never guessed between.</summary>
    public const string Alternatives = "alternatives";

    /// <summary>"1 cup plus 2 tablespoons": an amount in two units.</summary>
    public const string CompoundAmount = "compound-amount";

    /// <summary>"Juice of 1 lemon": the amount belongs to a different ingredient than the one named first.</summary>
    public const string OfConstruction = "of-construction";

    /// <summary>A range whose high is not greater than its low: kept as text, no quantity.</summary>
    public const string RangeReversed = "range-reversed";

    /// <summary>The line starts with a figure the grammar cannot read as an amount.</summary>
    public const string UnreadableAmount = "unreadable-amount";

    /// <summary>"For the sauce:" — a heading typed as a line. It belongs in a group's name.</summary>
    public const string Heading = "heading";

    /// <summary>
    /// Another ingredient or amount offered beside the line's own after "or" — "(or margarine)", "(or 1 tsp dried)",
    /// ", or ⅛ tsp garlic powder" — which may carry a different allergen than the one matched. Not when the
    /// alternative is the matched ingredient by another name: "chickpeas (or garbanzo beans)".
    /// </summary>
    public const string AlternativeNoted = "alternative-noted";

    /// <summary>
    /// "1 tsp salt, black pepper": a part after the item's comma that is a different ingredient, which the line's
    /// structure would otherwise lose.
    /// </summary>
    public const string AnotherIngredient = "another-ingredient";

    /// <summary>"For garnish: 1 Tbsp parsley": a label in front of the line, which belongs in a group's name.</summary>
    public const string LabelPrefix = "label-prefix";

    /// <summary>The ingredient matched only once describing words ("large", "low-sodium", "chopped") were set aside.</summary>
    public const string ModifiersDropped = "modifiers-dropped";

    /// <summary>The ingredient matched only through the fixed English plural rules.</summary>
    public const string Inflected = "inflected";

    /// <summary>"1 can (15 oz)": a package size, which scaling will not scale.</summary>
    public const string PackageSize = "package-size";

    /// <summary>"8 C (2 quarts)": a second amount in brackets beside the first.</summary>
    public const string AsideAmount = "aside-amount";

    /// <summary>The preparation note is longer than the family schema keeps; the original text still has it.</summary>
    public const string NoteTooLong = "note-too-long";

    /// <summary>What each reason costs.</summary>
    public static IReadOnlyDictionary<string, int> Penalties { get; } = new Dictionary<string, int>(StringComparer.Ordinal)
    {
        [NoIngredient] = 60,
        [Alternatives] = 40,
        [CompoundAmount] = 40,
        [OfConstruction] = 30,
        [RangeReversed] = 50,
        [UnreadableAmount] = 25,
        [Heading] = 50,
        [AlternativeNoted] = 25,
        [AnotherIngredient] = 40,
        [LabelPrefix] = 10,
        [ModifiersDropped] = 10,
        [Inflected] = 5,
        [PackageSize] = 5,
        [AsideAmount] = 5,
        [NoteTooLong] = 10,
    };

    /// <summary>100 less every reason's cost, never below 0.</summary>
    public static int Confidence(IEnumerable<string> reasons) =>
        Math.Max(0, 100 - reasons.Distinct(StringComparer.Ordinal).Sum(reason => Penalties[reason]));
}

/// <summary>Where a line's parse stands (RP.1.8).</summary>
public static class ParseStatuses
{
    /// <summary>The parser's reading, at or above the threshold: used without a person.</summary>
    public const string Parsed = "parsed";

    /// <summary>The parser's reading, below the threshold: in the editors' review queue until a person confirms it.</summary>
    public const string NeedsReview = "needs-review";

    /// <summary>A person's reading: kept until the line's text changes, whatever the parser later makes of it.</summary>
    public const string Confirmed = "confirmed";

    /// <summary>
    /// Never stored: a line written before RP.1.8 that no save has parsed yet. Its recipe's next save parses it.
    /// </summary>
    public const string Unparsed = "unparsed";

    /// <summary>Whether a parse in this state may be used without a person: shown publicly, and read by pantry match.</summary>
    public static bool IsTrusted(string? status) => status is Parsed or Confirmed;
}
