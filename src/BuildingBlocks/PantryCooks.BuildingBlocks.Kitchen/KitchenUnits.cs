namespace PantryCooks.BuildingBlocks.Kitchen;

/// <summary>Which ladder a measured unit is on: a system and a dimension.</summary>
public enum MeasureFamily
{
    UsVolume,
    UsWeight,
    MetricVolume,
    MetricWeight,
}

/// <summary>
/// The units a cook measures in, as Catalog keys them, and each one's exact size in its family's base unit — teaspoons,
/// ounces, millilitres or grams — from NIST Handbook 44's definitions (RP.2.2, PC-234). One table: the rounding table,
/// Recipes' conversion and a shopping list's totals all read it (RP.5.3, PC-421). Any other unit, and none, is a count.
/// </summary>
public static class KitchenUnits
{
    /// <summary>1 oz = 28.349523125 g exactly (NIST Handbook 44: 1 lb = 453.59237 g).</summary>
    public static readonly Exact GramsPerOunce = Exact.Of(45_359_237, 1_600_000);

    /// <summary>1 tsp = 4.92892159375 ml exactly (NIST Handbook 44: 1 gal = 231 cubic inches).</summary>
    public static readonly Exact MillilitresPerTeaspoon = Exact.Of(157_725_491, 32_000_000);

    private static readonly Dictionary<string, (MeasureFamily Family, Exact Size)> Units = new(StringComparer.Ordinal)
    {
        ["tsp"] = (MeasureFamily.UsVolume, Exact.Whole(1)),
        ["tbsp"] = (MeasureFamily.UsVolume, Exact.Whole(3)),
        ["fl-oz"] = (MeasureFamily.UsVolume, Exact.Whole(6)),
        ["cup"] = (MeasureFamily.UsVolume, Exact.Whole(48)),
        ["pint"] = (MeasureFamily.UsVolume, Exact.Whole(96)),
        ["quart"] = (MeasureFamily.UsVolume, Exact.Whole(192)),
        ["gallon"] = (MeasureFamily.UsVolume, Exact.Whole(768)),
        ["oz"] = (MeasureFamily.UsWeight, Exact.Whole(1)),
        ["lb"] = (MeasureFamily.UsWeight, Exact.Whole(16)),
        ["g"] = (MeasureFamily.MetricWeight, Exact.Whole(1)),
        ["kg"] = (MeasureFamily.MetricWeight, Exact.Whole(1000)),
        ["ml"] = (MeasureFamily.MetricVolume, Exact.Whole(1)),
        ["l"] = (MeasureFamily.MetricVolume, Exact.Whole(1000)),
    };

    /// <summary>Every measured unit's key; any other unit is a count.</summary>
    public static IReadOnlyCollection<string> Measured => Units.Keys;

    /// <summary>Whether <paramref name="unitKey"/> is a measured unit, and if so its family and its size in that family's base.</summary>
    public static bool TryGet(string? unitKey, out MeasureFamily family, out Exact size)
    {
        if (unitKey is not null && Units.TryGetValue(unitKey, out var unit))
        {
            (family, size) = unit;
            return true;
        }

        (family, size) = (default, Exact.Zero);
        return false;
    }

    /// <summary>A measured unit's size in its family's base unit.</summary>
    public static Exact SizeOf(string unitKey) => Units[unitKey].Size;

    /// <summary>The unit a family's sizes are given in: <c>tsp</c>, <c>oz</c>, <c>ml</c> or <c>g</c>.</summary>
    public static string BaseOf(MeasureFamily family) => family switch
    {
        MeasureFamily.UsVolume => "tsp",
        MeasureFamily.UsWeight => "oz",
        MeasureFamily.MetricVolume => "ml",
        _ => "g",
    };

    /// <summary>Whether the family measures volume (otherwise weight).</summary>
    public static bool IsVolume(MeasureFamily family) => family is MeasureFamily.UsVolume or MeasureFamily.MetricVolume;

    /// <summary>Whether the family is metric (otherwise US customary).</summary>
    public static bool IsMetric(MeasureFamily family) => family is MeasureFamily.MetricVolume or MeasureFamily.MetricWeight;

    /// <summary>
    /// An amount in one family's base unit, said in the base unit of the other family of the same dimension: teaspoons to
    /// millilitres, grams to ounces. Exact, by the two factors above.
    /// </summary>
    public static Exact Across(MeasureFamily from, Exact amount) => from switch
    {
        MeasureFamily.UsVolume => amount * MillilitresPerTeaspoon,
        MeasureFamily.MetricVolume => amount / MillilitresPerTeaspoon,
        MeasureFamily.UsWeight => amount * GramsPerOunce,
        _ => amount / GramsPerOunce,
    };

    /// <summary>The other system's family of the same dimension.</summary>
    public static MeasureFamily Opposite(MeasureFamily family) => family switch
    {
        MeasureFamily.UsVolume => MeasureFamily.MetricVolume,
        MeasureFamily.MetricVolume => MeasureFamily.UsVolume,
        MeasureFamily.UsWeight => MeasureFamily.MetricWeight,
        _ => MeasureFamily.UsWeight,
    };
}
