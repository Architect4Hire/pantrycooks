using System.Globalization;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Recipes.Domain.Data;
using PantryCooks.Recipes.Domain.Managers.Pictures;
using PantryCooks.Recipes.Domain.Managers.RecipeBox;
using PantryCooks.Recipes.Domain.Managers.Recipes;

namespace PantryCooks.Recipes.Domain.Business;

/// <summary>What a save ended in: the entry, and whether it was put in the box by this request.</summary>
/// <param name="Entry">The entry as the box now holds it.</param>
/// <param name="Created">True when this request saved it; false when it was already saved (the route is idempotent).</param>
public sealed record RecipeBoxSaveResult(RecipeBoxEntryServiceModel Entry, bool Created);

/// <summary>
/// The recipe box's rules (RP.1.19, BR-03): what may be saved, what a folder may be called, how long a note may
/// be, and how a row becomes the entry a page draws. Every operation is told the account by the facade, which read
/// it from the session (<c>.claude/rules/tenancy.md</c>, "Resolution").
/// </summary>
internal interface IRecipeBoxBusiness
{
    Task<OperationResult<RecipeBoxPageServiceModel>> ListAsync(
        Guid accountId, string? folder, string? cursor, int? limit, CancellationToken cancellationToken);

    Task<OperationResult<RecipeBoxFoldersServiceModel>> ListFoldersAsync(Guid accountId, CancellationToken cancellationToken);

    Task<OperationResult<RecipeBoxSaveStatesServiceModel>> StatesAsync(
        Guid accountId, string? recipes, CancellationToken cancellationToken);

    Task<OperationResult<RecipeBoxSaveResult>> SaveAsync(
        Guid accountId, SaveRecipeToBoxViewModel input, CancellationToken cancellationToken);

    Task<OperationResult<RecipeBoxEntryServiceModel>> MoveAsync(
        Guid accountId, Guid recipeId, MoveRecipeBoxSaveViewModel input, CancellationToken cancellationToken);

    Task<OperationResult> UnsaveAsync(Guid accountId, Guid recipeId, CancellationToken cancellationToken);

    Task<OperationResult<RecipeBoxNoteServiceModel>> GetNoteAsync(
        Guid accountId, Guid recipeId, CancellationToken cancellationToken);

    Task<OperationResult<RecipeBoxNoteServiceModel>> WriteNoteAsync(
        Guid accountId, Guid recipeId, WriteRecipeNoteViewModel input, CancellationToken cancellationToken);

    Task<OperationResult<RecipeBoxFolderServiceModel>> CreateFolderAsync(
        Guid accountId, CreateRecipeBoxFolderViewModel input, CancellationToken cancellationToken);

    Task<OperationResult<RecipeBoxFolderServiceModel>> RenameFolderAsync(
        Guid accountId, Guid folderId, RenameRecipeBoxFolderViewModel input, CancellationToken cancellationToken);

    Task<OperationResult> DeleteFolderAsync(Guid accountId, Guid folderId, CancellationToken cancellationToken);
}

internal sealed class RecipeBoxBusiness(IRecipeBoxDataLayer box) : IRecipeBoxBusiness
{
    /// <summary>What <c>folder</c> is asked for to see the saves on no folder at all.</summary>
    public const string Unsorted = "unsorted";

    public async Task<OperationResult<RecipeBoxPageServiceModel>> ListAsync(
        Guid accountId, string? folder, string? cursor, int? limit, CancellationToken cancellationToken)
    {
        if (limit is < 1 or > RecipeBoxLimits.MaxPageSize)
        {
            return Invalid("That is not a page size.", "limit", $"Ask for between 1 and {RecipeBoxLimits.MaxPageSize}.");
        }

        Guid? shelf = null;
        var unsortedOnly = false;
        var asked = Trimmed(folder);

        if (asked is not null)
        {
            if (string.Equals(asked, Unsorted, StringComparison.OrdinalIgnoreCase))
            {
                unsortedOnly = true;
            }
            else if (Guid.TryParse(asked, out var folderId))
            {
                shelf = folderId;
            }
            else
            {
                return Invalid("That is not a folder.", "folder", $"Send a folder's id, or \"{Unsorted}\".");
            }
        }

        (DateTimeOffset, Guid)? after = null;
        if (Trimmed(cursor) is { } asCursor)
        {
            if (RecipeBoxCursor.Read(asCursor) is not { } parsed)
            {
                return Invalid("That is not a cursor.", "cursor", "Send the nextCursor of the page before.");
            }

            after = parsed;
        }

        var take = limit ?? RecipeBoxLimits.DefaultPageSize;

        // One more than asked for: whether there is another page is a fact about the data, not a count query.
        var read = await box.ListAsync(accountId, shelf, unsortedOnly, after, take + 1, cancellationToken)
            .ConfigureAwait(false);

        var page = read.Rows.Take(take).Select(row => ToEntry(row, read.Pictures)).ToList();

        return new RecipeBoxPageServiceModel(
            page,
            read.Rows.Count > take ? RecipeBoxCursor.Write(page[^1].SavedAt, page[^1].RecipeId) : null);
    }

    public async Task<OperationResult<RecipeBoxFoldersServiceModel>> ListFoldersAsync(
        Guid accountId, CancellationToken cancellationToken)
    {
        var (folders, size) = await box.ListFoldersAsync(accountId, cancellationToken).ConfigureAwait(false);

        return new RecipeBoxFoldersServiceModel(
            [.. folders.Select(folder => new RecipeBoxFolderServiceModel(
                folder.Id, folder.Name, folder.Count, folder.Version, folder.CreatedAt, folder.UpdatedAt))],
            size.Unsorted,
            size.Saves);
    }

    public async Task<OperationResult<RecipeBoxSaveStatesServiceModel>> StatesAsync(
        Guid accountId, string? recipes, CancellationToken cancellationToken)
    {
        if (Trimmed(recipes) is not { } asked)
        {
            return Invalid("Say which recipes to answer about.", "recipes", "Send the recipe ids, separated by commas.");
        }

        var ids = new List<Guid>();
        foreach (var part in asked.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!Guid.TryParse(part, out var recipeId))
            {
                return Invalid("That is not a recipe id.", "recipes", "Send the recipe ids, separated by commas.");
            }

            ids.Add(recipeId);
        }

        if (ids.Count == 0)
        {
            return Invalid("Say which recipes to answer about.", "recipes", "Send the recipe ids, separated by commas.");
        }

        if (ids.Count > RecipeBoxLimits.MaxStateRecipes)
        {
            return Invalid(
                "That is more recipes than one answer carries.",
                "recipes",
                $"Ask about at most {RecipeBoxLimits.MaxStateRecipes} at a time.");
        }

        return new RecipeBoxSaveStatesServiceModel(
            [.. await box.StatesAsync(accountId, [.. ids.Distinct()], cancellationToken).ConfigureAwait(false)]);
    }

    public async Task<OperationResult<RecipeBoxSaveResult>> SaveAsync(
        Guid accountId, SaveRecipeToBoxViewModel input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);

        if (input.RecipeId is not { } recipeId || recipeId == Guid.Empty)
        {
            return Invalid("Say which recipe to save.", "recipeId", "A recipe's id is required.");
        }

        if (input.FolderId is { } folderId && await FolderMissingAsync(accountId, folderId, cancellationToken)
            .ConfigureAwait(false))
        {
            return FolderNotFound();
        }

        // A box holds only what its owner could read: an unknown recipe, a draft, one moderation has hidden and an
        // account's private copy all answer exactly alike (PC-136).
        var title = await box.FindPublicTitleAsync(recipeId, cancellationToken).ConfigureAwait(false);
        if (title is null)
        {
            return OperationError.Of(RecipeErrorCodes.RecipeNotFound, "There is no such recipe.");
        }

        var outcome = await box.SaveAsync(accountId, recipeId, input.FolderId, title, cancellationToken)
            .ConfigureAwait(false);

        if (outcome is BoxSaveWrite.Full)
        {
            return OperationError.Of(
                RecipeBoxErrorCodes.BoxFull,
                $"Your recipe box holds the most it can ({RecipeBoxLimits.MaxSaves:N0} recipes). Remove one to save another.");
        }

        var entry = await ReadEntryAsync(accountId, recipeId, cancellationToken).ConfigureAwait(false);
        return entry.Succeeded
            ? new RecipeBoxSaveResult(entry.Value, outcome is BoxSaveWrite.Saved)
            : entry.Error;
    }

    public async Task<OperationResult<RecipeBoxEntryServiceModel>> MoveAsync(
        Guid accountId, Guid recipeId, MoveRecipeBoxSaveViewModel input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);

        if (input.FolderId is { } folderId && await FolderMissingAsync(accountId, folderId, cancellationToken)
            .ConfigureAwait(false))
        {
            return FolderNotFound();
        }

        return await box.MoveAsync(accountId, recipeId, input.FolderId, cancellationToken).ConfigureAwait(false) switch
        {
            BoxSaveChange.Written => await ReadEntryAsync(accountId, recipeId, cancellationToken).ConfigureAwait(false),
            _ => SaveNotFound(),
        };
    }

    public async Task<OperationResult> UnsaveAsync(Guid accountId, Guid recipeId, CancellationToken cancellationToken) =>
        await box.UnsaveAsync(accountId, recipeId, cancellationToken).ConfigureAwait(false) is BoxSaveChange.Written
            ? OperationResult.Success
            : OperationResult.Failure(SaveNotFound());

    public async Task<OperationResult<RecipeBoxNoteServiceModel>> GetNoteAsync(
        Guid accountId, Guid recipeId, CancellationToken cancellationToken)
    {
        var read = await box.FindEntryAsync(accountId, recipeId, cancellationToken).ConfigureAwait(false);
        if (read is null)
        {
            return SaveNotFound();
        }

        var row = read.Rows[0];
        return new RecipeBoxNoteServiceModel(row.RecipeId, row.Note, row.Version, row.UpdatedAt);
    }

    public async Task<OperationResult<RecipeBoxNoteServiceModel>> WriteNoteAsync(
        Guid accountId, Guid recipeId, WriteRecipeNoteViewModel input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);

        var text = Trimmed(input.Text);
        if (text is not null && text.Length > RecipeBoxLimits.Note)
        {
            return Invalid(
                "That note is longer than a note can be.",
                "text",
                $"Keep it to {RecipeBoxLimits.Note:N0} characters.");
        }

        return await box.WriteNoteAsync(accountId, recipeId, input.Version, text, cancellationToken)
            .ConfigureAwait(false) switch
        {
            BoxSaveChange.Written => await GetNoteAsync(accountId, recipeId, cancellationToken).ConfigureAwait(false),
            BoxSaveChange.Stale => OperationError.Of(
                RecipeBoxErrorCodes.NoteStale,
                "This note has changed since you opened it. Read it again; what you typed is still here."),
            _ => SaveNotFound(),
        };
    }

    public async Task<OperationResult<RecipeBoxFolderServiceModel>> CreateFolderAsync(
        Guid accountId, CreateRecipeBoxFolderViewModel input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);

        if (CheckedName(input.Name) is not { } name)
        {
            return InvalidFolderName();
        }

        var (outcome, folderId) = await box.CreateFolderAsync(accountId, name, Fold(name), cancellationToken)
            .ConfigureAwait(false);

        return outcome is BoxFolderWrite.Written
            ? await ReadFolderAsync(accountId, folderId, cancellationToken).ConfigureAwait(false)
            : FolderProblem(outcome, name);
    }

    public async Task<OperationResult<RecipeBoxFolderServiceModel>> RenameFolderAsync(
        Guid accountId, Guid folderId, RenameRecipeBoxFolderViewModel input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);

        if (CheckedName(input.Name) is not { } name)
        {
            return InvalidFolderName();
        }

        var outcome = await box.RenameFolderAsync(accountId, folderId, input.Version, name, Fold(name), cancellationToken)
            .ConfigureAwait(false);

        return outcome is BoxFolderWrite.Written
            ? await ReadFolderAsync(accountId, folderId, cancellationToken).ConfigureAwait(false)
            : FolderProblem(outcome, name);
    }

    public async Task<OperationResult> DeleteFolderAsync(
        Guid accountId, Guid folderId, CancellationToken cancellationToken) =>
        await box.DeleteFolderAsync(accountId, folderId, cancellationToken).ConfigureAwait(false) is BoxFolderWrite.Written
            ? OperationResult.Success
            : OperationResult.Failure(FolderNotFound());

    /// <summary>
    /// One row as the page draws it. The recipe's own facts when it can still be read; otherwise the title the save
    /// remembered and nothing else, which is the "no longer available" entry (RP.1.19).
    /// </summary>
    private static RecipeBoxEntryServiceModel ToEntry(
        RecipeBoxEntryRow row, IReadOnlyDictionary<Guid, PictureRecord> pictures)
    {
        var available = row.Slug is not null;

        return new RecipeBoxEntryServiceModel(
            row.RecipeId,
            available ? row.Title! : row.RememberedTitle,
            available,
            row.Slug,
            available && row.HeroPictureAssetId is { } assetId && pictures.TryGetValue(assetId, out var picture)
                ? RecipeMapping.ToPicture(picture)
                : null,
            available ? RecipeFactRules.TotalMinutes(row.PrepMinutes, row.CookMinutes, row.RestMinutes) : null,
            available ? row.Difficulty : null,
            available && row.Tested,
            row.FolderId,
            row.FolderName,
            row.Note,
            row.SavedAt,
            row.Version);
    }

    private async Task<OperationResult<RecipeBoxEntryServiceModel>> ReadEntryAsync(
        Guid accountId, Guid recipeId, CancellationToken cancellationToken)
    {
        var read = await box.FindEntryAsync(accountId, recipeId, cancellationToken).ConfigureAwait(false);
        return read is null ? SaveNotFound() : ToEntry(read.Rows[0], read.Pictures);
    }

    private async Task<OperationResult<RecipeBoxFolderServiceModel>> ReadFolderAsync(
        Guid accountId, Guid folderId, CancellationToken cancellationToken)
    {
        var (folders, _) = await box.ListFoldersAsync(accountId, cancellationToken).ConfigureAwait(false);

        return folders.FirstOrDefault(folder => folder.Id == folderId) is { } found
            ? new RecipeBoxFolderServiceModel(
                found.Id, found.Name, found.Count, found.Version, found.CreatedAt, found.UpdatedAt)
            : FolderNotFound();
    }

    /// <summary>
    /// A folder the account does not have — including another account's, which the query filter makes invisible —
    /// is a folder that does not exist (<c>.claude/rules/tenancy.md</c>, "Resolution").
    /// </summary>
    private async Task<bool> FolderMissingAsync(Guid accountId, Guid folderId, CancellationToken cancellationToken) =>
        !await box.FolderExistsAsync(accountId, folderId, cancellationToken).ConfigureAwait(false);

    private static OperationError FolderProblem(BoxFolderWrite outcome, string name) => outcome switch
    {
        BoxFolderWrite.NameTaken => OperationError.Of(
            RecipeBoxErrorCodes.FolderNameTaken, $"You already have a folder called “{name}”. Choose another name."),
        BoxFolderWrite.Stale => OperationError.Of(
            RecipeBoxErrorCodes.FolderStale,
            "This folder has changed since you opened it. Read it again; what you typed is still here."),
        BoxFolderWrite.Full => OperationError.Of(
            RecipeBoxErrorCodes.FoldersFull,
            $"You have the most folders a recipe box can have ({RecipeBoxLimits.MaxFolders}). Delete one to make another."),
        _ => FolderNotFound(),
    };

    /// <summary>The name to write, or null when it is not one.</summary>
    private static string? CheckedName(string? name) =>
        Trimmed(name) is { } trimmed && trimmed.Length <= RecipeBoxLimits.FolderName ? trimmed : null;

    /// <summary>The name folded for comparison: one account cannot have "Weeknights" twice in two spellings.</summary>
    private static string Fold(string name) => name.ToLower(CultureInfo.InvariantCulture);

    private static string? Trimmed(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static OperationError Invalid(string message, string field, string fieldMessage) =>
        OperationError.ForField(RecipeBoxErrorCodes.RecipeBoxInvalid, message, field, fieldMessage);

    private static OperationError InvalidFolderName() => OperationError.ForField(
        RecipeBoxErrorCodes.FolderInvalid,
        "That is not a folder name.",
        "name",
        $"Give it a name of up to {RecipeBoxLimits.FolderName} characters.");

    private static OperationError SaveNotFound() =>
        OperationError.Of(RecipeBoxErrorCodes.SaveNotFound, "That recipe is not in your recipe box.");

    private static OperationError FolderNotFound() =>
        OperationError.Of(RecipeBoxErrorCodes.FolderNotFound, "There is no such folder in your recipe box.");
}

/// <summary>
/// The box's cursor: the instant a save was made and the recipe it names. A save's id is no clock — SQL Server
/// orders a uniqueidentifier by its last bytes — so the instant leads and the recipe only breaks a tie between two
/// saved in the same tick.
/// </summary>
internal static class RecipeBoxCursor
{
    public static string Write(DateTimeOffset savedAt, Guid recipeId) =>
        string.Create(CultureInfo.InvariantCulture, $"{savedAt.UtcTicks}.{recipeId:N}");

    public static (DateTimeOffset SavedAt, Guid RecipeId)? Read(string cursor)
    {
        var parts = cursor.Split('.');

        return parts.Length == 2
            && long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks)
            && ticks >= DateTimeOffset.MinValue.UtcTicks && ticks <= DateTimeOffset.MaxValue.UtcTicks
            && Guid.TryParseExact(parts[1], "N", out var recipeId)
                ? (new DateTimeOffset(ticks, TimeSpan.Zero), recipeId)
                : null;
    }
}
