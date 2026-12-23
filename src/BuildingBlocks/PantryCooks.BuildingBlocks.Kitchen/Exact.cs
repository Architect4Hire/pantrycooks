using System.Globalization;

namespace PantryCooks.BuildingBlocks.Kitchen;

/// <summary>
/// A non-negative exact amount, numerator over denominator in lowest terms, for a kitchen's arithmetic: scaling
/// (RP.2.1) and adding up a shopping list (RP.5.3). Unlike <see cref="Rational"/>, which is what is stored and answered, it may be zero and is not bounded by the family
/// schema: a third of a cup times three is exactly one cup, and only the rounded answer has to be a valid amount.
/// </summary>
/// <remarks>
/// The terms stay well inside a <see cref="long"/>: a stored amount is at most 10⁹ over 10⁹, a factor at most 100
/// over 1, and a unit at most 1,000 of its base, and every product is reduced across before it is taken. Arithmetic
/// that would leave a <see cref="long"/> throws <see cref="OverflowException"/>, which a caller treats as "cannot be
/// worked out exactly" and never as a figure.
/// </remarks>
public readonly record struct Exact : IComparable<Exact>
{
    private Exact(long numerator, long denominator)
    {
        Numerator = numerator;
        Denominator = denominator;
    }

    public long Numerator { get; }

    public long Denominator { get; }

    public static Exact Zero { get; } = new(0, 1);

    public static Exact One { get; } = new(1, 1);

    public bool IsZero => Numerator == 0;

    public bool IsWhole => Denominator == 1;

    public static Exact Of(long numerator, long denominator)
    {
        if (numerator < 0 || denominator <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(denominator), "An exact amount is non-negative over a positive denominator.");
        }

        var divisor = Gcd(numerator, denominator);
        return new Exact(numerator / divisor, denominator / divisor);
    }

    public static Exact Whole(long value) => Of(value, 1);

    public static Exact From(Rational value) => Of(value.Numerator, value.Denominator);

    /// <summary>
    /// A decimal exactly — Catalog's "4.6 g per 1 tsp" is 46/10 — to at most nine places, rounded there, which is far
    /// finer than any kitchen figure. Null for a value that is negative or too large to hold.
    /// </summary>
    public static Exact? FromDecimal(decimal value)
    {
        if (value < 0 || value > 1_000_000_000m)
        {
            return null;
        }

        var places = Math.Min((int)value.Scale, 9);
        var denominator = (long)Math.Pow(10, places);
        return Of((long)decimal.Round(value * denominator, 0, MidpointRounding.AwayFromZero), denominator);
    }

    public static Exact operator *(Exact left, Exact right)
    {
        var first = Gcd(left.Numerator, right.Denominator);
        var second = Gcd(right.Numerator, left.Denominator);
        return Of(
            checked((left.Numerator / first) * (right.Numerator / second)),
            checked((left.Denominator / second) * (right.Denominator / first)));
    }

    public static Exact operator /(Exact left, Exact right) =>
        right.IsZero ? throw new DivideByZeroException() : left * new Exact(right.Denominator, right.Numerator);

    public static Exact operator +(Exact left, Exact right) => Of(
        checked((left.Numerator * right.Denominator) + (right.Numerator * left.Denominator)),
        checked(left.Denominator * right.Denominator));

    /// <summary>The distance between two amounts, never negative.</summary>
    public static Exact Distance(Exact left, Exact right)
    {
        var (high, low) = left >= right ? (left, right) : (right, left);
        return Of(
            checked((high.Numerator * low.Denominator) - (low.Numerator * high.Denominator)),
            checked(high.Denominator * low.Denominator));
    }

    public static bool operator <(Exact left, Exact right) => left.CompareTo(right) < 0;

    public static bool operator >(Exact left, Exact right) => left.CompareTo(right) > 0;

    public static bool operator <=(Exact left, Exact right) => left.CompareTo(right) <= 0;

    public static bool operator >=(Exact left, Exact right) => left.CompareTo(right) >= 0;

    public int CompareTo(Exact other) =>
        ((Int128)Numerator * other.Denominator).CompareTo((Int128)other.Numerator * Denominator);

    /// <summary>The whole part: 1 for 1¾.</summary>
    public long Floor => Numerator / Denominator;

    /// <summary>
    /// The nearest whole multiple of <paramref name="step"/>, an amount exactly halfway going up (PC-227): ⅛ tsp
    /// steps make 0.06 tsp nothing and 0.0625 tsp ⅛.
    /// </summary>
    public Exact Nearest(Exact step)
    {
        var steps = this / step;
        var count = ((Int128)steps.Numerator * 2 + steps.Denominator) / ((Int128)steps.Denominator * 2);
        return step * Whole((long)count);
    }

    /// <summary>How far <paramref name="shown"/> is from this amount, as a share of it.</summary>
    public decimal RelativeError(Exact shown) =>
        IsZero ? 0m : Distance(this, shown).ToDecimal() / ToDecimal();

    public decimal ToDecimal() => (decimal)Numerator / Denominator;

    /// <summary>The amount as the stored and answered type; it is positive and small once rounded.</summary>
    public Rational ToRational() =>
        Rational.Of(Numerator, Denominator) ?? throw new InvalidOperationException($"{this} is not an amount a recipe can hold.");

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Numerator}/{Denominator}");

    private static long Gcd(long left, long right)
    {
        while (right != 0)
        {
            (left, right) = (right, left % right);
        }

        return left == 0 ? 1 : left;
    }
}
