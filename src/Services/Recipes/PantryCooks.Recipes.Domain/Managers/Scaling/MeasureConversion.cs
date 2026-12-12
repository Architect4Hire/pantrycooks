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

    /// <summary>1 oz = 28.349523125 g exactly (NIST Handbook 44: 1 lb = 453.59237 g).</summary>
    internal static readonly Exact GramsPerOunce = Exact.Of(45_359_237, 1_600_000);

    /// <summary>1 tsp = 4.92892159375 ml exactly (NIST Handbook 44: 1 gal = 231 cubic inches).</summary>
    internal static readonly Exact MillilitresPerTeaspoon = Exact.Of(157_725_491, 32_000_000);

    /// <summary>¼ cup: below it, a volume stays in spoons in either system.</summary>
    private static readonly Exact QuarterCup = Exact.Whole(12);

    private enum Family
    {
        UsVolume,
        UsWeight,
        MetricVolume,
        MetricWeight,
    }

    /// <summary>Each measured unit's family and its size in the family's base unit (tsp, oz, ml, g).</summary>
    private static readonly Dictionary<string, (Family Family, Exact Size)> Units = new(StringComparer.Ordinal)
    {
        ["tsp"] = (Family.UsVolume, Exact.Whole(1)),
        ["tbsp"] = (Family.UsVolume, Exact.Whole(3)),
        ["fl-oz"] = (Family.UsVolume, Exact.Whole(6)),
        ["cup"] = (Family.UsVolume, Exact.Whole(48)),
        ["pint"] = (Family.UsVolume, Exact.Whole(96)),
        ["quart"] = (Family.UsVolume, Exact.Whole(192)),
        ["gallon"] = (Family.UsVolume, Exact.Whole(768)),
        ["oz"] = (Family.UsWeight, Exact.Whole(1)),
        ["lb"] = (Family.UsWeight, Exact.Whole(16)),
        ["ml"] = (Family.MetricVolume, Exact.Whole(1)),
        ["l"] = (Family.MetricVolume, Exact.Whole(1000)),
        ["g"] = (Family.MetricWeight, Exact.Whole(1)),
        ["kg"] = (Family.MetricWeight, Exact.Whole(1000)),
    };

    /// <summary>
    /// Whether a line in <paramref name="unitKey"/> is written in the other system from <paramref name="system"/>, so
    /// that showing it as written is worth saying. A spoon is in both; a count is in neither.
    /// </summary>
    public static bool IsOtherSystem(string? unitKey, string system) =>
        unitKey is not null && Units.TryGetValue(unitKey, out var unit) && (system == MeasuringSystems.Metric
            ? unit.Family is Family.UsWeight || (unit.Family is Family.UsVolume && unitKey is not ("tsp" or "tbsp"))
            : unit.Family is Family.MetricWeight or Family.MetricVolume);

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
        if (unitKey is null || !Units.TryGetValue(unitKey, out var unit))
        {
            return null;
        }

        Exact baseLow = low * unit.Size;
        Exact? baseHigh = high is { } top ? top * unit.Size : null;

        return system == MeasuringSystems.Metric ? ToMetric(unitKey, unit.Family, baseLow, baseHigh, facts) : ToUs(unit.Family, baseLow, baseHigh, facts);
    }

    private static Converted? ToMetric(string unitKey, Family family, Exact low, Exact? high, IngredientMeasureFacts? facts)
    {
        switch (family)
        {
            case Family.UsWeight:
                return new Converted("g", low * GramsPerOunce, high * GramsPerOunce);

            case Family.UsVolume when low < QuarterCup:
                // A spoon amount stays a spoon. Written in spoons, it needs nothing; written in another US unit, it is
                // said in spoons ("1 fl oz" is 2 tbsp), by the US ladder.
                return unitKey is "tsp" or "tbsp" ? null : new Converted("tsp", low, high);

            case Family.UsVolume:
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

    private static Converted? ToUs(Family family, Exact low, Exact? high, IngredientMeasureFacts? facts)
    {
        switch (family)
        {
            case Family.MetricVolume:
                return new Converted("tsp", low / MillilitresPerTeaspoon, high / MillilitresPerTeaspoon);

            case Family.MetricWeight:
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
        if (density is null || !Units.TryGetValue(density.Unit, out var unit)
            || unit.Family is not (Family.UsVolume or Family.MetricVolume)
            || Exact.FromDecimal(density.Grams) is not { IsZero: false } grams
            || Exact.FromDecimal(density.Amount) is not { IsZero: false } amount)
        {
            return null;
        }

        var millilitres = unit.Family == Family.UsVolume ? unit.Size * MillilitresPerTeaspoon : unit.Size;
        return grams / (amount * millilitres);
    }
}
