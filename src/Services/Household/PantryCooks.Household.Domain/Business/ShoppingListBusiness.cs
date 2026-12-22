using Microsoft.Extensions.Logging;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.BuildingBlocks.Time;
using PantryCooks.Household.Domain.Data;
using PantryCooks.Household.Domain.Gateways.Recipes;
using PantryCooks.Household.Domain.Managers.ShoppingLists;
using PantryCooks.Household.Domain.Managers.Tenancy;

namespace PantryCooks.Household.Domain.Business;

/// <summary>
/// A household's shopping list (SL-01, RP.5.2): what goes on it from a recipe, and ticking off and taking off what is
/// there. Everybody in the household may do all of it, because a shared list is what a household is for.
/// </summary>
internal interface IShoppingListBusiness
{
    Task<OperationResult<ShoppingListsServiceModel>> ListsAsync(CancellationToken cancellationToken);

    Task<OperationResult<ShoppingListServiceModel>> GetAsync(Guid listId, CancellationToken cancellationToken);

    Task<OperationResult<AddedToListServiceModel>> AddRecipeAsync(
        Guid listId, AddRecipeToListViewModel input, CancellationToken cancellationToken);

    Task<OperationResult<ShoppingListLineServiceModel>> CheckAsync(
        Guid listId, Guid lineId, CheckShoppingLineViewModel input, CancellationToken cancellationToken);

    Task<OperationResult> RemoveAsync(Guid listId, Guid lineId, CancellationToken cancellationToken);
}

internal sealed class ShoppingListBusiness(
    IShoppingListDataLayer lists,
    IRecipeShoppingGateway recipes,
    HouseholdContext household,
    IClock clock,
    ILogger<ShoppingListBusiness> logger) : IShoppingListBusiness
{
    public async Task<OperationResult<ShoppingListsServiceModel>> ListsAsync(CancellationToken cancellationToken) =>
        new ShoppingListsServiceModel(
            await lists.EnsureListsAsync(household.Require().HouseholdId, clock.UtcNow, cancellationToken).ConfigureAwait(false));

    public async Task<OperationResult<ShoppingListServiceModel>> GetAsync(Guid listId, CancellationToken cancellationToken) =>
        await lists.FindAsync(listId, cancellationToken).ConfigureAwait(false) is { } list
            ? Read(list, await lists.LinesAsync(listId, cancellationToken).ConfigureAwait(false))
            : ListNotFound();

    public async Task<OperationResult<AddedToListServiceModel>> AddRecipeAsync(
        Guid listId, AddRecipeToListViewModel input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var scope = household.Require();

        var chosen = (input.LineIds ?? []).Distinct().ToList();
        var problems = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (input.RecipeId is not { } recipeId || recipeId == Guid.Empty)
        {
            problems["recipeId"] = ["Say which recipe."];
        }

        if (chosen.Count == 0)
        {
            problems["lineIds"] = ["Choose at least one ingredient."];
        }
        else if (chosen.Count > ShoppingListLimits.MaxLinesFromOneRecipe)
        {
            problems["lineIds"] = [$"Choose at most {ShoppingListLimits.MaxLinesFromOneRecipe} ingredients."];
        }

        if (problems.Count > 0)
        {
            return new OperationError(ShoppingListErrorCodes.Invalid, "Check what was sent.", problems);
        }

        if (await lists.FindAsync(listId, cancellationToken).ConfigureAwait(false) is null)
        {
            return ListNotFound();
        }

        var read = await recipes.ReadAsync(input.RecipeId!.Value, input.Servings, input.Units, cancellationToken).ConfigureAwait(false);
        switch (read.Status)
        {
            case RecipeReadStatus.NotFound:
                return OperationError.Of(ShoppingListErrorCodes.RecipeNotFound, "That recipe is not on PantryCooks any more.");
            case RecipeReadStatus.Refused:
                // Recipes does not say which of the two it refused, so neither field is blamed for the other.
                return OperationError.Of(
                    ShoppingListErrorCodes.Invalid,
                    "That serving count or measuring system can't be used. Choose one the recipe page offers.");
            case RecipeReadStatus.Unavailable:
                return OperationError.Of(
                    ShoppingListErrorCodes.RecipesUnavailable,
                    "We couldn't read the recipe just now. Nothing was added; try again in a moment.");
        }

        var recipe = read.Recipe!;
        var byId = recipe.Lines.ToDictionary(line => line.LineId);
        if (chosen.Any(id => !byId.ContainsKey(id)))
        {
            return OperationError.Of(
                ShoppingListErrorCodes.RecipeChanged,
                "This recipe has changed since you opened it. Open it again, and add what it says now.");
        }

        // In the recipe's own order, whatever order they were ticked in, a tick apart so the list keeps that order.
        var now = clock.UtcNow;
        var keep = chosen.ToHashSet();
        var added = recipe.Lines
            .Where(line => keep.Contains(line.LineId))
            .Select((line, index) => ToLine(line, recipe, listId, scope, now.AddTicks(index)))
            .ToList();

        switch (await lists.AddAsync(listId, added, cancellationToken).ConfigureAwait(false))
        {
            case AddLinesOutcome.ListNotFound:
                return ListNotFound();
            case AddLinesOutcome.Full:
                return OperationError.Of(
                    ShoppingListErrorCodes.Full,
                    $"That is more than the list holds ({ShoppingListLimits.MaxLines} things). Tick off or remove some first.");
        }

        logger.LogInformation("Added {Count} lines from recipe {RecipeId} to list {ListId}.", added.Count, recipe.RecipeId, listId);
        var after = await GetAsync(listId, cancellationToken).ConfigureAwait(false);
        return after.Succeeded ? new AddedToListServiceModel(added.Count, after.Value) : after.Error;
    }

    public async Task<OperationResult<ShoppingListLineServiceModel>> CheckAsync(
        Guid listId, Guid lineId, CheckShoppingLineViewModel input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (!await lists.CheckAsync(listId, lineId, input.Checked, household.Require().AccountId, clock.UtcNow, cancellationToken)
            .ConfigureAwait(false))
        {
            return LineNotFound();
        }

        var line = (await lists.LinesAsync(listId, cancellationToken).ConfigureAwait(false)).SingleOrDefault(row => row.Id == lineId);
        return line is null ? LineNotFound() : ToServiceModel(line);
    }

    public async Task<OperationResult> RemoveAsync(Guid listId, Guid lineId, CancellationToken cancellationToken) =>
        await lists.RemoveAsync(listId, lineId, cancellationToken).ConfigureAwait(false)
            ? OperationResult.Success
            : LineNotFound();

    /// <summary>
    /// What the list keeps of one recipe line (PC-415). A name with an amount when Recipes gave both — "960 ml · Milk",
    /// leaving "warmed" and the like to the recipe, since a shop sells milk; otherwise the whole line, because its amount
    /// is in its words and a name alone would lose it.
    /// </summary>
    private static ShoppingListLine ToLine(
        RecipeLineForList line, RecipeForList recipe, Guid listId, HouseholdScope scope, DateTimeOffset at)
    {
        var name = line.IngredientName ?? line.Item;
        var named = line.Amount is not null && !string.IsNullOrWhiteSpace(name);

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
            RecipeId = recipe.RecipeId,
            RecipeLineId = line.LineId,
            RecipeTitle = Cut(recipe.Title, 200),
            RecipeSlug = Cut(recipe.Slug, 200),
            AddedAt = at,
            AddedByAccountId = scope.AccountId,
        };
    }

    private static string Cut(string words, int most) => words.Length <= most ? words : words[..most];

    private static ShoppingListServiceModel Read(ShoppingList list, IReadOnlyList<ShoppingListLine> lines) => new(
        list.Id,
        list.Name,
        lines.Count(line => line.CheckedAt is null),
        lines.Count(line => line.CheckedAt is not null),
        ShoppingListLimits.MaxLines,
        [.. lines.Select(ToServiceModel)],
        [.. lines
            .Where(line => line.RecipeId is not null)
            .GroupBy(line => line.RecipeId!.Value)
            .Select(group => new ShoppingListRecipeServiceModel(
                group.Key, group.Last().RecipeTitle ?? string.Empty, group.Last().RecipeSlug ?? string.Empty, group.Count()))]);

    private static ShoppingListLineServiceModel ToServiceModel(ShoppingListLine line) => new(
        line.Id,
        line.Label,
        line.Amount,
        line.CheckedAt is not null,
        line.RecipeId is { } recipeId
            ? new ShoppingLineRecipeServiceModel(recipeId, line.RecipeTitle ?? string.Empty, line.RecipeSlug ?? string.Empty)
            : null);

    private static OperationError ListNotFound() =>
        OperationError.Of(ShoppingListErrorCodes.ListNotFound, "There is no such list in this household.");

    private static OperationError LineNotFound() =>
        OperationError.Of(ShoppingListErrorCodes.LineNotFound, "That is not on the list any more.");
}
