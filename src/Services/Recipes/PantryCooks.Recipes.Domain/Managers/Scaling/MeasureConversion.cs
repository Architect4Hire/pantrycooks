using PantryCooks.BuildingBlocks.Kitchen;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Recipes.Domain.Managers.Tags;

namespace PantryCooks.Recipes.Domain.Managers.Scaling;

/// <summary>The measuring systems a recipe can be shown in (RP.2.2, CK-02).</summary>
public static class MeasuringSystems
{
    /// <summary>US customary: ounces and pounds, teaspoons, tablespoons and cups.</summary>
    public const string Us = "us";

    /// <summary>Metric: grams and kilograms, millilitres and litres — and the 5 and 15 ml spoons.</summary>
    public const string Metric = "metric";

    public static IReadOnlyList<string> All { get; } = [Us, Metric];
}

/// <summary>
/// An amount to round in the other measuring system: expressed in that family's base unit — <c>g</c>, <c>ml</c>,
/// <c>oz</c> or <c>tsp</c> — for <see cref="KitchenRounding"/> to choose the unit and round once.
/// </summary>
/// <param name="BaseKey">The base unit the amounts are in.</param>
/// <param name="Low">The amount, or a range's low.</param>
/// <param name="High">A range's high, or null.</param>
/// <param name="NoWeight">A weighed ingredient with no density, kept as a volume (the prompt's restriction).</param>
/// <param name="NoVolume">
/// An ingredient a recipe measures by the cup, with no density, kept as a weight in US units — the same rule the other
/// way: an ingredient with no density keeps its unit and says so (<c>.claude/rules/recipes.md</c>).
/// </param>
internal sealed record Converted(string BaseKey, Exact Low, Exact? High, bool NoWeight = false, bool NoVolume = false);

/// <summary>
/// The conversion between US customary and metric (RP.2.2, CK-02, PC-234): <c>units-v1</c>, the rules the owner
/// approved. Exact, from NIST Handbook 44's definitions, and rounded once, afterwards, by the rounding table.
/// </summary>
/// <remarks>
/// <code>
/// Metric   oz, lb                      → g, kg
///          a volume under ¼ cup        → tsp and tbsp: a US spoon is within 1.5% of the metric 5 and 15 ml spoons
///          ¼ cup and up, weighed       → g by the ingredient's density; with none, ml, and the line says so
///          ¼ cup and up, otherwise     → ml, L
/// US       ml, L                       → tsp, tbsp, cups
///          g, kg of an answered ingredient (weighed, by volume, poured) with a density → cups
///          g, kg otherwise             → oz, lb: a weight of chicken stays a weight
/// </code>
/// A count, a container and an amount already in the system shown are not converted. A density is used as Catalog's
/// editor entered it — "125 g per 1 cup" — so a cup of flour is exactly the cited 125 g, not 125 g by way of a rounded
/// grams per millilitre.
/// </remarks>
internal static class MeasureConversion
{
    /// <summary>The conversion rules' version, named on every read that asks for a system.</summary>
    public const string Version = "units-v1";

    /// <summary>1 oz in grams, exactly: the building block's (RP.5.3).</summary>
    internal static readonly Exact GramsPerOunce = KitchenUnits.GramsPerOunce;

    /// <summary>1 tsp in millilitres, exactly: the building block's (RP.5.3).</summary>
    internal static readonly Exact MillilitresPerTeaspoon = KitchenUnits.MillilitresPerTeaspoon;

    /// <summary>¼ cup: below it, a volume stays in spoons in either system.</summary>
    private static readonly Exact QuarterCup = Exact.Whole(12);

    /// <summary>
    /// Whether a line in <paramref name="unitKey"/> is written in the other system from <paramref name="system"/>, so
    /// that showing it as written is worth saying. A spoon is in both; a count is in neither.
    /// </summary>
    public static bool IsOtherSystem(string? unitKey, string system) =>
        KitchenUnits.TryGet(unitKey, out var family, out _) && (system == MeasuringSystems.Metric
            ? family is MeasureFamily.UsWeight || (family is MeasureFamily.UsVolume && unitKey is not ("tsp" or "tbsp"))
            : family is MeasureFamily.MetricWeight or MeasureFamily.MetricVolume);

    /// <summary>The system a unit is written in, or null for a spoon or a count, which belong to both or neither.</summary>
    public static string? SystemOf(string? unitKey) =>
        IsOtherSystem(unitKey, MeasuringSystems.Metric) ? MeasuringSystems.Us
        : IsOtherSystem(unitKey, MeasuringSystems.Us) ? MeasuringSystems.Metric
        : null;

    /// <summary>
    /// The amount — already scaled — in <paramref name="system"/>, ready to round; or null when the line needs no
    /// conversion: a count, a container, an amount already in that system, or a spoon amount in metric that is already
    /// a spoon.
    /// </summary>
    public static Converted? Convert(string? unitKey, Exact low, Exact? high, string system, IngredientMeasureFacts? facts)
    {
        if (!KitchenUnits.TryGet(unitKey, out var family, out var size))
        {
            return null;
        }

        Exact baseLow = low * size;
        Exact? baseHigh = high is { } top ? top * size : null;

        return system == MeasuringSystems.Metric ? ToMetric(unitKey!, family, baseLow, baseHigh, facts) : ToUs(family, baseLow, baseHigh, facts);
    }

    private static Converted? ToMetric(string unitKey, MeasureFamily family, Exact low, Exact? high, IngredientMeasureFacts? facts)
    {
        switch (family)
        {
            case MeasureFamily.UsWeight:
                return new Converted("g", low * GramsPerOunce, high * GramsPerOunce);

            case MeasureFamily.UsVolume when low < QuarterCup:
                // A spoon amount stays a spoon. Written in spoons, it needs nothing; written in another US unit, it is
                // said in spoons ("1 fl oz" is 2 tbsp), by the US ladder.
                return unitKey is "tsp" or "tbsp" ? null : new Converted("tsp", low, high);

            case MeasureFamily.UsVolume:
                var millilitres = low * MillilitresPerTeaspoon;
                Exact? highMillilitres = high is { } top ? top * MillilitresPerTeaspoon : null;

                if (facts?.Measure != IngredientMeasures.Weighed)
                {
                    return new Converted("ml", millilitres, highMillilitres);
                }

                return GramsPerMillilitre(facts.Density) is { } density
                    ? new Converted("g", millilitres * density, highMillilitres * density)
                    : new Converted("ml", millilitres, highMillilitres, NoWeight: true);

            default:
                return null;
        }
    }

    private static Converted? ToUs(MeasureFamily family, Exact low, Exact? high, IngredientMeasureFacts? facts)
    {
        switch (family)
        {
            case MeasureFamily.MetricVolume:
                return new Converted("tsp", low / MillilitresPerTeaspoon, high / MillilitresPerTeaspoon);

            case MeasureFamily.MetricWeight:
                // A weight of an ingredient a recipe measures by the cup becomes cups; any other stays a weight.
                if (facts?.Measure is not null && GramsPerMillilitre(facts.Density) is { } density)
                {
                    var perTeaspoon = density * MillilitresPerTeaspoon;
                    return new Converted("tsp", low / perTeaspoon, high / perTeaspoon);
                }

                return new Converted("oz", low / GramsPerOunce, high / GramsPerOunce, NoVolume: facts?.Measure is not null);

            default:
                return null;
        }
    }

    /// <summary>Grams per millilitre, exactly, from the density as Catalog's editor entered it; null when it has none.</summary>
    private static Exact? GramsPerMillilitre(DensityFact? density)
    {
        if (density is null || !KitchenUnits.TryGet(density.Unit, out var family, out var size)
            || !KitchenUnits.IsVolume(family)
            || Exact.FromDecimal(density.Grams) is not { IsZero: false } grams
            || Exact.FromDecimal(density.Amount) is not { IsZero: false } amount)
        {
            return null;
        }

        var millilitres = family == MeasureFamily.UsVolume ? size * MillilitresPerTeaspoon : size;
        return grams / (amount * millilitres);
    }
}
