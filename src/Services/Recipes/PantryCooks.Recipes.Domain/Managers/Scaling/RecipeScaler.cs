using System.Globalization;
using PantryCooks.Recipes.Domain.Managers.Parsing;
using PantryCooks.Recipes.Domain.Managers.Recipes;

namespace PantryCooks.Recipes.Domain.Managers.Scaling;

/// <summary>
/// Scales one ingredient line (RP.2.1, CK-01): deterministic domain code, never a model, and the same on every host
/// (<c>.claude/rules/recipes.md</c>, "Scaling and conversion").
/// </summary>
/// <remarks>
/// <para>
/// Only a line whose parse may be used without a person is scaled (PC-145), and only the measure it begins with: the
/// amount is multiplied exactly, rounded once by <see cref="KitchenRounding"/>, and written back in front of the rest
/// of the author's own words (PC-229). Nothing in the author's text is changed but the measure and the number of the
/// one counted word — "2 cloves", "2 red onions" (PC-230).
/// </para>
/// <para>
/// A line that cannot be scaled honestly is not scaled at all, and says so (<see cref="ScaledLineStates.NotScaled"/>),
/// rather than being shown with an amount for the wrong number of people.
/// </para>
/// </remarks>
internal static class RecipeScaler
{
    private static readonly RecipeScaledLineServiceModel AsWritten =
        new(ScaledLineStates.AsWritten, null, null, null, null, []);

    private static readonly RecipeScaledLineServiceModel NotScaled =
        new(ScaledLineStates.NotScaled, null, null, null, null, []);

    /// <summary>The factor that takes a recipe serving <paramref name="from"/> to <paramref name="to"/>.</summary>
    public static Exact Factor(int to, int from) => Exact.Of(to, from);

    /// <summary>The line at <paramref name="factor"/> times the amounts its author wrote.</summary>
    public static RecipeScaledLineServiceModel Scale(string text, LineParse? parse, Exact factor)
    {
        ArgumentNullException.ThrowIfNull(text);

        if (parse is null || !ParseStatuses.IsTrusted(parse.Status) || parse.Quantity is null)
        {
            return HasAmount(text) ? NotScaled : AsWritten;
        }

        if (parse.Quantity.Kind == QuantityKinds.ToTaste)
        {
            return AsWritten;
        }

        // The measure is read from the text itself, so it can be replaced in it; when it is not the measure the
        // trusted parse says the line has — a person's reading that differs from the words — it is not scaled.
        var measure = IngredientLineGrammar.ReadMeasure(text);
        if (measure is null || measure.Quantity != parse.Quantity || measure.UnitKey != parse.UnitKey
            || measure.UnitText != parse.UnitText || IngredientUnits.IsJudged(measure.UnitWord) || measure.SecondMeasure)
        {
            return NotScaled;
        }

        var low = Exact.From(parse.Quantity.Low!.Value) * factor;
        Exact? high = parse.Quantity.High is { } top ? Exact.From(top) * factor : null;

        var rounded = KitchenRounding.Round(measure.UnitKey, low, high);

        // An amount no recipe can hold — a stored figure near the family schema's bound, scaled up — is not scaled,
        // rather than failing the read for everyone who asks for that count.
        if (!Holdable(rounded.Low) || (rounded.High is { } roundedHigh && !Holdable(roundedHigh)))
        {
            return NotScaled;
        }
        var plural = EnglishCount.IsPlural(rounded.High ?? rounded.Low);
        var figure = Figure(rounded);

        string? unitWord = rounded.UnitKey is { } key && KitchenRounding.MeasuredUnits.Contains(key)
            ? UnitWord(key, plural)
            : measure.UnitWord is { } word ? EnglishCount.Inflect(word, plural) : null;

        var amount = string.Join(
            ' ',
            new[] { figure }
                .Concat(measure.AsidesBefore)
                .Append(unitWord is null ? null : measure.Size)
                .Append(unitWord)
                .Concat(measure.AsidesAfter)
                .Where(part => !string.IsNullOrEmpty(part)));

        // With no unit the line counts the item itself, so its own last word takes the number: "2 red onions".
        var rest = measure.UnitWord is null && parse.Item is { } item ? CountedItem(measure.Rest, item, plural) : measure.Rest;

        var notes = new List<string>();
        if (rounded.Smallest)
        {
            notes.Add(ScaledLineNotes.Smallest);
        }
        else if (rounded.About)
        {
            notes.Add(ScaledLineNotes.About);
        }

        if (IngredientLineGrammar.IsContainer(measure.UnitWord) && !(rounded.Low.IsWhole && (rounded.High?.IsWhole ?? true)))
        {
            notes.Add(ScaledLineNotes.PartOfPackage);
        }

        // A count has no Catalog unit to name, "each" included: its word, if any, is in the amount.
        var unit = rounded.UnitKey is { } roundedKey && KitchenRounding.MeasuredUnits.Contains(roundedKey) ? roundedKey : null;

        return new RecipeScaledLineServiceModel(
            ScaledLineStates.Scaled, amount, rest, Quantity(rounded, figure), unit, notes);
    }

    private static bool Holdable(Exact value) => Rational.Of(value.Numerator, value.Denominator) is not null;

    /// <summary>
    /// Whether the line holds an amount — a measure it begins with, "a pinch", "an onion", or a figure anywhere — so that
    /// leaving it unscaled must be said. Read from the words alone, so a line waiting for a person answers as it will
    /// once it is trusted: whether a line has an amount does not depend on whether its ingredient is known.
    /// </summary>
    private static bool HasAmount(string text) =>
        IngredientLineGrammar.ReadMeasure(text) is not null
        || text.Any(character => char.IsDigit(character) || char.GetUnicodeCategory(character) == UnicodeCategory.OtherNumber);

    /// <summary>"1 1/2", "6–9", "1.25": fractions for US measures and counts, decimals for metric (PC-227).</summary>
    private static string Figure(RoundedAmount amount)
    {
        string Of(Exact value) => IsMetric(amount.UnitKey)
            ? value.ToDecimal().ToString("0.##", CultureInfo.InvariantCulture)
            : value.ToRational().ToDisplay();

        return amount.High is { } high ? $"{Of(amount.Low)}–{Of(high)}" : Of(amount.Low);
    }

    private static bool IsMetric(string? unitKey) => unitKey is "g" or "kg" or "ml" or "l";

    /// <summary>A Catalog unit as a cook reads it, in the number its amount needs.</summary>
    private static string UnitWord(string unitKey, bool plural) => unitKey switch
    {
        "l" => "L",
        "fl-oz" => "fl oz",
        "cup" or "pint" or "quart" or "gallon" => plural ? unitKey + "s" : unitKey,
        _ => unitKey,
    };

    /// <summary>
    /// The counted item's last word in the number its amount needs, when the item is what the rest begins with:
    /// "red onion, cut into wedges" becomes "red onions, cut into wedges". Anything else is left as written.
    /// </summary>
    private static string CountedItem(string rest, string item, bool plural)
    {
        if (!rest.StartsWith(item, StringComparison.OrdinalIgnoreCase))
        {
            return rest;
        }

        var start = item.LastIndexOf(' ') + 1;
        var word = rest[start..item.Length];
        return string.Concat(rest.AsSpan(0, start), EnglishCount.Inflect(word, plural), rest.AsSpan(item.Length));
    }

    private static RecipeQuantityServiceModel Quantity(RoundedAmount amount, string display)
    {
        static RecipeRationalServiceModel Of(Exact value)
        {
            var rational = value.ToRational();
            return new RecipeRationalServiceModel(rational.Numerator, rational.Denominator);
        }

        return amount.High is { } high
            ? new RecipeQuantityServiceModel(QuantityKinds.Range, null, Of(amount.Low), Of(high), display)
            : new RecipeQuantityServiceModel(QuantityKinds.Amount, Of(amount.Low), null, null, display);
    }
}
