using PantryCooks.Household.Domain.Managers.Tenancy;

namespace PantryCooks.Household.Domain.Managers.ShoppingLists;

/// <summary>
/// What a shopping list keeps of one recipe line (SL-01, RP.5.2, PC-415). One answer to that question, wherever the
/// lines come from: a cook adding a recipe from its own page, and the week's plan built into a list (MP-02, RP.5.10).
/// Two copies of it would be two answers, and the second would be the one a cook shopped from.
/// </summary>
internal static class ShoppingListLines
{
    /// <summary>
    /// A name with an amount when Recipes gave both — "960 ml · Milk", leaving "warmed" and the like to the recipe,
    /// since a shop sells milk; otherwise the whole line, because its amount is in its words and a name alone would
    /// lose it.
    /// </summary>
    /// <param name="planSlotId">
    /// The planned meal this line was built from (MP-02, RP.5.10), or null when a cook added the recipe themselves. It
    /// is what tells a second build that this line is already on the list (PC-472).
    /// </param>
    public static ShoppingListLine From(
        RecipeLineForList line,
        RecipeForList recipe,
        Guid listId,
        HouseholdScope scope,
        DateTimeOffset at,
        Guid? planSlotId = null)
    {
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(recipe);
        ArgumentNullException.ThrowIfNull(scope);

        var name = line.IngredientName ?? line.Item;
        var named = line.Amount is not null && !string.IsNullOrWhiteSpace(name);
        var plain = named && line.PlainCount;

        return new ShoppingListLine
        {
            Id = Guid.CreateVersion7(at),
            HouseholdId = scope.HouseholdId,
            ListId = listId,
            Label = Cut(named ? name! : line.Shown, ShoppingListLimits.Label),
            Amount = named ? Cut(line.Amount!, ShoppingListLimits.Amount) : null,
            QuantityKind = named ? line.QuantityKind : null,
            Numerator = named ? line.Numerator : null,
            Denominator = named ? line.Denominator : null,
            HighNumerator = named ? line.HighNumerator : null,
            HighDenominator = named ? line.HighDenominator : null,
            Unit = named ? line.Unit : null,
            IngredientKey = line.IngredientKey,
            IngredientName = line.IngredientKey is null || string.IsNullOrWhiteSpace(name)
                ? null
                : Cut(name, ShoppingListLimits.IngredientName),
            PlainCount = plain && (line.CountWord is null || line.CountWord.Length <= ShoppingListLimits.CountWord),
            CountWord = plain && line.CountWord is { Length: <= ShoppingListLimits.CountWord } word ? word : null,
            RecipeId = recipe.RecipeId,
            RecipeLineId = line.LineId,
            RecipeTitle = Cut(recipe.Title, 200),
            RecipeSlug = Cut(recipe.Slug, 200),
            PlanSlotId = planSlotId,
            AddedAt = at,
            AddedByAccountId = scope.AccountId,
        };
    }

    public static string Cut(string words, int most) => words.Length <= most ? words : words[..most];
}
