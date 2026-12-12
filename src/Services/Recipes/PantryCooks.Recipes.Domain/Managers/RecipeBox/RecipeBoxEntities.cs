using PantryCooks.BuildingBlocks.Persistence;

namespace PantryCooks.Recipes.Domain.Managers.RecipeBox;

/// <summary>
/// What the recipe box is bounded by (RP.1.19, BR-03). Not a rate limit — those are
/// <c>LimitedOperation</c>'s when it exists (<c>.claude/rules/backend.md</c>) — but the sizes a row and a box may
/// reach, so neither is unbounded.
/// </summary>
public static class RecipeBoxLimits
{
    /// <summary>A folder's name: "Weeknights", "Christmas", not a paragraph.</summary>
    public const int FolderName = 60;

    /// <summary>A private note on a saved recipe: a few sentences of what to do differently next time.</summary>
    public const int Note = 2000;

    /// <summary>How many folders one account may have. Generous; a box with more is a search, not a shelf.</summary>
    public const int MaxFolders = 100;

    /// <summary>How many recipes one account may keep. Generous enough that nobody reaches it by cooking.</summary>
    public const int MaxSaves = 10_000;

    /// <summary>How many entries a page of the box holds by default.</summary>
    public const int DefaultPageSize = 24;

    /// <summary>And at most.</summary>
    public const int MaxPageSize = 100;

    /// <summary>How many recipes one card-state read may ask about: a page of cards, not a library.</summary>
    public const int MaxStateRecipes = 100;
}

/// <summary>
/// One shelf of an account's recipe box (BR-03): a name the account chose, and nothing else. A save points at a
/// folder or at none, so deleting a folder never deletes a save — its saves simply become unsorted.
/// </summary>
/// <remarks>
/// Account-owned (<c>.claude/rules/tenancy.md</c>, "Data zones"), so it is <see cref="IAccountOwned"/> with a
/// global query filter on the caller's account: a read with no session, or for another account, finds nothing. This
/// and <see cref="RecipeBoxSave"/> are the first filtered rows in the <c>recipes</c> schema — everything else here
/// is published content or platform reference data.
/// </remarks>
public sealed class RecipeBoxFolder : IAccountOwned
{
    public Guid Id { get; set; }

    /// <summary>Whose folder it is: set from the session when it is created, and never changed.</summary>
    public Guid AccountId { get; set; }

    /// <summary>The name as the account typed it, kept exactly so.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// The name folded for comparison, which the unique index is over: one account cannot have both "Weeknights"
    /// and "weeknights", because to the person reading the shelf they are the same folder.
    /// </summary>
    public string NormalizedName { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>The optimistic-concurrency token a rename names (<c>.claude/rules/api-contract.md</c>).</summary>
    public int Version { get; set; }
}

/// <summary>
/// One recipe an account has saved (BR-03), where it is shelved, and the private note on it.
/// </summary>
/// <remarks>
/// <para>
/// The note lives here rather than in a row of its own, so there is exactly one note per saved recipe and
/// unsaving takes it with it — which is why every screen that removes a save says so first (RP.1.19).
/// </para>
/// <para>
/// <see cref="RecipeTitle"/> is the recipe's title as it was when the account saved it, and it is read only when
/// the recipe can no longer be read: a recipe that has been taken down stays in the box as "no longer available",
/// and an entry with no name at all would be a row its owner could not tell from the next one. It is never
/// refreshed from a recipe the account may not read, and it is never shown to anyone but the owner.
/// </para>
/// </remarks>
public sealed class RecipeBoxSave : IAccountOwned
{
    public Guid Id { get; set; }

    /// <summary>Whose save it is: from the session, never from a request.</summary>
    public Guid AccountId { get; set; }

    /// <summary>The recipe saved. An id, never a copy: the box shows what the recipe says now.</summary>
    public Guid RecipeId { get; set; }

    /// <summary>The folder it is shelved in, or null for an unsorted save.</summary>
    public Guid? FolderId { get; set; }

    /// <summary>The recipe's title when it was saved; what an unavailable entry is named by.</summary>
    public string RecipeTitle { get; set; } = string.Empty;

    /// <summary>The account's own note on this recipe, or null when there is none. Private, always.</summary>
    public string? Note { get; set; }

    /// <summary>When it was saved. What the box is ordered by, newest first.</summary>
    public DateTimeOffset SavedAt { get; set; }

    /// <summary>When the save last changed — a move, a note.</summary>
    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>The token a note's write names, so two tabs cannot quietly overwrite each other.</summary>
    public int Version { get; set; }
}
