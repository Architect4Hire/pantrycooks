using System.Globalization;

namespace PantryCooks.Recipes.Contracts;

/// <summary>
/// A published recipe's ingredient lines as a shopping list takes them (SL-01, RP.5.2): at the serving count and in the
/// measuring system the cook's page showed, worked out by Recipes and by nothing else, so the list and the page agree.
/// Read by Household's one hop when a cook adds the recipe to a list.
/// </summary>
/// <param name="RecipeId">The recipe.</param>
/// <param name="Slug">Its current slug, for a link back to it.</param>
/// <param name="Title">Its title.</param>
/// <param name="Servings">The serving count the lines are for, or null when the recipe says none.</param>
/// <param name="Lines">Every ingredient line, in the recipe's order.</param>
public sealed record RecipeShoppingV1(
    Guid RecipeId, string Slug, string Title, int? Servings, IReadOnlyList<RecipeShoppingLineV1> Lines);

/// <summary>One ingredient line, as the cook's page showed it.</summary>
/// <param name="LineId">The recipe's line, stable for its life.</param>
/// <param name="Shown">
/// The whole line as the page showed it: the scaled amount and the rest of the author's words, or the author's text.
/// </param>
/// <param name="Amount">
/// The measure as a cook reads it — "480 ml", "3", "1 1/2 cups" — when Recipes is sure of it; null when there is none,
/// or when the line's amount was left as written (a pinch, two measures, a line waiting for a person), in which case
/// <paramref name="Shown"/> is the only thing that says it.
/// </param>
/// <param name="Quantity">The amount in structure, beside <paramref name="Amount"/>.</param>
/// <param name="Unit">Catalog's unit key the amount is in, or null for a count of things.</param>
/// <param name="IngredientKey">Catalog's ingredient the line names, when Recipes is sure of it; null otherwise.</param>
/// <param name="IngredientName">That ingredient's name.</param>
/// <param name="Item">The thing as the line names it, when no ingredient is known: "sourdough starter".</param>
/// <param name="Optional">Whether the author marked the line optional.</param>
/// <param name="PlainCount">
/// Whether <paramref name="Amount"/> is nothing but a count — "3", or "2 cloves" — so that two lines counting the same
/// thing in the same word may be added up (SL-02, RP.5.3). False for a measured unit, and for a count said with anything
/// more ("1 (14 oz) can"), which is kept apart rather than guessed at. Added in RP.5.3; absent, it is false.
/// </param>
/// <param name="CountWord">
/// The word a plain count counts in, singular and in lower case — "clove", "can" — or null when the figure counts the
/// thing itself ("3" eggs).
/// </param>
public sealed record RecipeShoppingLineV1(
    Guid LineId,
    string Shown,
    string? Amount,
    RecipeShoppingQuantityV1? Quantity,
    string? Unit,
    string? IngredientKey,
    string? IngredientName,
    string? Item,
    bool Optional,
    bool PlainCount = false,
    string? CountWord = null);

/// <summary>An exact amount: <c>amount</c> with a value, or <c>range</c> with a low and a high, each in lowest terms.</summary>
public sealed record RecipeShoppingQuantityV1(
    string Kind, long Numerator, long Denominator, long? HighNumerator, long? HighDenominator);

/// <summary>The shopping read's route and its client.</summary>
public static class RecipeShoppingRoutes
{
    /// <summary><c>GET</c>, with optional <c>servings</c> and <c>units</c>: a <see cref="RecipeShoppingV1"/> or a 404.</summary>
    public const string Shopping = "internal/v1/recipes/shopping";

    public static string For(Guid recipeId, int? servings, string? units)
    {
        var query = new List<string>();
        if (servings is { } count)
        {
            query.Add($"servings={count.ToString(CultureInfo.InvariantCulture)}");
        }

        if (units is not null)
        {
            query.Add($"units={Uri.EscapeDataString(units)}");
        }

        return $"{Shopping}/{recipeId:D}{(query.Count == 0 ? string.Empty : "?" + string.Join('&', query))}";
    }
}
