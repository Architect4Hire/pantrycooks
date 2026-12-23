using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.Household.Domain.Managers.Stores;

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

/// <summary>
/// Something a cook typed onto the list (SL-07, RP.5.6) — "paper towels", "2 packs of dish soap" — kept as they wrote it.
/// <c>IngredientKey</c> is Catalog's ingredient the cook <b>chose</b> for those words, and only then is the line an
/// ingredient: it is never worked out from the words.
/// </summary>
public sealed record AddItemToListViewModel(string? Text, string? IngredientKey);

/// <summary>Ticks a line off, or puts it back.</summary>
public sealed record CheckShoppingLineViewModel(bool Checked);

/// <summary>A new list, or a list's new name (RP.5.5): "Weekly shop", "Costco", "Party".</summary>
public sealed record ShoppingListNameViewModel(string? Name);

/// <summary>A name somebody typed, as it is kept: trimmed, each run of space one space; null when empty or too long.</summary>
internal static class GivenName
{
    public static string? Tidy(string? name, int most)
    {
        var tidy = string.Join(' ', (name ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return tidy.Length > 0 && tidy.Length <= most ? tidy : null;
    }
}

/// <summary>
/// Ticks off, or puts back, every line of one thing on the list as it read (RP.5.3): the lines an entry was made of, named
/// by the entry's own <c>from</c>. A line added since was not part of what the cook saw, and is left as it is.
/// </summary>
/// <param name="LineIds">The lines, at most as many as a list holds.</param>
/// <param name="Checked">True to tick them off.</param>
public sealed record CheckShoppingLinesViewModel(IReadOnlyList<Guid>? LineIds, bool Checked);

/// <summary>Takes every line of one thing on the list off it (RP.5.3). A line already gone is gone.</summary>
public sealed record RemoveShoppingLinesViewModel(IReadOnlyList<Guid>? LineIds);

/// <param name="Id">Names the list in a request.</param>
/// <param name="ToBuy">Things not ticked off, as the list reads: an entry made of several lines is one (RP.5.3).</param>
/// <param name="Ticked">Things ticked off, counted the same way.</param>
public sealed record ShoppingListSummaryServiceModel(Guid Id, string Name, int ToBuy, int Ticked);

public sealed record ShoppingListsServiceModel(IReadOnlyList<ShoppingListSummaryServiceModel> Lists);

/// <summary>Where a line came from.</summary>
/// <param name="Slug">The recipe's slug when the line was added; an old one still leads there.</param>
public sealed record ShoppingLineRecipeServiceModel(Guid RecipeId, string Title, string Slug);

/// <param name="Label">What to buy: "milk", or the whole line when its amount is in its words.</param>
/// <param name="Amount">"480 ml", or null.</param>
/// <param name="Checked">Whether it is ticked off.</param>
/// <param name="Recipe">The recipe it came from, or null.</param>
/// <param name="AddedBy">
/// Who put it on the list, by the name they chose in this household (PC-410, RP.5.7); null where they have left the
/// household or their account is gone. Never an account id, which no answer carries.
/// </param>
public sealed record ShoppingListLineServiceModel(
    Guid Id, string Label, string? Amount, bool Checked, ShoppingLineRecipeServiceModel? Recipe, string? AddedBy = null);

/// <summary>
/// One thing to buy (SL-02, RP.5.3): an ingredient, under one name, with every amount of it the list holds — added up
/// where the units allow, and side by side where they do not. Worked out on every read and stored nowhere.
/// </summary>
/// <param name="Key">Names the item in this read, so a page can keep its place; not an id to send back.</param>
/// <param name="Name">"Milk": the ingredient's name, or a line's own words when it names none.</param>
/// <param name="Entries">What is ticked off: one, or more where amounts cannot be added up ("2 cups" and "200 g").</param>
/// <param name="Aisle">
/// The key of the aisle it is in, one of the list's <c>aisles</c> (RP.5.4): its ingredient's, or "other" for anything the
/// catalogue cannot place, which is never hidden.
/// </param>
public sealed record ShoppingListItemServiceModel(
    string Key, string Name, IReadOnlyList<ShoppingListEntryServiceModel> Entries, string Aisle = "other");

/// <summary>One amount of an item, ticked off as one.</summary>
/// <param name="Key">Names the entry in this read.</param>
/// <param name="Words">The whole line, when its amount is in its words ("Salt, to taste"); otherwise null.</param>
/// <param name="Amount">"3 cups", "720 ml", "5 cloves": the total, or the one line's own amount; null when there is none.</param>
/// <param name="About">The total was rounded more than 10% from the exact sum (the kitchen table's "about").</param>
/// <param name="Checked">Whether it is ticked off.</param>
/// <param name="From">The lines it was made of, each with its own amount as it was added and the recipe it came from.</param>
public sealed record ShoppingListEntryServiceModel(
    string Key, string? Words, string? Amount, bool About, bool Checked, IReadOnlyList<ShoppingListEntrySourceServiceModel> From);

/// <summary>One line an entry was made of: what to send back to tick it off or take it off.</summary>
/// <param name="Amount">Its own amount, as the recipe page said it when it was added; null when it had none.</param>
/// <param name="AddedBy">Who put it on the list, as this household knows them (PC-410, RP.5.7); null where nobody is left to name.</param>
public sealed record ShoppingListEntrySourceServiceModel(
    Guid LineId, string? Amount, ShoppingLineRecipeServiceModel? Recipe, string? AddedBy = null);

/// <summary>A recipe that has lines on the list, and how many.</summary>
public sealed record ShoppingListRecipeServiceModel(Guid RecipeId, string Title, string Slug, int Lines);

/// <param name="ToBuy">Things not ticked off, as the list reads (<paramref name="Items"/>' entries, RP.5.3).</param>
/// <param name="Ticked">Things ticked off, counted the same way.</param>
/// <param name="Lines">Every line as it was added, oldest first.</param>
/// <param name="Recipes">The recipes the lines came from, so a recipe's page can say it is already on the list.</param>
/// <param name="MaxLines">How many lines the list holds.</param>
/// <param name="Items">
/// The list as a cook reads it, the same ingredient from several recipes as one thing (RP.5.3), in the order of
/// <paramref name="Aisles"/> and, inside an aisle, in the order they were added (RP.5.4).
/// </param>
/// <param name="Store">The store it is being shopped at, whose aisle order it is read in; null for Catalog's own.</param>
/// <param name="Aisles">The aisles that have something on the list, in the order they are walked.</param>
public sealed record ShoppingListServiceModel(
    Guid Id,
    string Name,
    int ToBuy,
    int Ticked,
    int MaxLines,
    IReadOnlyList<ShoppingListLineServiceModel> Lines,
    IReadOnlyList<ShoppingListRecipeServiceModel> Recipes,
    IReadOnlyList<ShoppingListItemServiceModel> Items,
    ShoppingListStoreServiceModel? Store,
    IReadOnlyList<AisleServiceModel> Aisles);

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
    bool Optional,
    bool PlainCount,
    string? CountWord);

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

    /// <summary>Another of the household's lists has that name already. A different name succeeds; the same never will.</summary>
    [RetryAdvice(ProblemRetry.None)]
    public const string NameTaken = "household.shopping_list.name_taken.conflict";

    /// <summary>The household keeps as many lists as it may.</summary>
    public const string ListsFull = "household.shopping_list.lists_full.unprocessable";

    /// <summary>The household's only list, which stays so a recipe always has somewhere to go (RP.5.5).</summary>
    public const string Last = "household.shopping_list.last.unprocessable";

    /// <summary>
    /// The ingredient the cook chose is not one the list can name — Household's copy of Catalog does not hold it yet, or
    /// it was retired. The words alone can still be added.
    /// </summary>
    public const string IngredientUnknown = "household.shopping_list.ingredient_unknown.unprocessable";

    /// <summary>Recipes did not answer. Nothing was written; the same request may succeed.</summary>
    public const string RecipesUnavailable = "household.recipes.unavailable";
}
