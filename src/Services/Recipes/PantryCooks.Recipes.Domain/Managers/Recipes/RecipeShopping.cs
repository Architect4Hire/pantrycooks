using System.Globalization;
using PantryCooks.BuildingBlocks.Kitchen;
using PantryCooks.Recipes.Contracts;
using PantryCooks.Recipes.Domain.Managers.Parsing;
using PantryCooks.Recipes.Domain.Managers.Scaling;

namespace PantryCooks.Recipes.Domain.Managers.Recipes;

/// <summary>
/// A public read's lines as a shopping list takes them (SL-01, RP.5.2). Made from the very read a cook's page draws, at
/// the same serving count and in the same system, so the list says what the page said.
/// </summary>
/// <remarks>
/// <b>An amount is never lost.</b> A line whose amount Recipes left as written — a pinch, "1 cup plus 2 tbsp", a line
/// still waiting for a person — has no <c>Amount</c>, so the list shows its whole text rather than a name with nothing
/// beside it.
/// </remarks>
internal static class RecipeShopping
{
    public static RecipeShoppingV1 From(RecipeServiceModel recipe) => new(
        recipe.Id,
        recipe.Slug,
        recipe.Title,
        recipe.Scaling?.Servings ?? recipe.Yield?.Servings,
        [.. recipe.IngredientGroups.SelectMany(group => group.Lines).Select(Line)]);

    private static RecipeShoppingLineV1 Line(RecipeIngredientLineServiceModel line)
    {
        var structure = line.Structure;
        var scaled = line.Scaled;

        // Scaled or converted: the page drew the new measure and the rest of the author's words.
        // A size in brackets after the measure — "2 cans (14 oz)" — is part of the amount, and only the whole line keeps
        // it, so such a line is given no amount of its own (RP.5.3).
        if (scaled is { State: ScaledLineStates.Scaled, Amount: { } amount } && !Bracketed(scaled.Rest))
        {
            var (plain, word) = Count(amount, scaled.Quantity, scaled.Unit);
            return new RecipeShoppingLineV1(
                line.Id,
                string.IsNullOrEmpty(scaled.Rest) ? amount : $"{amount} {scaled.Rest}",
                amount,
                Quantity(scaled.Quantity),
                scaled.Unit,
                structure?.Ingredient?.Key,
                structure?.Ingredient?.Name,
                structure?.Item,
                structure?.Optional ?? false,
                plain,
                word);
        }

        if (scaled is { State: ScaledLineStates.Scaled, Amount: { } sized })
        {
            return new RecipeShoppingLineV1(
                line.Id, $"{sized} {scaled.Rest}", null, null, null,
                structure?.Ingredient?.Key, structure?.Ingredient?.Name, structure?.Item, structure?.Optional ?? false);
        }

        // As written: the author's measure, when Recipes is sure of it. Left alone on a read that changed the others, it
        // is the text that says it.
        var written = scaled is null or { State: ScaledLineStates.AsWritten }
            && structure?.Quantity is { Kind: not QuantityKinds.ToTaste } quantity
            && SaysNoMore(line.Text, structure.UnitText)
            ? quantity
            : null;

        var words = written is null ? null : AmountWords(written, structure!.UnitText);
        var unit = written is null ? null : structure!.Unit;
        var (isPlain, countWord) = words is null ? (false, null) : Count(words, written, unit);

        return new RecipeShoppingLineV1(
            line.Id,
            line.Text,
            words,
            Quantity(written),
            unit,
            structure?.Ingredient?.Key,
            structure?.Ingredient?.Name,
            structure?.Item,
            structure?.Optional ?? false,
            isPlain,
            countWord);
    }

    /// <summary>
    /// Whether an amount is a plain count (RP.5.3): its figure alone — "3" — or its figure and one word — "2 cloves" —
    /// and that word in the singular. A measured unit is not a count, and an amount with anything more in it ("1 (14 oz)
    /// can", "2 large") is not a plain one, so a list never adds up two things it cannot be sure are alike.
    /// </summary>
    private static (bool Plain, string? Word) Count(string amount, RecipeQuantityServiceModel? quantity, string? unit)
    {
        if (quantity is null || (unit is not null && KitchenUnits.Measured.Contains(unit)))
        {
            return (false, null);
        }

        if (amount == quantity.Display)
        {
            return (true, null);
        }

        var tail = amount.StartsWith(quantity.Display + " ", StringComparison.Ordinal) ? amount[(quantity.Display.Length + 1)..] : null;
        return tail is { Length: > 0 } && tail.All(char.IsAsciiLetter)
            ? (true, EnglishCount.Inflect(tail.ToLowerInvariant(), plural: false))
            : (false, null);
    }

    /// <summary>
    /// Whether the author's words say no more about the amount than its figure and its unit, so that the two alone are the
    /// whole of it. "1 (14 oz) can" and "1 can (14 oz)" say a size the parse does not keep, and the line keeps it only in
    /// its words (RP.5.3): a list given "1 can" would lose it. The figure itself may be written any way — "1½", "2–3".
    /// </summary>
    private static bool SaysNoMore(string text, string? unitText)
    {
        var start = 0;
        while (start < text.Length && (char.IsDigit(text[start]) || char.IsWhiteSpace(text[start])
            || char.GetUnicodeCategory(text[start]) == UnicodeCategory.OtherNumber || text[start] is '/' or '.' or '-' or '–'))
        {
            start++;
        }

        var after = text[start..];
        if (string.IsNullOrWhiteSpace(unitText))
        {
            return !Bracketed(after);
        }

        return after.StartsWith(unitText, StringComparison.OrdinalIgnoreCase) && !Bracketed(after[unitText.Length..]);
    }

    /// <summary>Whether the words after a measure begin with a size in brackets: "(14 oz) can", "(400 g) tomatoes".</summary>
    private static bool Bracketed(string? words) => words is not null && words.TrimStart().StartsWith('(');

    /// <summary>"1 1/2 cups", "2–3", "3": the figure Recipes wrote and the author's own word for the unit.</summary>
    private static string AmountWords(RecipeQuantityServiceModel quantity, string? unitText) =>
        string.IsNullOrWhiteSpace(unitText) ? quantity.Display : $"{quantity.Display} {unitText}";

    private static RecipeShoppingQuantityV1? Quantity(RecipeQuantityServiceModel? quantity) => quantity switch
    {
        { Kind: QuantityKinds.Amount, Value: { } value } =>
            new(QuantityKinds.Amount, value.Numerator, value.Denominator, null, null),
        { Kind: QuantityKinds.Range, Low: { } low, High: { } high } =>
            new(QuantityKinds.Range, low.Numerator, low.Denominator, high.Numerator, high.Denominator),
        _ => null,
    };
}
