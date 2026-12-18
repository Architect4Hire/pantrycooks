namespace PantryCooks.Editorial.Domain.Managers.TestKitchen;

/// <summary>What the test kitchen's own columns are bounded by (ED-01, RP.4.2).</summary>
public static class RecipeTestLengths
{
    /// <summary>What the kitchen found, in the tester's own words: a paragraph or three, not an article.</summary>
    public const int Notes = 2000;

    /// <summary>The recipe's title as Recipes answered it, copied for the desk's own list.</summary>
    public const int RecipeTitle = 200;

    /// <summary>The recipe's slug as Recipes answered it.</summary>
    public const int RecipeSlug = 120;
}

/// <summary>
/// The test kitchen's verdict on one recipe (ED-01, RP.4.2): whether PantryCooks' own kitchen has cooked it, when,
/// and what it found.
/// </summary>
/// <remarks>
/// <para>
/// <b>Keyed by the recipe</b>, so "one verdict per recipe" is true in the database and not only in the code above
/// it: recording a test twice writes one row, which is what makes the route idempotent.
/// </para>
/// <para>
/// <b>Not a piece of editorial content</b> (<see cref="Workflow.EditorialItem"/>). A verdict is not written,
/// reviewed, scheduled and published at a URL of its own — it is a fact about somebody else's page — so it has no
/// state machine, and the desk's one workflow stays the one workflow (PC-362). What it has instead is a role: the
/// test kitchen records it and withdraws it, and nobody else does, which is the fourth desk role's own work
/// (RP.4.1 left it with none).
/// </para>
/// <para>
/// <b>The recipe's title and slug are a copy, for the desk's list and for nothing else.</b> Read once from Recipes
/// when the test is recorded, never refreshed, and never the answer to a question about the recipe: the recipe page
/// reads its own title from Recipes, which owns it. A renamed recipe therefore shows its old title on this desk
/// until the kitchen touches the test again, which is a stale label on a staff list rather than a wrong fact on a
/// public page.
/// </para>
/// <para>
/// <b>A withdrawal keeps the row</b> and clears <see cref="TestedAt"/> and <see cref="Notes"/>. Deleting it would
/// restart <see cref="Version"/>, and a consumer that orders verdicts by it would then read a fresh test as older
/// than the withdrawal it replaces.
/// </para>
/// </remarks>
internal sealed class RecipeTest
{
    /// <summary>The recipe, as Recipes names it. The key: one verdict per recipe.</summary>
    public Guid RecipeId { get; set; }

    /// <summary>The recipe's title as Recipes answered it when the test was last recorded.</summary>
    public required string RecipeTitle { get; set; }

    /// <summary>The recipe's slug as Recipes answered it when the test was last recorded.</summary>
    public required string RecipeSlug { get; set; }

    /// <summary>
    /// When the kitchen marked it tested, or null once the verdict has been withdrawn. Set when a recipe becomes
    /// tested and not moved by a later edit to the notes.
    /// </summary>
    public DateTimeOffset? TestedAt { get; set; }

    /// <summary>What the kitchen found, or null. Untrusted text wherever it is shown.</summary>
    public string? Notes { get; set; }

    /// <summary>
    /// Who last recorded it, or null once that account has been deleted — the verdict stays and loses the name,
    /// as a piece of editorial content loses its byline (PC-137's rule).
    /// </summary>
    public Guid? TesterAccountId { get; set; }

    /// <summary>When the kitchen first recorded anything about this recipe.</summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>When it last changed.</summary>
    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>
    /// What the caller must have read to change it, and the revision the event carries so Recipes can order two
    /// verdicts about one recipe. Rises with every write and is never reset, a withdrawal included.
    /// </summary>
    public int Version { get; set; }
}
