using PantryCooks.BuildingBlocks.Analytics;
using PantryCooks.BuildingBlocks.Idempotency;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Household.Domain.Business;
using PantryCooks.Household.Domain.Managers.ShoppingLists;
using PantryCooks.Household.Domain.Managers.Stores;
using PantryCooks.Household.Domain.Managers.Tenancy;

namespace PantryCooks.Household.Domain.Facade;

/// <summary>
/// The household's shopping lists (SL-01, RP.5.2), inside the household the request entered. Anybody in it may read,
/// add, tick off and take off.
/// </summary>
public interface IShoppingListFacade
{
    /// <summary>The household's lists, made the first time anybody asks.</summary>
    Task<OperationResult<ShoppingListsServiceModel>> ListsAsync(CancellationToken cancellationToken);

    Task<OperationResult<ShoppingListServiceModel>> GetAsync(Guid listId, CancellationToken cancellationToken);

    /// <summary>
    /// The chosen lines of a recipe, as the cook's page showed them. With an <c>Idempotency-Key</c>, a second press or a
    /// retry adds nothing more and answers the first.
    /// </summary>
    Task<IdempotentOutcome<AddedToListServiceModel>> AddRecipeAsync(
        Guid listId, AddRecipeToListViewModel input, string? idempotencyKey, CancellationToken cancellationToken);

    /// <summary>
    /// Something a cook typed, as they wrote it, and an ingredient only when they chose one (RP.5.6). With an
    /// <c>Idempotency-Key</c>, a second press or a retry adds nothing more and answers the first.
    /// </summary>
    Task<IdempotentOutcome<AddedToListServiceModel>> AddItemAsync(
        Guid listId, AddItemToListViewModel input, string? idempotencyKey, CancellationToken cancellationToken);

    Task<OperationResult<ShoppingListLineServiceModel>> CheckAsync(
        Guid listId, Guid lineId, CheckShoppingLineViewModel input, CancellationToken cancellationToken);

    Task<OperationResult> RemoveAsync(Guid listId, Guid lineId, CancellationToken cancellationToken);

    /// <summary>Ticks off, or puts back, the lines one thing on the list was made of (RP.5.3); answers the list as it now reads.</summary>
    Task<OperationResult<ShoppingListServiceModel>> CheckLinesAsync(
        Guid listId, CheckShoppingLinesViewModel input, CancellationToken cancellationToken);

    /// <summary>Takes the lines one thing on the list was made of off it (RP.5.3); answers the list as it now reads.</summary>
    Task<OperationResult<ShoppingListServiceModel>> RemoveLinesAsync(
        Guid listId, RemoveShoppingLinesViewModel input, CancellationToken cancellationToken);

    /// <summary>The store the list is being shopped at, whose aisle order it is read in, or none (RP.5.4).</summary>
    Task<OperationResult<ShoppingListServiceModel>> ChooseStoreAsync(
        Guid listId, ChooseStoreViewModel input, CancellationToken cancellationToken);

    /// <summary>A new, empty list, by a name no other list in the household has (RP.5.5).</summary>
    Task<OperationResult<ShoppingListSummaryServiceModel>> CreateListAsync(ShoppingListNameViewModel input, CancellationToken cancellationToken);

    Task<OperationResult<ShoppingListSummaryServiceModel>> RenameListAsync(
        Guid listId, ShoppingListNameViewModel input, CancellationToken cancellationToken);

    /// <summary>The list and everything on it; refused for the household's only list, which always stays.</summary>
    Task<OperationResult> DeleteListAsync(Guid listId, CancellationToken cancellationToken);
}

internal sealed class ShoppingListFacade(
    IShoppingListBusiness lists,
    IIdempotentCommandExecutor idempotent,
    IHouseholdContext household,
    IAnalyticsLog analytics) : IShoppingListFacade
{
    /// <summary>The operation name an idempotency key is kept under.</summary>
    internal const string AddRecipeOperation = "household.shopping_list.add_recipe";

    internal const string AddItemOperation = "household.shopping_list.add_item";

    public Task<OperationResult<ShoppingListsServiceModel>> ListsAsync(CancellationToken cancellationToken) =>
        lists.ListsAsync(cancellationToken);

    public Task<OperationResult<ShoppingListServiceModel>> GetAsync(Guid listId, CancellationToken cancellationToken) =>
        lists.GetAsync(listId, cancellationToken);

    public async Task<IdempotentOutcome<AddedToListServiceModel>> AddRecipeAsync(
        Guid listId, AddRecipeToListViewModel input, string? idempotencyKey, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);

        // The household was entered, and so the caller authorised, before this runs; a replay is answered only to
        // somebody still in the household.
        var scope = household.Current!;
        var outcome = await idempotent.ExecuteAsync(
            new IdempotentCommand(
                scope.AccountId.ToString(),
                scope.HouseholdId,
                AddRecipeOperation,
                idempotencyKey,
                new { listId, input.RecipeId, input.Servings, input.Units, LineIds = (input.LineIds ?? []).Order().ToList() },
                KeyRequired: false),
            ct => lists.AddRecipeAsync(listId, input, ct),
            cancellationToken).ConfigureAwait(false);

        // One add is one funnel event, and a replay is not another (NF-11).
        if (outcome is { Replayed: false, Result.Succeeded: true })
        {
            analytics.Record(AnalyticsEventNames.ListLinesAdded, fields => fields
                .Id("recipeId", input.RecipeId!.Value)
                .Count("lineCount", outcome.Result.Value.Added)
                .Choice("origin", "recipe"));
        }

        return outcome;
    }

    public async Task<IdempotentOutcome<AddedToListServiceModel>> AddItemAsync(
        Guid listId, AddItemToListViewModel input, string? idempotencyKey, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var scope = household.Current!;
        var outcome = await idempotent.ExecuteAsync(
            new IdempotentCommand(
                scope.AccountId.ToString(),
                scope.HouseholdId,
                AddItemOperation,
                idempotencyKey,
                // The words as they are kept, so the same words spaced differently are the same press.
                new { listId, Text = GivenName.Tidy(input.Text, ShoppingListLimits.Typed) ?? input.Text, input.IngredientKey },
                KeyRequired: false),
            ct => lists.AddItemAsync(listId, input, ct),
            cancellationToken).ConfigureAwait(false);

        // What was typed is never recorded (.claude/rules/analytics.md): one line, typed.
        if (outcome is { Replayed: false, Result.Succeeded: true })
        {
            analytics.Record(AnalyticsEventNames.ListLinesAdded, fields => fields
                .Count("lineCount", outcome.Result.Value.Added)
                .Choice("origin", "manual"));
        }

        return outcome;
    }

    public Task<OperationResult<ShoppingListLineServiceModel>> CheckAsync(
        Guid listId, Guid lineId, CheckShoppingLineViewModel input, CancellationToken cancellationToken) =>
        lists.CheckAsync(listId, lineId, input, cancellationToken);

    public Task<OperationResult> RemoveAsync(Guid listId, Guid lineId, CancellationToken cancellationToken) =>
        lists.RemoveAsync(listId, lineId, cancellationToken);

    public Task<OperationResult<ShoppingListServiceModel>> CheckLinesAsync(
        Guid listId, CheckShoppingLinesViewModel input, CancellationToken cancellationToken) =>
        lists.CheckLinesAsync(listId, input, cancellationToken);

    public Task<OperationResult<ShoppingListServiceModel>> RemoveLinesAsync(
        Guid listId, RemoveShoppingLinesViewModel input, CancellationToken cancellationToken) =>
        lists.RemoveLinesAsync(listId, input, cancellationToken);

    public Task<OperationResult<ShoppingListServiceModel>> ChooseStoreAsync(
        Guid listId, ChooseStoreViewModel input, CancellationToken cancellationToken) =>
        lists.ChooseStoreAsync(listId, input, cancellationToken);

    public Task<OperationResult<ShoppingListSummaryServiceModel>> CreateListAsync(
        ShoppingListNameViewModel input, CancellationToken cancellationToken) => lists.CreateListAsync(input, cancellationToken);

    public Task<OperationResult<ShoppingListSummaryServiceModel>> RenameListAsync(
        Guid listId, ShoppingListNameViewModel input, CancellationToken cancellationToken) =>
        lists.RenameListAsync(listId, input, cancellationToken);

    public Task<OperationResult> DeleteListAsync(Guid listId, CancellationToken cancellationToken) =>
        lists.DeleteListAsync(listId, cancellationToken);
}
