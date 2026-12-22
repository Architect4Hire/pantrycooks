using PantryCooks.BuildingBlocks.Kitchen;

namespace PantryCooks.Recipes.Domain.Managers.Parsing;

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
