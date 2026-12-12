using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Recipes.Domain.Business;
using PantryCooks.Recipes.Domain.Managers.RecipeBox;

namespace PantryCooks.Recipes.Domain.Facade;

/// <summary>
/// The recipe box (<c>/api/v1/me/recipe-box</c>, RP.1.19, BR-03): one account's saved recipes, the folders they are
/// shelved on, and the private note on each.
/// </summary>
/// <remarks>
/// <para>
/// Every operation acts for the account the gateway's user token names, read from the session and never from a
/// body, a query string or a header (<c>.claude/rules/tenancy.md</c>, "Resolution"). A service token is refused:
/// only a person reads or changes their own box, and no service acts on one for them.
/// </para>
/// <para>
/// Nothing here is public. The box is <c>IAccountOwned</c> data behind the context's query filter, so a
/// read for another account finds nothing even if a layer above asked for one.
/// </para>
/// </remarks>
public interface IRecipeBoxFacade
{
    /// <summary>
    /// The box, newest first, a page at a time. <paramref name="folder"/> is a folder's id or <c>unsorted</c>;
    /// null is the whole box.
    /// </summary>
    Task<OperationResult<RecipeBoxPageServiceModel>> ListAsync(
        string? folder, string? cursor, int? limit, CancellationToken cancellationToken);

    /// <summary>Every folder the account has, with its count, and how many saves are unsorted.</summary>
    Task<OperationResult<RecipeBoxFoldersServiceModel>> ListFoldersAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Which of <paramref name="recipes"/> — recipe ids separated by commas — the account has saved. What one page
    /// of cards asks once, so each card draws the state the server holds rather than guessing it.
    /// </summary>
    Task<OperationResult<RecipeBoxSaveStatesServiceModel>> StatesAsync(string? recipes, CancellationToken cancellationToken);

    /// <summary>
    /// Saves a recipe. Idempotent: saving one that is already saved keeps the save, its note and the day it was
    /// saved, and shelves it where the request asked. Only a published recipe can be saved.
    /// </summary>
    Task<OperationResult<RecipeBoxSaveResult>> SaveAsync(
        SaveRecipeToBoxViewModel input, CancellationToken cancellationToken);

    /// <summary>Moves a save onto a folder, or off the one it is on.</summary>
    Task<OperationResult<RecipeBoxEntryServiceModel>> MoveAsync(
        Guid recipeId, MoveRecipeBoxSaveViewModel input, CancellationToken cancellationToken);

    /// <summary>Takes a recipe out of the box, and its note with it.</summary>
    Task<OperationResult> UnsaveAsync(Guid recipeId, CancellationToken cancellationToken);

    /// <summary>The private note on a saved recipe.</summary>
    Task<OperationResult<RecipeBoxNoteServiceModel>> GetNoteAsync(Guid recipeId, CancellationToken cancellationToken);

    /// <summary>Writes it, from the version read; blank clears it and the save stays.</summary>
    Task<OperationResult<RecipeBoxNoteServiceModel>> WriteNoteAsync(
        Guid recipeId, WriteRecipeNoteViewModel input, CancellationToken cancellationToken);

    Task<OperationResult<RecipeBoxFolderServiceModel>> CreateFolderAsync(
        CreateRecipeBoxFolderViewModel input, CancellationToken cancellationToken);

    Task<OperationResult<RecipeBoxFolderServiceModel>> RenameFolderAsync(
        Guid folderId, RenameRecipeBoxFolderViewModel input, CancellationToken cancellationToken);

    /// <summary>Deletes a folder. Every save on it stays and becomes unsorted.</summary>
    Task<OperationResult> DeleteFolderAsync(Guid folderId, CancellationToken cancellationToken);
}

internal sealed class RecipeBoxFacade(IRecipeBoxBusiness box, ICurrentCaller caller) : IRecipeBoxFacade
{
    public async Task<OperationResult<RecipeBoxPageServiceModel>> ListAsync(
        string? folder, string? cursor, int? limit, CancellationToken cancellationToken) =>
        CallerAccount() is { } accountId
            ? await box.ListAsync(accountId, folder, cursor, limit, cancellationToken).ConfigureAwait(false)
            : NoAccount<RecipeBoxPageServiceModel>();

    public async Task<OperationResult<RecipeBoxFoldersServiceModel>> ListFoldersAsync(CancellationToken cancellationToken) =>
        CallerAccount() is { } accountId
            ? await box.ListFoldersAsync(accountId, cancellationToken).ConfigureAwait(false)
            : NoAccount<RecipeBoxFoldersServiceModel>();

    public async Task<OperationResult<RecipeBoxSaveStatesServiceModel>> StatesAsync(
        string? recipes, CancellationToken cancellationToken) =>
        CallerAccount() is { } accountId
            ? await box.StatesAsync(accountId, recipes, cancellationToken).ConfigureAwait(false)
            : NoAccount<RecipeBoxSaveStatesServiceModel>();

    public async Task<OperationResult<RecipeBoxSaveResult>> SaveAsync(
        SaveRecipeToBoxViewModel input, CancellationToken cancellationToken) =>
        CallerAccount() is { } accountId
            ? await box.SaveAsync(accountId, input, cancellationToken).ConfigureAwait(false)
            : NoAccount<RecipeBoxSaveResult>();

    public async Task<OperationResult<RecipeBoxEntryServiceModel>> MoveAsync(
        Guid recipeId, MoveRecipeBoxSaveViewModel input, CancellationToken cancellationToken) =>
        CallerAccount() is { } accountId
            ? await box.MoveAsync(accountId, recipeId, input, cancellationToken).ConfigureAwait(false)
            : NoAccount<RecipeBoxEntryServiceModel>();

    public async Task<OperationResult> UnsaveAsync(Guid recipeId, CancellationToken cancellationToken) =>
        CallerAccount() is { } accountId
            ? await box.UnsaveAsync(accountId, recipeId, cancellationToken).ConfigureAwait(false)
            : OperationResult.Failure(NoAccountError());

    public async Task<OperationResult<RecipeBoxNoteServiceModel>> GetNoteAsync(
        Guid recipeId, CancellationToken cancellationToken) =>
        CallerAccount() is { } accountId
            ? await box.GetNoteAsync(accountId, recipeId, cancellationToken).ConfigureAwait(false)
            : NoAccount<RecipeBoxNoteServiceModel>();

    public async Task<OperationResult<RecipeBoxNoteServiceModel>> WriteNoteAsync(
        Guid recipeId, WriteRecipeNoteViewModel input, CancellationToken cancellationToken) =>
        CallerAccount() is { } accountId
            ? await box.WriteNoteAsync(accountId, recipeId, input, cancellationToken).ConfigureAwait(false)
            : NoAccount<RecipeBoxNoteServiceModel>();

    public async Task<OperationResult<RecipeBoxFolderServiceModel>> CreateFolderAsync(
        CreateRecipeBoxFolderViewModel input, CancellationToken cancellationToken) =>
        CallerAccount() is { } accountId
            ? await box.CreateFolderAsync(accountId, input, cancellationToken).ConfigureAwait(false)
            : NoAccount<RecipeBoxFolderServiceModel>();

    public async Task<OperationResult<RecipeBoxFolderServiceModel>> RenameFolderAsync(
        Guid folderId, RenameRecipeBoxFolderViewModel input, CancellationToken cancellationToken) =>
        CallerAccount() is { } accountId
            ? await box.RenameFolderAsync(accountId, folderId, input, cancellationToken).ConfigureAwait(false)
            : NoAccount<RecipeBoxFolderServiceModel>();

    public async Task<OperationResult> DeleteFolderAsync(Guid folderId, CancellationToken cancellationToken) =>
        CallerAccount() is { } accountId
            ? await box.DeleteFolderAsync(accountId, folderId, cancellationToken).ConfigureAwait(false)
            : OperationResult.Failure(NoAccountError());

    /// <summary>
    /// Only a person acts on their own box: a user token, never a service acting for one, and never an id a request
    /// supplied.
    /// </summary>
    private Guid? CallerAccount() =>
        caller.IsUser && Guid.TryParse(caller.AccountId, out var accountId) ? accountId : null;

    private static OperationResult<T> NoAccount<T>() => OperationResult<T>.Failure(NoAccountError());

    /// <summary>
    /// No session, or a service token: the box answers as it does for a recipe that is not in it, because saying
    /// anything else would be saying something about someone else's box.
    /// </summary>
    private static OperationError NoAccountError() =>
        OperationError.Of(RecipeBoxErrorCodes.SaveNotFound, "That recipe is not in your recipe box.");
}
