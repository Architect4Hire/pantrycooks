using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.Recipes.Domain.Managers.Recipes;

namespace PantryCooks.Recipes.Domain.Managers.RecipeBox;

/// <summary>
/// Saving a recipe to the box (<c>POST /api/v1/me/recipe-box/saves</c>). The account is the session's and is never
/// a field here (<c>.claude/rules/tenancy.md</c>, "Resolution").
/// </summary>
/// <param name="RecipeId">The recipe to save. It must be one this caller could read: a published recipe.</param>
/// <param name="FolderId">A folder of this account's to shelve it in, or null to leave it unsorted.</param>
public sealed record SaveRecipeToBoxViewModel(Guid? RecipeId = null, Guid? FolderId = null);

/// <summary>Moving a save between folders (<c>PUT /api/v1/me/recipe-box/saves/{recipeId}</c>).</summary>
/// <param name="FolderId">The folder to shelve it in, or null to take it out of the one it is in.</param>
public sealed record MoveRecipeBoxSaveViewModel(Guid? FolderId = null);

/// <summary>
/// Writing the private note on a saved recipe (<c>PUT /api/v1/me/recipe-box/saves/{recipeId}/note</c>).
/// </summary>
/// <param name="Version">
/// The version the note was read at. A write made from an older one is refused with
/// <see cref="RecipeBoxErrorCodes.NoteStale"/> and nothing is written, so two tabs cannot quietly overwrite each
/// other.
/// </param>
/// <param name="Text">
/// The note, at most <see cref="RecipeBoxLimits.Note"/> characters. Blank clears it; the save stays.
/// </param>
public sealed record WriteRecipeNoteViewModel(int Version = 0, string? Text = null);

/// <summary>A new folder (<c>POST /api/v1/me/recipe-box/folders</c>).</summary>
/// <param name="Name">Its name, at most <see cref="RecipeBoxLimits.FolderName"/> characters. Required.</param>
public sealed record CreateRecipeBoxFolderViewModel(string? Name = null);

/// <summary>Renaming a folder (<c>PUT /api/v1/me/recipe-box/folders/{folderId}</c>).</summary>
/// <param name="Version">The version it was read at; an older one is refused and nothing is written.</param>
/// <param name="Name">The new name. Required.</param>
public sealed record RenameRecipeBoxFolderViewModel(int Version = 0, string? Name = null);

/// <summary>
/// One entry of an account's recipe box, as its page draws it (BR-03).
/// </summary>
/// <param name="RecipeId">The recipe. What every write about this entry names it by.</param>
/// <param name="Title">
/// The recipe's title. The live one while the recipe can be read; otherwise the title the save remembered, so an
/// entry is never a row its owner cannot name.
/// </param>
/// <param name="Available">
/// Whether the recipe can still be read. False for one that has been taken down, retired or deleted: the entry
/// stays, with no link and no picture, and the account's note with it.
/// </param>
/// <param name="Slug">The recipe's current slug, or null when it is not available.</param>
/// <param name="Picture">Its hero picture, or null — unavailable, or simply without one.</param>
/// <param name="TotalMinutes">Its total time, worked out by the server (PC-122), or null.</param>
/// <param name="Difficulty">One of <see cref="RecipeDifficulties"/>, or null.</param>
/// <param name="Tested">Whether the test kitchen has tested it.</param>
/// <param name="FolderId">The folder it is shelved in, or null when it is unsorted.</param>
/// <param name="FolderName">That folder's name, or null.</param>
/// <param name="Note">The account's own note, or null. Private to this account, always.</param>
/// <param name="SavedAt">When it was saved. The box's order, newest first.</param>
/// <param name="Version">The token the note's write names.</param>
public sealed record RecipeBoxEntryServiceModel(
    Guid RecipeId,
    string Title,
    bool Available,
    string? Slug,
    RecipePictureServiceModel? Picture,
    int? TotalMinutes,
    string? Difficulty,
    bool Tested,
    Guid? FolderId,
    string? FolderName,
    string? Note,
    DateTimeOffset SavedAt,
    int Version);

/// <summary>A page of the box, newest first; <see cref="NextCursor"/> is null on the last.</summary>
public sealed record RecipeBoxPageServiceModel(
    IReadOnlyList<RecipeBoxEntryServiceModel> Items, string? NextCursor);

/// <summary>One folder, with how many saves are on it.</summary>
/// <param name="Id">The folder.</param>
/// <param name="Name">Its name, as the account typed it.</param>
/// <param name="Count">How many of the account's saves are shelved on it.</param>
/// <param name="Version">The token a rename names.</param>
/// <param name="CreatedAt">When it was made.</param>
/// <param name="UpdatedAt">When it last changed.</param>
public sealed record RecipeBoxFolderServiceModel(
    Guid Id, string Name, int Count, int Version, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);

/// <summary>
/// The account's folders, in name order, with the counts a page shows beside them.
/// </summary>
/// <param name="Folders">Every folder it has.</param>
/// <param name="UnsortedCount">How many saves are on no folder.</param>
/// <param name="SavedCount">How many recipes are in the box in all.</param>
public sealed record RecipeBoxFoldersServiceModel(
    IReadOnlyList<RecipeBoxFolderServiceModel> Folders, int UnsortedCount, int SavedCount);

/// <summary>
/// What a page of cards asks about one recipe: whether this account has saved it, and where. Only saved recipes
/// are answered — a recipe absent from the answer is one the account has not saved.
/// </summary>
/// <param name="RecipeId">The recipe.</param>
/// <param name="FolderId">The folder it is on, or null.</param>
/// <param name="HasNote">Whether there is a note on it. The note itself is read on its own route.</param>
/// <param name="SavedAt">When it was saved.</param>
public sealed record RecipeBoxSaveStateServiceModel(
    Guid RecipeId, Guid? FolderId, bool HasNote, DateTimeOffset SavedAt);

/// <summary>Which of the recipes asked about this account has saved.</summary>
public sealed record RecipeBoxSaveStatesServiceModel(IReadOnlyList<RecipeBoxSaveStateServiceModel> Items);

/// <summary>The private note on one saved recipe.</summary>
/// <param name="RecipeId">The recipe it is about.</param>
/// <param name="Text">The note, or null when there is none.</param>
/// <param name="Version">The version the next write must name.</param>
/// <param name="UpdatedAt">When the save last changed.</param>
public sealed record RecipeBoxNoteServiceModel(
    Guid RecipeId, string? Text, int Version, DateTimeOffset UpdatedAt);

/// <summary>The recipe box's stable error codes (<c>.claude/rules/api-contract.md</c>, "Shapes").</summary>
public static class RecipeBoxErrorCodes
{
    /// <summary>A missing recipe id, a page size that is not one, a cursor that is not one, a note too long.</summary>
    public const string RecipeBoxInvalid = "recipes.recipe_box.invalid";

    /// <summary>
    /// This account has not saved that recipe — or there is no such recipe at all. The same answer either way, so
    /// the box is never a way to learn what exists.
    /// </summary>
    public const string SaveNotFound = "recipes.recipe_box_save.not_found";

    /// <summary>No such folder of this account's. Another account's folder answers the same.</summary>
    public const string FolderNotFound = "recipes.recipe_box_folder.not_found";

    /// <summary>A blank folder name, or one longer than the column that holds it.</summary>
    public const string FolderInvalid = "recipes.recipe_box_folder.invalid";

    /// <summary>
    /// This account already has a folder of that name, ignoring case. A state conflict no retry cures: choose
    /// another name, and the screen keeps what was typed.
    /// </summary>
    public const string FolderNameTaken = "recipes.recipe_box_folder.name_taken.conflict";

    /// <summary>
    /// The rename was made from a version that is no longer the latest. Nothing was written; read again.
    /// </summary>
    [RetryAdvice(ProblemRetry.Reread)]
    public const string FolderStale = "recipes.recipe_box_folder.stale.conflict";

    /// <summary>
    /// The note was written from a version that is no longer the latest — another tab wrote first. Nothing was
    /// written; read again, and the screen keeps what was typed.
    /// </summary>
    [RetryAdvice(ProblemRetry.Reread)]
    public const string NoteStale = "recipes.recipe_box_note.stale.conflict";

    /// <summary>The box already holds <see cref="RecipeBoxLimits.MaxSaves"/> recipes.</summary>
    public const string BoxFull = "recipes.recipe_box.full.unprocessable";

    /// <summary>The account already has <see cref="RecipeBoxLimits.MaxFolders"/> folders.</summary>
    public const string FoldersFull = "recipes.recipe_box.folders_full.unprocessable";
}
