using PantryCooks.BuildingBlocks.Kitchen;
using PantryCooks.Recipes.Domain.Managers.Recipes;

namespace PantryCooks.Recipes.Domain.Managers.Parsing;

/// <summary>
/// What a structured amount, a unit and the words beside them may be, wherever a request carries them: a person's
/// confirmation of a line (PC-145) and a yield's measured batch (PC-124). Every problem goes into the caller's list
/// under the path of the field it is about.
/// </summary>
internal static class QuantityRules
{
    /// <summary>The amount, or null when there is none or it is not one, with any problem added.</summary>
    public static LineQuantity? Check(
        RecipeQuantityViewModel? quantity, string path, bool allowToTaste, List<(string Field, string Message)> errors)
    {
        if (quantity is null)
        {
            return null;
        }

        var kinds = allowToTaste ? QuantityKinds.All : [QuantityKinds.Amount, QuantityKinds.Range];

        switch (quantity.Kind)
        {
            case QuantityKinds.Amount:
                if (quantity.Low is not null || quantity.High is not null)
                {
                    errors.Add(($"{path}.value", "An amount has a value and no low or high; send a range for those."));
                    return null;
                }

                return Value(quantity.Value, $"{path}.value", errors) is { } value ? LineQuantity.Amount(value) : null;

            case QuantityKinds.Range:
                if (quantity.Value is not null)
                {
                    errors.Add(($"{path}.low", "A range has a low and a high and no value."));
                    return null;
                }

                var low = Value(quantity.Low, $"{path}.low", errors);
                var high = Value(quantity.High, $"{path}.high", errors);
                if (low is null || high is null)
                {
                    return null;
                }

                if (LineQuantity.Range(low.Value, high.Value) is { } range)
                {
                    return range;
                }

                errors.Add(($"{path}.high", "A range's high must be greater than its low."));
                return null;

            case QuantityKinds.ToTaste when allowToTaste:
                if (quantity.Value is not null || quantity.Low is not null || quantity.High is not null)
                {
                    errors.Add(($"{path}.kind", "To taste has no amount."));
                    return null;
                }

                return LineQuantity.ToTaste;

            default:
                errors.Add(($"{path}.kind", $"Choose one of: {string.Join(", ", kinds)}."));
                return null;
        }
    }

    /// <summary>The unit key, or null; one that is not Catalog's is a problem.</summary>
    public static string? Unit(string? unit, string path, List<(string Field, string Message)> errors)
    {
        if (string.IsNullOrWhiteSpace(unit))
        {
            return null;
        }

        var key = unit.Trim();
        if (!IngredientUnits.Keys.Contains(key, StringComparer.Ordinal))
        {
            errors.Add((path, $"Choose one of Catalog's units: {string.Join(", ", IngredientUnits.Keys)}."));
            return null;
        }

        return key;
    }

    /// <summary>Words trimmed, null when blank, and a problem when longer than <paramref name="limit"/>.</summary>
    public static string? Words(string? text, int limit, string path, List<(string Field, string Message)> errors)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var trimmed = text.Trim();
        if (trimmed.Length > limit)
        {
            errors.Add((path, $"Use at most {limit} characters."));
            return null;
        }

        return trimmed;
    }

    private static Rational? Value(RecipeRationalViewModel? value, string path, List<(string Field, string Message)> errors)
    {
        if (value?.Numerator is not { } numerator || value.Denominator is not { } denominator
            || numerator is < 1 or > Rational.MaxTerm || denominator is < 1 or > Rational.MaxTerm
            || Rational.Of(numerator, denominator) is not { } rational)
        {
            errors.Add((path, $"Give a numerator and a denominator, each a whole number from 1 to {Rational.MaxTerm:N0}."));
            return null;
        }

        return rational;
    }
}
