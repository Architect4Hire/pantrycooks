namespace PantryCooks.Recipes.Domain.Managers.Scaling;

/// <summary>An amount the rounding table has made kitchen-friendly, in the unit it chose.</summary>
/// <param name="UnitKey">Catalog's unit key, or null for a count of things (the author's own word, if any, is kept).</param>
/// <param name="Low">The amount, or a range's low.</param>
/// <param name="High">A range's high, greater than its low; null for one amount.</param>
/// <param name="About">The amount shown is more than <see cref="KitchenRounding.AboutBeyond"/> from the exact one.</param>
/// <param name="Smallest">The exact amount was below the unit's smallest step, and was raised to it.</param>
internal sealed record RoundedAmount(string? UnitKey, Exact Low, Exact? High, bool About, bool Smallest);

/// <summary>
/// The rounding table (RP.2.1, CK-01, PC-227): how a scaled amount becomes one a cook can measure — "6 oz", not
/// "0.375 lb"; "1/2 egg", never "0.33 eggs". **One versioned table, on the server**, so the web page, the server's render
/// and the apps show the same figure (<c>.claude/rules/recipes.md</c>, "Scaling and conversion"). A change to any
/// figure here is a new <see cref="Version"/>, and the scaling fixture says what it changed.
/// </summary>
/// <remarks>
/// <para>
/// The scaled amount is exact (<see cref="Exact"/>) until this table rounds it, once, to the nearest step of the unit it
/// chooses; an amount exactly halfway goes up. The unit is chosen by the exact amount, within the author's own system:
/// a US measure stays US and a metric one metric, because changing system is US / metric's job (RP.2.2, CK-02).
/// </para>
/// <code>
/// US volume, in teaspoons   under 1 tsp          tsp    nearest ⅛, never below ⅛
///                           1 tsp – under 1 tbsp tsp    nearest ¼            (3 tsp is 1 tbsp)
///                           1 tbsp – under ¼ cup tbsp   nearest ½            (4 tbsp is ¼ cup)
///                           ¼ – under ½ cup      cup    when ¼, ⅓ or ½ cup is within 5%; otherwise tbsp
///                           ½ cup and up         cup    whole and ¼ ⅓ ½ ⅔ ¾; below 1 cup, tbsp when no cup is within 10%
/// fl oz, pint, quart, gallon                     kept while at least 1 of it (fl oz nearest ½, the rest ¼); below
///                                                that, down the ladder above
/// US weight, in ounces      under 2 oz           oz     nearest ¼, never below ¼
///                           2 oz – under 1 lb    oz     nearest ½            (16 oz is 1 lb)
///                           1 lb and up          lb     nearest ¼
/// Metric, in g or ml        under 10             g, ml  nearest 1, never below 1
///                           10 – 499             g, ml  nearest 5            (kitchen-v2; v1 rounded 100–499 to 10)
///                           500 – 999            g, ml  nearest 10
///                           1000 and up          kg, L  nearest 0.05
/// Counts                    under 3                     nearest ½, never below ½   ("No 0.33 eggs", PC-226)
///                           3 and up                    whole
/// </code>
/// <para>
/// A range takes the unit its low end chooses, and rounds both ends in it, so 2–3 tsp stays teaspoons rather than
/// becoming "½–1 tbsp"; two ends that round alike are one amount.
/// </para>
/// </remarks>
public static class KitchenRounding
{
    /// <summary>The table's version, named on every scaled read so a client can tell which figures it was given.</summary>
    /// <remarks>
    /// <c>kitchen-v2</c> (RP.2.2, PC-237) rounds 100–499 g or ml to the nearest 5 rather than 10, so a cup of flour is
    /// the 125 g its citation says rather than 130 g; nothing else moved.
    /// </remarks>
    public const string Version = "kitchen-v2";

    /// <summary>An amount shown further than this from the exact one says so: "about ½ egg".</summary>
    public const decimal AboutBeyond = 0.10m;

    /// <summary>Between ¼ and ½ cup, a cup measure is used only when it is this close; otherwise tablespoons.</summary>
    public const decimal CupWithin = 0.05m;

    private enum Family
    {
        UsVolume,
        UsWeight,
        MetricWeight,
        MetricVolume,
    }

    /// <summary>Every Catalog unit the table rounds, its family and its size in the family's base unit.</summary>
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
        ["g"] = (Family.MetricWeight, Exact.Whole(1)),
        ["kg"] = (Family.MetricWeight, Exact.Whole(1000)),
        ["ml"] = (Family.MetricVolume, Exact.Whole(1)),
        ["l"] = (Family.MetricVolume, Exact.Whole(1000)),
    };

    /// <summary>The fractions of a cup a set of measuring cups holds.</summary>
    private static readonly Exact[] CupFractions =
    [
        Exact.Zero, Exact.Of(1, 4), Exact.Of(1, 3), Exact.Of(1, 2), Exact.Of(2, 3), Exact.Of(3, 4), Exact.One,
    ];

    private static readonly Exact Eighth = Exact.Of(1, 8);
    private static readonly Exact Quarter = Exact.Of(1, 4);
    private static readonly Exact Half = Exact.Of(1, 2);
    private static readonly Exact Twentieth = Exact.Of(1, 20);

    /// <summary>The unit keys the table rounds by measure; any other unit, and none, is a count.</summary>
    public static IReadOnlyCollection<string> MeasuredUnits => Units.Keys;

    /// <summary>
    /// Rounds an exact scaled amount — or range — given in the author's unit (<paramref name="unitKey"/>, null or
    /// <c>each</c> for a count) into the unit the table chooses.
    /// </summary>
    internal static RoundedAmount Round(string? unitKey, Exact low, Exact? high)
    {
        if (unitKey is null || !Units.TryGetValue(unitKey, out var unit))
        {
            return RoundIn(unitKey, low, high, unitKey);
        }

        var baseLow = low * unit.Size;
        var target = Choose(unitKey, unit.Family, baseLow);
        var size = Units[target].Size;

        return RoundIn(target, baseLow / size, high is { } top ? top * unit.Size / size : null, target);
    }

    /// <summary>Which unit an exact amount, in its family's base unit, is best measured in.</summary>
    private static string Choose(string authorKey, Family family, Exact amount)
    {
        switch (family)
        {
            case Family.UsWeight:
                return amount < Exact.Whole(16) ? "oz" : "lb";

            case Family.MetricWeight:
                return amount < Exact.Whole(1000) ? "g" : "kg";

            case Family.MetricVolume:
                return amount < Exact.Whole(1000) ? "ml" : "l";
        }

        // A fluid ounce, a pint, a quart or a gallon is kept while there is at least one of it.
        if (authorKey is "fl-oz" or "pint" or "quart" or "gallon" && amount >= Units[authorKey].Size)
        {
            return authorKey;
        }

        if (amount < Exact.Whole(3))
        {
            return "tsp";
        }

        if (amount < Exact.Whole(12))
        {
            return "tbsp";
        }

        var cups = amount / Units["cup"].Size;
        var error = cups.RelativeError(Step("cup", cups));

        if (amount < Exact.Whole(24))
        {
            return error <= CupWithin ? "cup" : "tbsp";
        }

        return error > AboutBeyond && amount < Exact.Whole(48) ? "tbsp" : "cup";
    }

    /// <summary>Rounds an amount, or a range, already in <paramref name="unitKey"/>, then names it in the unit a cook reads.</summary>
    private static RoundedAmount RoundIn(string? unitKey, Exact low, Exact? high, string? resultKey)
    {
        var (lowShown, lowSmallest) = Measure(unitKey, low);

        if (high is not { } top)
        {
            var about = !lowSmallest && low.RelativeError(lowShown) > AboutBeyond;
            var (key, shown) = Promote(resultKey, lowShown);
            return new RoundedAmount(key, shown, null, about, lowSmallest);
        }

        var (highShown, highSmallest) = Measure(unitKey, top);
        var smallest = lowSmallest || highSmallest;
        var rangeAbout = !smallest
            && (low.RelativeError(lowShown) > AboutBeyond || top.RelativeError(highShown) > AboutBeyond);

        if (highShown > lowShown)
        {
            return new RoundedAmount(resultKey, lowShown, highShown, rangeAbout, smallest);
        }

        // Two ends that round alike are one amount, named as one amount is: 2⅞–3 tsp is 1 tbsp.
        var (oneKey, one) = Promote(resultKey, highShown);
        return new RoundedAmount(oneKey, one, null, rangeAbout, smallest);
    }

    /// <summary>The amount at the unit's step, and whether it had to be raised to the smallest step.</summary>
    private static (Exact Shown, bool Smallest) Measure(string? unitKey, Exact amount)
    {
        var least = Least(unitKey);
        if (amount < least)
        {
            return (least, true);
        }

        var shown = Step(unitKey, amount);
        return (shown < least ? least : shown, false);
    }

    /// <summary>The smallest amount the unit is ever shown in.</summary>
    private static Exact Least(string? unitKey) => unitKey switch
    {
        "tsp" => Eighth,
        "tbsp" or "fl-oz" => Half,
        "cup" or "pint" or "quart" or "gallon" or "oz" or "lb" => Quarter,
        "g" or "ml" => Exact.One,
        "kg" or "l" => Twentieth,
        _ => Half,
    };

    /// <summary>The nearest amount the unit's step allows.</summary>
    private static Exact Step(string? unitKey, Exact amount) => unitKey switch
    {
        "tsp" => amount.Nearest(amount < Exact.One ? Eighth : Quarter),
        "tbsp" or "fl-oz" => amount.Nearest(Half),
        "cup" => NearestCup(amount),
        "pint" or "quart" or "gallon" or "lb" => amount.Nearest(Quarter),
        "oz" => amount.Nearest(amount < Exact.Whole(2) ? Quarter : Half),
        "g" or "ml" => amount.Nearest(Exact.Whole(amount < Exact.Whole(10) ? 1 : amount < Exact.Whole(500) ? 5 : 10)),
        "kg" or "l" => amount.Nearest(Twentieth),
        _ => amount.Nearest(amount < Exact.Whole(3) ? Half : Exact.One),
    };

    /// <summary>The nearest amount a set of measuring cups holds; halfway between two goes to the larger.</summary>
    private static Exact NearestCup(Exact amount)
    {
        var whole = Exact.Whole(amount.Floor);
        var best = whole;
        var bestDistance = Exact.Distance(amount, whole);

        foreach (var fraction in CupFractions)
        {
            var candidate = whole + fraction;
            var distance = Exact.Distance(amount, candidate);
            if (distance <= bestDistance)
            {
                (best, bestDistance) = (candidate, distance);
            }
        }

        return best;
    }

    /// <summary>
    /// Names a rounded amount in the larger unit it has become exactly: 3 tsp is 1 tbsp, 4 tbsp ¼ cup, 16 oz 1 lb,
    /// 1000 g 1 kg. Tablespoons become cups only at a cup measure, so 6 tbsp stays 6 tbsp.
    /// </summary>
    private static (string? UnitKey, Exact Amount) Promote(string? unitKey, Exact amount) => unitKey switch
    {
        "tsp" when amount >= Exact.Whole(3) => ("tbsp", amount / Exact.Whole(3)),
        "tbsp" when amount >= Exact.Whole(4) && IsCupMeasure(amount / Exact.Whole(16)) => ("cup", amount / Exact.Whole(16)),
        "oz" when amount >= Exact.Whole(16) => ("lb", amount / Exact.Whole(16)),
        "g" when amount >= Exact.Whole(1000) => ("kg", amount / Exact.Whole(1000)),
        "ml" when amount >= Exact.Whole(1000) => ("l", amount / Exact.Whole(1000)),
        _ => (unitKey, amount),
    };

    private static bool IsCupMeasure(Exact cups) =>
        CupFractions.Any(fraction => Exact.Whole(cups.Floor) + fraction == cups);
}
