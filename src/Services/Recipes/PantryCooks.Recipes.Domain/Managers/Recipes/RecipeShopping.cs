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
        if (scaled is { State: ScaledLineStates.Scaled, Amount: { } amount })
        {
            return new RecipeShoppingLineV1(
                line.Id,
                string.IsNullOrEmpty(scaled.Rest) ? amount : $"{amount} {scaled.Rest}",
                amount,
                Quantity(scaled.Quantity),
                scaled.Unit,
                structure?.Ingredient?.Key,
                structure?.Ingredient?.Name,
                structure?.Item,
                structure?.Optional ?? false);
        }

        // As written: the author's measure, when Recipes is sure of it. Left alone on a read that changed the others, it
        // is the text that says it.
        var written = scaled is null or { State: ScaledLineStates.AsWritten }
            && structure?.Quantity is { Kind: not QuantityKinds.ToTaste } quantity
            ? quantity
            : null;

        return new RecipeShoppingLineV1(
            line.Id,
            line.Text,
            written is null ? null : AmountWords(written, structure!.UnitText),
            Quantity(written),
            written is null ? null : structure!.Unit,
            structure?.Ingredient?.Key,
            structure?.Ingredient?.Name,
            structure?.Item,
            structure?.Optional ?? false);
    }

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
