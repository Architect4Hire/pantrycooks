using Microsoft.EntityFrameworkCore;
using PantryCooks.Recipes.Domain.Managers.RecipeBox;
using PantryCooks.Recipes.Domain.Managers.Recipes;

namespace PantryCooks.Recipes.Domain.Data;

/// <summary>One entry of the box as the repository reads it: the save's own row, and the recipe's if it still has one.</summary>
/// <param name="RecipeId">The recipe saved.</param>
/// <param name="FolderId">The folder it is shelved on, or null.</param>
/// <param name="FolderName">That folder's name, or null.</param>
/// <param name="RememberedTitle">The title the save recorded, read only when the recipe cannot be.</param>
/// <param name="Note">The account's own note, or null.</param>
/// <param name="SavedAt">When it was saved.</param>
/// <param name="UpdatedAt">When the save last changed — a move, a note.</param>
/// <param name="Version">The token the note's write names.</param>
/// <param name="Slug">The recipe's slug, or null when the recipe can no longer be read — which is what says so.</param>
/// <param name="Title">The recipe's title now, or null with the slug.</param>
/// <param name="HeroPictureAssetId">Its hero picture's asset, or null.</param>
/// <param name="PrepMinutes">Its prep time, or null.</param>
/// <param name="CookMinutes">Its cooking time, or null.</param>
/// <param name="RestMinutes">Its resting time, or null.</param>
/// <param name="Difficulty">Its difficulty, or null.</param>
/// <param name="Tested">Whether the test kitchen has tested it.</param>
internal sealed record RecipeBoxEntryRow(
    Guid RecipeId,
    Guid? FolderId,
    string? FolderName,
    string RememberedTitle,
    string? Note,
    DateTimeOffset SavedAt,
    DateTimeOffset UpdatedAt,
    int Version,
    string? Slug,
    string? Title,
    Guid? HeroPictureAssetId,
    int? PrepMinutes,
    int? CookMinutes,
    int? RestMinutes,
    string? Difficulty,
    bool Tested);

/// <summary>One folder as the repository reads it, with how many saves are on it.</summary>
internal sealed record RecipeBoxFolderRow(
    Guid Id, string Name, int Count, int Version, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);

/// <summary>How full the box is, in one read, so Business can refuse before it writes.</summary>
/// <param name="Saves">How many recipes are in it.</param>
/// <param name="Unsorted">How many of those are on no folder.</param>
/// <param name="Folders">How many folders it has.</param>
internal sealed record RecipeBoxSizeRow(int Saves, int Unsorted, int Folders);

/// <summary>
/// The recipe box's EF Core queries (RP.1.19, BR-03). Every read is the caller's own: the context's global query
/// filter on <c>IAccountOwned</c> answers nothing for another account or for no session at all, and each query
/// names the account as well, so a layer that passed the wrong one finds nothing rather than someone else's shelf.
/// </summary>
internal interface IRecipeBoxRepository
{
    /// <summary>
    /// One page of the box, newest first, after <paramref name="after"/>. <paramref name="folder"/> narrows it to
    /// one folder; <paramref name="unsortedOnly"/> to the saves on none. One more row than asked for, so whether
    /// there is another page is a fact about the data rather than a count query.
    /// </summary>
    Task<List<RecipeBoxEntryRow>> ListAsync(
        Guid accountId,
        Guid? folder,
        bool unsortedOnly,
        (DateTimeOffset SavedAt, Guid RecipeId)? after,
        int take,
        CancellationToken cancellationToken);

    /// <summary>One entry of the box, or null when this account has not saved that recipe.</summary>
    Task<RecipeBoxEntryRow?> FindEntryAsync(Guid accountId, Guid recipeId, CancellationToken cancellationToken);

    /// <summary>The save row itself, tracked, for a write. Null when there is none.</summary>
    Task<RecipeBoxSave?> FindSaveAsync(Guid accountId, Guid recipeId, CancellationToken cancellationToken);

    /// <summary>Which of <paramref name="recipeIds"/> this account has saved, and where.</summary>
    Task<List<RecipeBoxSaveStateServiceModel>> ListStatesAsync(
        Guid accountId, IReadOnlyCollection<Guid> recipeIds, CancellationToken cancellationToken);

    /// <summary>
    /// The title of the recipe <paramref name="recipeId"/> names, if it is one anyone may read — published, and
    /// from a public source. Null for a draft, a hidden or retired recipe, an account's private copy, and a recipe
    /// that does not exist: a box may hold only what its owner could read (PC-136).
    /// </summary>
    Task<string?> FindPublicTitleAsync(Guid recipeId, CancellationToken cancellationToken);

    /// <summary>The account's folders in name order, each with its count.</summary>
    Task<List<RecipeBoxFolderRow>> ListFoldersAsync(Guid accountId, CancellationToken cancellationToken);

    /// <summary>One folder of this account's, tracked, or null.</summary>
    Task<RecipeBoxFolder?> FindFolderAsync(Guid accountId, Guid folderId, CancellationToken cancellationToken);

    /// <summary>Whether this account has that folder. Another account's folder answers false.</summary>
    Task<bool> FolderExistsAsync(Guid accountId, Guid folderId, CancellationToken cancellationToken);

    /// <summary>Whether this account already has a folder of that folded name, ignoring one it may rename.</summary>
    Task<bool> IsFolderNameTakenAsync(
        Guid accountId, string normalizedName, Guid? exceptFolderId, CancellationToken cancellationToken);

    /// <summary>How full the box is.</summary>
    Task<RecipeBoxSizeRow> SizeAsync(Guid accountId, CancellationToken cancellationToken);

    /// <summary>Stages a new save. Not saved: the DataLayer owns the transaction.</summary>
    void Add(RecipeBoxSave save);

    /// <summary>Stages a new folder.</summary>
    void Add(RecipeBoxFolder folder);

    /// <summary>Stages a save's removal — and its note with it (RP.1.19).</summary>
    void Remove(RecipeBoxSave save);

    /// <summary>Stages a folder's removal. Its saves become unsorted; the database sets their folder to null.</summary>
    void Remove(RecipeBoxFolder folder);

    /// <summary>
    /// Stages the deletion of everything the recipe box holds for an account (PC-101's choreography). Not saved:
    /// the erasure saves it with Recipes' answer to Identity.
    /// </summary>
    /// <returns>How many saves and folders went.</returns>
    Task<int> StageAccountErasureAsync(Guid accountId, CancellationToken cancellationToken);
}

internal sealed class RecipeBoxRepository(RecipesDbContext context) : IRecipeBoxRepository
{
    private static readonly string[] PublishableSources = [.. RecipeSources.Publishable];

    public async Task<List<RecipeBoxEntryRow>> ListAsync(
        Guid accountId,
        Guid? folder,
        bool unsortedOnly,
        (DateTimeOffset SavedAt, Guid RecipeId)? after,
        int take,
        CancellationToken cancellationToken)
    {
        var saves = Own(accountId);

        if (folder is { } shelf)
        {
            saves = saves.Where(save => save.FolderId == shelf);
        }
        else if (unsortedOnly)
        {
            saves = saves.Where(save => save.FolderId == null);
        }

        // Newest first. A save's id is no clock — SQL Server orders a uniqueidentifier by its last bytes — so the
        // instant comes first and the recipe only breaks a tie between two saved in the same tick.
        if (after is { } cursor)
        {
            saves = saves.Where(save => save.SavedAt < cursor.SavedAt
                || (save.SavedAt == cursor.SavedAt && save.RecipeId.CompareTo(cursor.RecipeId) < 0));
        }

        return await Entries(saves.OrderByDescending(save => save.SavedAt).ThenByDescending(save => save.RecipeId))
            .Take(take)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task<RecipeBoxEntryRow?> FindEntryAsync(
        Guid accountId, Guid recipeId, CancellationToken cancellationToken) =>
        Entries(Own(accountId).Where(save => save.RecipeId == recipeId))
            .SingleOrDefaultAsync(cancellationToken);

    public Task<RecipeBoxSave?> FindSaveAsync(Guid accountId, Guid recipeId, CancellationToken cancellationToken) =>
        context.RecipeBoxSaves
            .Where(save => save.AccountId == accountId)
            .SingleOrDefaultAsync(save => save.RecipeId == recipeId, cancellationToken);

    public async Task<List<RecipeBoxSaveStateServiceModel>> ListStatesAsync(
        Guid accountId, IReadOnlyCollection<Guid> recipeIds, CancellationToken cancellationToken)
    {
        if (recipeIds.Count == 0)
        {
            return [];
        }

        var wanted = recipeIds.ToList();

        return await Own(accountId)
            .Where(save => wanted.Contains(save.RecipeId))
            .Select(save => new RecipeBoxSaveStateServiceModel(
                save.RecipeId, save.FolderId, save.Note != null, save.SavedAt))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task<string?> FindPublicTitleAsync(Guid recipeId, CancellationToken cancellationToken) =>
        Readable()
            .Where(recipe => recipe.Id == recipeId)
            .Select(recipe => recipe.Title)
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<List<RecipeBoxFolderRow>> ListFoldersAsync(Guid accountId, CancellationToken cancellationToken) =>
        await context.RecipeBoxFolders.AsNoTracking()
            .Where(folder => folder.AccountId == accountId)
            .OrderBy(folder => folder.NormalizedName)
            .Select(folder => new RecipeBoxFolderRow(
                folder.Id,
                folder.Name,
                context.RecipeBoxSaves.Count(save => save.FolderId == folder.Id),
                folder.Version,
                folder.CreatedAt,
                folder.UpdatedAt))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<RecipeBoxFolder?> FindFolderAsync(Guid accountId, Guid folderId, CancellationToken cancellationToken) =>
        context.RecipeBoxFolders
            .Where(folder => folder.AccountId == accountId)
            .SingleOrDefaultAsync(folder => folder.Id == folderId, cancellationToken);

    public Task<bool> FolderExistsAsync(Guid accountId, Guid folderId, CancellationToken cancellationToken) =>
        context.RecipeBoxFolders.AsNoTracking()
            .AnyAsync(folder => folder.AccountId == accountId && folder.Id == folderId, cancellationToken);

    public Task<bool> IsFolderNameTakenAsync(
        Guid accountId, string normalizedName, Guid? exceptFolderId, CancellationToken cancellationToken) =>
        context.RecipeBoxFolders.AsNoTracking()
            .Where(folder => folder.AccountId == accountId && folder.NormalizedName == normalizedName)
            .AnyAsync(folder => exceptFolderId == null || folder.Id != exceptFolderId, cancellationToken);

    public async Task<RecipeBoxSizeRow> SizeAsync(Guid accountId, CancellationToken cancellationToken) => new(
        await Own(accountId).CountAsync(cancellationToken).ConfigureAwait(false),
        await Own(accountId).CountAsync(save => save.FolderId == null, cancellationToken).ConfigureAwait(false),
        await context.RecipeBoxFolders.AsNoTracking()
            .CountAsync(folder => folder.AccountId == accountId, cancellationToken).ConfigureAwait(false));

    public void Add(RecipeBoxSave save) => context.RecipeBoxSaves.Add(save);

    public void Add(RecipeBoxFolder folder) => context.RecipeBoxFolders.Add(folder);

    public void Remove(RecipeBoxSave save) => context.RecipeBoxSaves.Remove(save);

    public void Remove(RecipeBoxFolder folder) => context.RecipeBoxFolders.Remove(folder);

    public async Task<int> StageAccountErasureAsync(Guid accountId, CancellationToken cancellationToken)
    {
        // The one place the box's query filter is stepped around, and a documented erasure path
        // (`.claude/rules/tenancy.md`, "Persistence"): the handler for Identity's deletion acts as the service and
        // has no account of its own, so the filter would answer nothing and the account's shelf would outlive it.
        // Every row read is named by the account being erased, and nothing is read for any other.
        var saves = await context.RecipeBoxSaves.IgnoreQueryFilters()
            .Where(save => save.AccountId == accountId)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var folders = await context.RecipeBoxFolders.IgnoreQueryFilters()
            .Where(folder => folder.AccountId == accountId)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        context.RecipeBoxSaves.RemoveRange(saves);
        context.RecipeBoxFolders.RemoveRange(folders);

        return saves.Count + folders.Count;
    }

    /// <summary>
    /// One query's saves as entries: the save's own row, the folder it is on if that folder is still there, and the
    /// recipe's facts if the recipe can still be read. Both joins are left joins — a save outlives a folder's
    /// deletion as an unsorted save, and a recipe's removal as an entry that says "no longer available" (RP.1.19).
    /// </summary>
    private IQueryable<RecipeBoxEntryRow> Entries(IQueryable<RecipeBoxSave> saves) =>
        from save in saves
        join shelf in context.RecipeBoxFolders.AsNoTracking() on save.FolderId equals shelf.Id into shelves
        from shelf in shelves.DefaultIfEmpty()
        join readable in Readable() on save.RecipeId equals readable.Id into readables
        from readable in readables.DefaultIfEmpty()
        select new RecipeBoxEntryRow(
            save.RecipeId,
            shelf == null ? null : shelf.Id,
            shelf == null ? null : shelf.Name,
            save.RecipeTitle,
            save.Note,
            save.SavedAt,
            save.UpdatedAt,
            save.Version,
            readable == null ? null : readable.Slug,
            readable == null ? null : readable.Title,
            readable == null ? null : readable.HeroPictureAssetId,
            readable == null ? null : readable.PrepMinutes,
            readable == null ? null : readable.CookMinutes,
            readable == null ? null : readable.RestMinutes,
            readable == null ? null : readable.Difficulty,
            readable != null && readable.TestedAt != null);

    /// <summary>This account's saves, named as well as filtered.</summary>
    private IQueryable<RecipeBoxSave> Own(Guid accountId) =>
        context.RecipeBoxSaves.AsNoTracking().Where(save => save.AccountId == accountId);

    /// <summary>The recipes anyone may read: exactly what the public read answers from (PC-136).</summary>
    private IQueryable<Recipe> Readable() =>
        context.Recipes.AsNoTracking()
            .Where(recipe => recipe.Status == RecipeStatuses.Published && PublishableSources.Contains(recipe.Source));
}
