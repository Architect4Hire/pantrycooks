using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using PantryCooks.BuildingBlocks.Time;
using PantryCooks.Recipes.Domain.Managers.Pictures;
using PantryCooks.Recipes.Domain.Managers.RecipeBox;

namespace PantryCooks.Recipes.Domain.Data;

/// <summary>One page of the box with the pictures its entries are drawn from.</summary>
/// <param name="Rows">The entries, newest first; one more than asked for when there is another page.</param>
/// <param name="Pictures">Every hero picture the rows name, by asset id; one still rendering is absent.</param>
internal sealed record RecipeBoxEntriesRead(
    IReadOnlyList<RecipeBoxEntryRow> Rows, IReadOnlyDictionary<Guid, PictureRecord> Pictures);

/// <summary>How a save ended.</summary>
internal enum BoxSaveWrite
{
    /// <summary>Written.</summary>
    Saved,

    /// <summary>It was already in the box; the folder asked for, if any, was applied.</summary>
    AlreadySaved,

    /// <summary>The box is full.</summary>
    Full,
}

/// <summary>How a write to one save ended — a move, an unsave, a note.</summary>
internal enum BoxSaveChange
{
    /// <summary>Written.</summary>
    Written,

    /// <summary>This account has not saved that recipe.</summary>
    NotFound,

    /// <summary>The version the screen read is no longer the latest. Nothing was written.</summary>
    Stale,
}

/// <summary>How a write to a folder ended.</summary>
internal enum BoxFolderWrite
{
    /// <summary>Written.</summary>
    Written,

    /// <summary>No such folder of this account's.</summary>
    NotFound,

    /// <summary>The version read is no longer the latest. Nothing was written.</summary>
    Stale,

    /// <summary>This account already has a folder of that name.</summary>
    NameTaken,

    /// <summary>The account has as many folders as it may have.</summary>
    Full,
}

/// <summary>
/// The recipe box's complete persistence operations and the transactions around them (RP.1.19, BR-03;
/// <c>.claude/rules/backend.md</c>, "Validation and transactions"). Every one acts for the account the facade
/// resolved from the session, and reads nothing that is not that account's.
/// </summary>
internal interface IRecipeBoxDataLayer
{
    /// <summary>One page of the box, with its pictures. <paramref name="take"/> is one more than the page size.</summary>
    Task<RecipeBoxEntriesRead> ListAsync(
        Guid accountId,
        Guid? folder,
        bool unsortedOnly,
        (DateTimeOffset SavedAt, Guid RecipeId)? after,
        int take,
        CancellationToken cancellationToken);

    /// <summary>One entry with its picture, or null when this account has not saved that recipe.</summary>
    Task<RecipeBoxEntriesRead?> FindEntryAsync(Guid accountId, Guid recipeId, CancellationToken cancellationToken);

    /// <summary>Which of these recipes the account has saved, and where.</summary>
    Task<IReadOnlyList<RecipeBoxSaveStateServiceModel>> StatesAsync(
        Guid accountId, IReadOnlyCollection<Guid> recipeIds, CancellationToken cancellationToken);

    /// <summary>The account's folders with their counts, how many saves are unsorted, and how full the box is.</summary>
    Task<(IReadOnlyList<RecipeBoxFolderRow> Folders, RecipeBoxSizeRow Size)> ListFoldersAsync(
        Guid accountId, CancellationToken cancellationToken);

    /// <summary>Whether that folder is one of this account's.</summary>
    Task<bool> FolderExistsAsync(Guid accountId, Guid folderId, CancellationToken cancellationToken);

    /// <summary>
    /// The title of a recipe anyone may read, or null for one nobody may — which is what a save is allowed by
    /// (PC-136), and what an unavailable entry is named by when that day comes.
    /// </summary>
    Task<string?> FindPublicTitleAsync(Guid recipeId, CancellationToken cancellationToken);

    /// <summary>
    /// Saves the recipe, or leaves the save it already has in place — and in either case shelves it where the
    /// request asked. Idempotent: saving twice is one save, which <c>UX_RecipeBoxSaves_Account_Recipe</c> is what
    /// finally decides.
    /// </summary>
    /// <param name="title">The recipe's title now, remembered for the day it can no longer be read.</param>
    Task<BoxSaveWrite> SaveAsync(
        Guid accountId, Guid recipeId, Guid? folderId, string title, CancellationToken cancellationToken);

    /// <summary>Moves a save onto a folder, or off the one it is on.</summary>
    Task<BoxSaveChange> MoveAsync(Guid accountId, Guid recipeId, Guid? folderId, CancellationToken cancellationToken);

    /// <summary>Takes the recipe out of the box, with its note. Answers <c>NotFound</c> when it was not in it.</summary>
    Task<BoxSaveChange> UnsaveAsync(Guid accountId, Guid recipeId, CancellationToken cancellationToken);

    /// <summary>Writes the note on a saved recipe, from the version read; null text clears it.</summary>
    Task<BoxSaveChange> WriteNoteAsync(
        Guid accountId, Guid recipeId, int version, string? text, CancellationToken cancellationToken);

    /// <summary>A new folder. Its id, or why not.</summary>
    Task<(BoxFolderWrite Outcome, Guid FolderId)> CreateFolderAsync(
        Guid accountId, string name, string normalizedName, CancellationToken cancellationToken);

    /// <summary>Renames a folder, from the version read.</summary>
    Task<BoxFolderWrite> RenameFolderAsync(
        Guid accountId, Guid folderId, int version, string name, string normalizedName, CancellationToken cancellationToken);

    /// <summary>Deletes a folder. Its saves stay and become unsorted.</summary>
    Task<BoxFolderWrite> DeleteFolderAsync(Guid accountId, Guid folderId, CancellationToken cancellationToken);
}

internal sealed class RecipeBoxDataLayer(
    IRecipeBoxRepository box, RecipesDbContext context, IClock clock, ILogger<RecipeBoxDataLayer> logger)
    : IRecipeBoxDataLayer
{
    public async Task<RecipeBoxEntriesRead> ListAsync(
        Guid accountId,
        Guid? folder,
        bool unsortedOnly,
        (DateTimeOffset SavedAt, Guid RecipeId)? after,
        int take,
        CancellationToken cancellationToken)
    {
        var rows = await box.ListAsync(accountId, folder, unsortedOnly, after, take, cancellationToken)
            .ConfigureAwait(false);

        return new RecipeBoxEntriesRead(rows, await PicturesForAsync(rows, cancellationToken).ConfigureAwait(false));
    }

    public async Task<RecipeBoxEntriesRead?> FindEntryAsync(
        Guid accountId, Guid recipeId, CancellationToken cancellationToken)
    {
        var row = await box.FindEntryAsync(accountId, recipeId, cancellationToken).ConfigureAwait(false);
        if (row is null)
        {
            return null;
        }

        return new RecipeBoxEntriesRead([row], await PicturesForAsync([row], cancellationToken).ConfigureAwait(false));
    }

    public async Task<IReadOnlyList<RecipeBoxSaveStateServiceModel>> StatesAsync(
        Guid accountId, IReadOnlyCollection<Guid> recipeIds, CancellationToken cancellationToken) =>
        await box.ListStatesAsync(accountId, recipeIds, cancellationToken).ConfigureAwait(false);

    public async Task<(IReadOnlyList<RecipeBoxFolderRow> Folders, RecipeBoxSizeRow Size)> ListFoldersAsync(
        Guid accountId, CancellationToken cancellationToken) =>
        (await box.ListFoldersAsync(accountId, cancellationToken).ConfigureAwait(false),
            await box.SizeAsync(accountId, cancellationToken).ConfigureAwait(false));

    public Task<bool> FolderExistsAsync(Guid accountId, Guid folderId, CancellationToken cancellationToken) =>
        box.FolderExistsAsync(accountId, folderId, cancellationToken);

    public Task<string?> FindPublicTitleAsync(Guid recipeId, CancellationToken cancellationToken) =>
        box.FindPublicTitleAsync(recipeId, cancellationToken);

    public async Task<BoxSaveWrite> SaveAsync(
        Guid accountId, Guid recipeId, Guid? folderId, string title, CancellationToken cancellationToken)
    {
        var existing = await box.FindSaveAsync(accountId, recipeId, cancellationToken).ConfigureAwait(false);
        if (existing is not null)
        {
            // Saving a recipe that is already saved shelves it where the request asked and keeps everything else —
            // the note, and the day it was saved, which is what the box is ordered by.
            if (existing.FolderId != folderId)
            {
                existing.FolderId = folderId;
                Touch(existing);
                await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            }

            return BoxSaveWrite.AlreadySaved;
        }

        var size = await box.SizeAsync(accountId, cancellationToken).ConfigureAwait(false);
        if (size.Saves >= RecipeBoxLimits.MaxSaves)
        {
            return BoxSaveWrite.Full;
        }

        var now = clock.UtcNow;
        box.Add(new RecipeBoxSave
        {
            Id = Guid.CreateVersion7(),
            AccountId = accountId,
            RecipeId = recipeId,
            FolderId = folderId,
            RecipeTitle = title,
            SavedAt = now,
            UpdatedAt = now,
            Version = 1,
        });

        try
        {
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return BoxSaveWrite.Saved;
        }
        catch (DbUpdateException exception) when (exception is not DbUpdateConcurrencyException)
        {
            // Two taps on one save button at the same instant both read the recipe as unsaved;
            // UX_RecipeBoxSaves_Account_Recipe decides between them, and the loser is told what it wanted to hear.
            context.ChangeTracker.Clear();

            if (await box.FindSaveAsync(accountId, recipeId, cancellationToken).ConfigureAwait(false) is null)
            {
                throw;
            }

            logger.LogInformation("Two writes saved one recipe at once; the later one is already saved.");
            return BoxSaveWrite.AlreadySaved;
        }
    }

    public async Task<BoxSaveChange> MoveAsync(
        Guid accountId, Guid recipeId, Guid? folderId, CancellationToken cancellationToken)
    {
        var save = await box.FindSaveAsync(accountId, recipeId, cancellationToken).ConfigureAwait(false);
        if (save is null)
        {
            return BoxSaveChange.NotFound;
        }

        if (save.FolderId != folderId)
        {
            save.FolderId = folderId;
            Touch(save);
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        return BoxSaveChange.Written;
    }

    public async Task<BoxSaveChange> UnsaveAsync(Guid accountId, Guid recipeId, CancellationToken cancellationToken)
    {
        var save = await box.FindSaveAsync(accountId, recipeId, cancellationToken).ConfigureAwait(false);
        if (save is null)
        {
            return BoxSaveChange.NotFound;
        }

        box.Remove(save);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return BoxSaveChange.Written;
    }

    public async Task<BoxSaveChange> WriteNoteAsync(
        Guid accountId, Guid recipeId, int version, string? text, CancellationToken cancellationToken)
    {
        var save = await box.FindSaveAsync(accountId, recipeId, cancellationToken).ConfigureAwait(false);
        if (save is null)
        {
            return BoxSaveChange.NotFound;
        }

        if (save.Version != version)
        {
            return BoxSaveChange.Stale;
        }

        save.Note = text;
        save.Version++;
        Touch(save);

        try
        {
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return BoxSaveChange.Written;
        }
        catch (DbUpdateConcurrencyException)
        {
            // The version check above guards the ordinary case; this is the race it cannot see, where another tab
            // wrote between the read and the save. The caller gets the same answer either way rather than the
            // building blocks' generic concurrency conflict, which would say less about what happened.
            context.ChangeTracker.Clear();
            return BoxSaveChange.Stale;
        }
    }

    public async Task<(BoxFolderWrite Outcome, Guid FolderId)> CreateFolderAsync(
        Guid accountId, string name, string normalizedName, CancellationToken cancellationToken)
    {
        var size = await box.SizeAsync(accountId, cancellationToken).ConfigureAwait(false);
        if (size.Folders >= RecipeBoxLimits.MaxFolders)
        {
            return (BoxFolderWrite.Full, Guid.Empty);
        }

        if (await box.IsFolderNameTakenAsync(accountId, normalizedName, null, cancellationToken).ConfigureAwait(false))
        {
            return (BoxFolderWrite.NameTaken, Guid.Empty);
        }

        var now = clock.UtcNow;
        var folder = new RecipeBoxFolder
        {
            Id = Guid.CreateVersion7(),
            AccountId = accountId,
            Name = name,
            NormalizedName = normalizedName,
            CreatedAt = now,
            UpdatedAt = now,
            Version = 1,
        };

        box.Add(folder);

        return await WithoutNameCollisionAsync(
            accountId, normalizedName, null, folder.Id, cancellationToken).ConfigureAwait(false);
    }

    public async Task<BoxFolderWrite> RenameFolderAsync(
        Guid accountId, Guid folderId, int version, string name, string normalizedName, CancellationToken cancellationToken)
    {
        var folder = await box.FindFolderAsync(accountId, folderId, cancellationToken).ConfigureAwait(false);
        if (folder is null)
        {
            return BoxFolderWrite.NotFound;
        }

        if (folder.Version != version)
        {
            return BoxFolderWrite.Stale;
        }

        if (await box.IsFolderNameTakenAsync(accountId, normalizedName, folderId, cancellationToken).ConfigureAwait(false))
        {
            return BoxFolderWrite.NameTaken;
        }

        folder.Name = name;
        folder.NormalizedName = normalizedName;
        folder.UpdatedAt = clock.UtcNow;
        folder.Version++;

        try
        {
            var (outcome, _) = await WithoutNameCollisionAsync(
                accountId, normalizedName, folderId, folderId, cancellationToken).ConfigureAwait(false);
            return outcome;
        }
        catch (DbUpdateConcurrencyException)
        {
            // As the note's: the race the version check cannot see answers the same code the sequential case does.
            context.ChangeTracker.Clear();
            return BoxFolderWrite.Stale;
        }
    }

    public async Task<BoxFolderWrite> DeleteFolderAsync(
        Guid accountId, Guid folderId, CancellationToken cancellationToken)
    {
        var folder = await box.FindFolderAsync(accountId, folderId, cancellationToken).ConfigureAwait(false);
        if (folder is null)
        {
            return BoxFolderWrite.NotFound;
        }

        // The saves on it stay: the database sets their folder to null, so tidying up never loses a recipe.
        box.Remove(folder);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return BoxFolderWrite.Written;
    }

    /// <summary>
    /// Saves a folder write and reports the unique index's refusal as an answer rather than a fault, exactly as a
    /// slug collision is reported (RP.1.2): the name is checked first, and two tabs choosing one name at the same
    /// instant both read it as free, so <c>UX_RecipeBoxFolders_Account_Name</c> is what decides between them.
    /// </summary>
    private async Task<(BoxFolderWrite Outcome, Guid FolderId)> WithoutNameCollisionAsync(
        Guid accountId, string normalizedName, Guid? exceptFolderId, Guid folderId, CancellationToken cancellationToken)
    {
        try
        {
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return (BoxFolderWrite.Written, folderId);
        }
        catch (DbUpdateException exception) when (exception is not DbUpdateConcurrencyException)
        {
            context.ChangeTracker.Clear();

            if (!await box.IsFolderNameTakenAsync(accountId, normalizedName, exceptFolderId, cancellationToken)
                .ConfigureAwait(false))
            {
                throw;
            }

            logger.LogInformation("Two writes chose one folder name at once; the later one is refused as taken.");
            return (BoxFolderWrite.NameTaken, Guid.Empty);
        }
    }

    private async Task<IReadOnlyDictionary<Guid, PictureRecord>> PicturesForAsync(
        IReadOnlyList<RecipeBoxEntryRow> rows, CancellationToken cancellationToken) =>
        await ProjectedPictures.LoadAsync(
            context,
            [.. rows.Select(row => row.HeroPictureAssetId).OfType<Guid>().Distinct()],
            cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// When the save last changed. It does <b>not</b> move <c>Version</c>: that is the note's own token (PC-219), and
    /// a move spending it would fail an open note editor's next write over something the note did not do.
    /// </summary>
    private void Touch(RecipeBoxSave save) => save.UpdatedAt = clock.UtcNow;
}
