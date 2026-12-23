using System.Globalization;

namespace PantryCooks.BuildingBlocks.Kitchen;

/// <summary>
/// An exact positive amount, numerator over denominator, always in lowest terms (RP.1.8, PC-142): 1½ is 3/2, 0.25 is
/// 1/4. The family schema's <c>rational</c> (PF-04), so every amount PantryCooks keeps is a valid document, and the
/// type scaling and conversion do their arithmetic in (<c>.claude/rules/recipes.md</c>: "rational-friendly"). Recipes'
/// since RP.1.8, and a building block since RP.5.3, because a shopping list adds amounts up in it too.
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
