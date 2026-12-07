using System.Globalization;

namespace PantryCooks.Recipes.Domain.Managers.Parsing;

/// <summary>
/// An exact positive amount, numerator over denominator, always in lowest terms (RP.1.8, PC-142): 1½ is 3/2, 0.25 is
/// 1/4. The family schema's <c>rational</c> (PF-04), so every amount PantryCooks keeps is a valid document, and the
/// type scaling and conversion will do their arithmetic in (<c>.claude/rules/recipes.md</c>: "rational-friendly").
/// </summary>
/// <remarks>
/// Never a <see cref="double"/>: a third of a cup is a third, and a floating-point 0.333… scaled by three is not one.
/// </remarks>
public readonly record struct Rational : IComparable<Rational>
{
    /// <summary>The largest numerator or denominator kept: the family schema's bound.</summary>
    public const long MaxTerm = 1_000_000_000;

    private Rational(long numerator, long denominator)
    {
        Numerator = numerator;
        Denominator = denominator;
    }

    public long Numerator { get; }

    public long Denominator { get; }

    /// <summary>
    /// The amount <paramref name="numerator"/>/<paramref name="denominator"/> in lowest terms, or null when it is not
    /// a positive amount within <see cref="MaxTerm"/> once reduced.
    /// </summary>
    public static Rational? Of(long numerator, long denominator)
    {
        if (numerator <= 0 || denominator <= 0)
        {
            return null;
        }

        var divisor = Gcd(numerator, denominator);
        var reduced = new Rational(numerator / divisor, denominator / divisor);

        return reduced.Numerator > MaxTerm || reduced.Denominator > MaxTerm ? null : reduced;
    }

    /// <summary>A whole number and a fraction: 1 and 1/2 is 3/2. Null when it overflows or is not positive.</summary>
    public static Rational? Mixed(long whole, long numerator, long denominator)
    {
        if (whole < 0 || numerator < 0 || denominator <= 0 || whole > MaxTerm || numerator > MaxTerm || denominator > MaxTerm)
        {
            return null;
        }

        return Of((whole * denominator) + numerator, denominator);
    }

    /// <summary>
    /// A decimal as the author wrote it — "1.5", ".25" — exactly: 1.5 is 3/2. Null for one with more than six
    /// decimal places, which is a measurement nobody makes in a kitchen.
    /// </summary>
    public static Rational? FromDecimal(string text)
    {
        var point = text.IndexOf('.', StringComparison.Ordinal);
        var whole = point < 0 ? text : text[..point];
        var fraction = point < 0 ? string.Empty : text[(point + 1)..];

        if (fraction.Length > 6 || (whole.Length == 0 && fraction.Length == 0) || whole.Length > 9)
        {
            return null;
        }

        var denominator = (long)Math.Pow(10, fraction.Length);
        var wholePart = whole.Length == 0 ? 0 : long.Parse(whole, NumberStyles.None, CultureInfo.InvariantCulture);
        var fractionPart = fraction.Length == 0 ? 0 : long.Parse(fraction, NumberStyles.None, CultureInfo.InvariantCulture);

        return Mixed(wholePart, fractionPart, denominator);
    }

    public int CompareTo(Rational other) =>
        (Numerator * other.Denominator).CompareTo(other.Numerator * Denominator);

    public static bool operator <(Rational left, Rational right) => left.CompareTo(right) < 0;

    public static bool operator >(Rational left, Rational right) => left.CompareTo(right) > 0;

    public static bool operator <=(Rational left, Rational right) => left.CompareTo(right) <= 0;

    public static bool operator >=(Rational left, Rational right) => left.CompareTo(right) >= 0;

    /// <summary>
    /// The amount as a cook reads it: "2", "1/16", "1 1/2". The server's formatting, so a page, the SSR render and
    /// the apps agree on it (<c>.claude/rules/frontend.md</c>).
    /// </summary>
    public string ToDisplay()
    {
        var whole = Numerator / Denominator;
        var remainder = Numerator % Denominator;

        return (whole, remainder) switch
        {
            (_, 0) => whole.ToString(CultureInfo.InvariantCulture),
            (0, _) => string.Create(CultureInfo.InvariantCulture, $"{remainder}/{Denominator}"),
            _ => string.Create(CultureInfo.InvariantCulture, $"{whole} {remainder}/{Denominator}"),
        };
    }

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Numerator}/{Denominator}");

    private static long Gcd(long left, long right)
    {
        while (right != 0)
        {
            (left, right) = (right, left % right);
        }

        return left;
    }
}

/// <summary>What a line's amount is (the family schema's <c>quantity</c>).</summary>
public static class QuantityKinds
{
    /// <summary>One exact amount: "2", "1 1/2".</summary>
    public const string Amount = "amount";

    /// <summary>From one amount to a greater one: "2–3".</summary>
    public const string Range = "range";

    /// <summary>"Salt, to taste": no amount, and none to scale.</summary>
    public const string ToTaste = "to-taste";

    public static IReadOnlyList<string> All { get; } = [Amount, Range, ToTaste];
}

/// <summary>
/// A line's amount in structure (RP.1.8): an exact amount, a range whose high is greater than its low, or "to taste".
/// </summary>
/// <param name="Kind">One of <see cref="QuantityKinds"/>.</param>
/// <param name="Low">The amount, or a range's low; null for to taste.</param>
/// <param name="High">A range's high; null otherwise.</param>
public sealed record LineQuantity(string Kind, Rational? Low, Rational? High)
{
    public static LineQuantity Amount(Rational value) => new(QuantityKinds.Amount, value, null);

    public static LineQuantity ToTaste { get; } = new(QuantityKinds.ToTaste, null, null);

    /// <summary>A range, or null when its high is not greater than its low — which a receiver refuses (PF-04).</summary>
    public static LineQuantity? Range(Rational low, Rational high) =>
        high > low ? new LineQuantity(QuantityKinds.Range, low, high) : null;

    /// <summary>"1 1/2", "2–3", "to taste".</summary>
    public string ToDisplay() => Kind switch
    {
        QuantityKinds.Amount => Low!.Value.ToDisplay(),
        QuantityKinds.Range => $"{Low!.Value.ToDisplay()}–{High!.Value.ToDisplay()}",
        _ => "to taste",
    };
}

/// <summary>
/// The columns an ingredient line's parse and a yield's batch are stored in, bounded by the family schema (PF-04) so
/// every recipe kept here makes a valid document; a test holds them to <c>recipe.schema.json</c>.
/// </summary>
public static class RecipeParseLengths
{
    public const int Status = 20;

    /// <summary>Every reason code, space-separated, with room to spare.</summary>
    public const int Reasons = 400;

    public const int ParserVersion = 20;

    public const int QuantityKind = 10;

    /// <summary>The family schema's <c>key</c>.</summary>
    public const int UnitKey = 60;

    /// <summary>The family schema's <c>unitText</c>.</summary>
    public const int UnitText = 50;

    /// <summary>The family schema's <c>shortText</c>, which an item and a preparation are.</summary>
    public const int Item = 200;

    public const int Preparation = 200;
}

/// <summary>A quantity as its five columns, and back.</summary>
public static class QuantityColumns
{
    public static (string? Kind, long? LowNumerator, long? LowDenominator, long? HighNumerator, long? HighDenominator) Of(
        LineQuantity? quantity) =>
        quantity is null
            ? (null, null, null, null, null)
            : (quantity.Kind, quantity.Low?.Numerator, quantity.Low?.Denominator, quantity.High?.Numerator, quantity.High?.Denominator);

    /// <summary>The quantity the columns hold, or null when they hold none — or one no rule would have written.</summary>
    public static LineQuantity? Read(string? kind, long? lowNumerator, long? lowDenominator, long? highNumerator, long? highDenominator)
    {
        Rational? Value(long? numerator, long? denominator) =>
            numerator is { } n && denominator is { } d ? Rational.Of(n, d) : null;

        return kind switch
        {
            QuantityKinds.ToTaste => LineQuantity.ToTaste,
            QuantityKinds.Amount when Value(lowNumerator, lowDenominator) is { } amount => LineQuantity.Amount(amount),
            QuantityKinds.Range when Value(lowNumerator, lowDenominator) is { } low && Value(highNumerator, highDenominator) is { } high =>
                LineQuantity.Range(low, high),
            _ => null,
        };
    }
}
