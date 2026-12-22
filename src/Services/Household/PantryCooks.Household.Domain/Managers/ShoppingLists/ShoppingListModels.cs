using PantryCooks.BuildingBlocks.Problems;

namespace PantryCooks.Household.Domain.Managers.ShoppingLists;

/// <summary>
/// A recipe's lines onto a list (SL-01, RP.5.2): which recipe, at the serving count and in the system the cook's page
/// showed, and which of its lines. The lines themselves are read from Recipes and never taken from the request.
/// </summary>
/// <param name="RecipeId">The recipe.</param>
/// <param name="Servings">The serving count the page showed, or null for the recipe's own.</param>
/// <param name="Units"><c>us</c> or <c>metric</c>, as the page showed it, or null for as written.</param>
/// <param name="LineIds">The recipe's lines the cook kept ticked.</param>
public sealed record AddRecipeToListViewModel(Guid? RecipeId, int? Servings, string? Units, IReadOnlyList<Guid>? LineIds);

/// <summary>Ticks a line off, or puts it back.</summary>
public sealed record CheckShoppingLineViewModel(bool Checked);

/// <param name="Id">Names the list in a request.</param>
/// <param name="ToBuy">Lines not ticked off.</param>
/// <param name="Ticked">Lines ticked off.</param>
public sealed record ShoppingListSummaryServiceModel(Guid Id, string Name, int ToBuy, int Ticked);

public sealed record ShoppingListsServiceModel(IReadOnlyList<ShoppingListSummaryServiceModel> Lists);

/// <summary>Where a line came from.</summary>
/// <param name="Slug">The recipe's slug when the line was added; an old one still leads there.</param>
public sealed record ShoppingLineRecipeServiceModel(Guid RecipeId, string Title, string Slug);

/// <param name="Label">What to buy: "milk", or the whole line when its amount is in its words.</param>
/// <param name="Amount">"480 ml", or null.</param>
/// <param name="Checked">Whether it is ticked off.</param>
/// <param name="Recipe">The recipe it came from, or null.</param>
public sealed record ShoppingListLineServiceModel(
    Guid Id, string Label, string? Amount, bool Checked, ShoppingLineRecipeServiceModel? Recipe);

/// <summary>A recipe that has lines on the list, and how many.</summary>
public sealed record ShoppingListRecipeServiceModel(Guid RecipeId, string Title, string Slug, int Lines);

/// <param name="Lines">Oldest first, as they were added.</param>
/// <param name="Recipes">The recipes the lines came from, so a recipe's page can say it is already on the list.</param>
/// <param name="MaxLines">How many lines the list holds.</param>
public sealed record ShoppingListServiceModel(
    Guid Id,
    string Name,
    int ToBuy,
    int Ticked,
    int MaxLines,
    IReadOnlyList<ShoppingListLineServiceModel> Lines,
    IReadOnlyList<ShoppingListRecipeServiceModel> Recipes);

/// <param name="Added">How many lines this request put on the list.</param>
public sealed record AddedToListServiceModel(int Added, ShoppingListServiceModel List);

/// <summary>
/// A recipe as Household takes it from Recipes' shopping read: mapped in the gateway, so nothing beyond it names another
/// service's types (<c>.claude/rules/backend.md</c>, "Repository and Gateway").
/// </summary>
internal sealed record RecipeForList(Guid RecipeId, string Slug, string Title, IReadOnlyList<RecipeLineForList> Lines);

/// <summary>One line of it, as the cook's page showed it.</summary>
internal sealed record RecipeLineForList(
    Guid LineId,
    string Shown,
    string? Amount,
    string? QuantityKind,
    long? Numerator,
    long? Denominator,
    long? HighNumerator,
    long? HighDenominator,
    string? Unit,
    string? IngredientKey,
    string? IngredientName,
    string? Item,
    bool Optional);

public static class ShoppingListErrorCodes
{
    public const string ListNotFound = "household.shopping_list.not_found";

    public const string LineNotFound = "household.shopping_list.line.not_found";

    public const string Invalid = "household.shopping_list.invalid";

    /// <summary>A published recipe with that id is not there: never one, or not public any more.</summary>
    public const string RecipeNotFound = "household.recipe.not_found";

    /// <summary>The recipe changed since the page read it: a line the cook chose is not in it now.</summary>
    [RetryAdvice(ProblemRetry.Reread)]
    public const string RecipeChanged = "household.recipe.changed.conflict";

    public const string Full = "household.shopping_list.full.unprocessable";

    /// <summary>Recipes did not answer. Nothing was written; the same request may succeed.</summary>
    public const string RecipesUnavailable = "household.recipes.unavailable";
}
