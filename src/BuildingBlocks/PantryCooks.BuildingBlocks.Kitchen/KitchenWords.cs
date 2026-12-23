using System.Globalization;

namespace PantryCooks.BuildingBlocks.Kitchen;

/// <summary>
/// How a rounded amount is said (RP.2.1, PC-227): fractions for US measures and counts, decimals for metric, and a
/// measured unit's word in the number its amount needs. The server's words, so a recipe page and a shopping list say an
/// amount alike (RP.5.3, PC-421).
/// </summary>
public static class KitchenWords
{
    /// <summary>"1 1/2", "6–9", "1.25": the figure of a rounded amount, a range's two ends joined by an en dash.</summary>
    public static string Figure(RoundedAmount amount)
    {
        ArgumentNullException.ThrowIfNull(amount);

        string Of(Exact value) => IsMetric(amount.UnitKey)
            ? value.ToDecimal().ToString("0.##", CultureInfo.InvariantCulture)
            : value.ToRational().ToDisplay();

        return amount.High is { } high ? $"{Of(amount.Low)}–{Of(high)}" : Of(amount.Low);
    }

    /// <summary>Whether a unit is written with a decimal figure: grams, kilograms, millilitres and litres.</summary>
    public static bool IsMetric(string? unitKey) => unitKey is "g" or "kg" or "ml" or "l";

    /// <summary>A measured unit as a cook reads it, in the number its amount needs: "cups", "L", "fl oz".</summary>
    public static string UnitWord(string unitKey, bool plural) => unitKey switch
    {
        "l" => "L",
        "fl-oz" => "fl oz",
        "cup" or "pint" or "quart" or "gallon" => plural ? unitKey + "s" : unitKey,
        _ => unitKey,
    };
}
