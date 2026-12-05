namespace PantryCooks.Recipes.Domain.Managers.Recipes;

/// <summary>
/// One line of a recipe's ingredients, as its author typed it, in the group it belongs to (RC-02, RC-04).
/// </summary>
/// <remarks>
/// <para>
/// This row is the author's text and nothing else: the quantity, the unit, the canonical ingredient, the
/// preparation note, the optional flag and the parse confidence are RP.1.8's columns on this same row (RC-02).
/// RP.1.4 brings the row forward because a step has to reference something
/// (<c>docs/architecture-decisions/rp-1-4-recipe-steps.md</c>, PC-115), and the one thing every version of the
/// line agrees on is the text the author entered — which <c>.claude/rules/recipes.md</c> requires be preserved
/// whatever a parser later makes of it.
/// </para>
/// <para>
/// Every line is in exactly one <see cref="RecipeIngredientGroup"/>, because every recipe has at least one group
/// (PC-109). There is no ungrouped path.
/// </para>
/// </remarks>
public sealed class RecipeIngredientLine
{
    public Guid Id { get; set; }

    public Guid RecipeId { get; set; }

    /// <summary>The group it is in. A line may move between its recipe's groups; its id does not change.</summary>
    public Guid IngredientGroupId { get; set; }

    /// <summary>Its place within its group, from 1. Contiguous: one method writes every position.</summary>
    public int Position { get; set; }

    /// <summary>
    /// The line as the author wrote it — "2 tbsp olive oil, plus more for the tin". Kept as typed: a parse enriches
    /// it and never replaces it (<c>.claude/rules/recipes.md</c>, "Model principles").
    /// </summary>
    public string Text { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>
/// One step of a recipe's method, in the group it belongs to: what to do, optionally a photograph of it, optionally
/// a timer to start, and the ingredient lines it uses (RC-04).
/// </summary>
/// <remarks>
/// <para>
/// A step's <see cref="Id"/> is stable for its life, like a group's (PC-110): a rename, a reorder, a move to
/// another group and a neighbour's deletion all leave it alone. Its <see cref="Position"/> is within its group, and
/// the number a cook reads — which runs across the whole method, through every heading — is computed by the server
/// on the way out and stored nowhere (PC-117).
/// </para>
/// <para>
/// <see cref="PictureAssetId"/> is a Media asset id and never a URL, exactly as a recipe's hero picture is: a step
/// may name only a recipe photograph Media has published as ready, which Recipes knows from its own projection of
/// <c>Media.MediaReady</c> (PC-100).
/// </para>
/// </remarks>
public sealed class RecipeStep
{
    public Guid Id { get; set; }

    public Guid RecipeId { get; set; }

    /// <summary>The group it is in. A step may move between its recipe's groups; its id does not change.</summary>
    public Guid StepGroupId { get; set; }

    /// <summary>Its place within its group, from 1. Contiguous: one method writes every position.</summary>
    public int Position { get; set; }

    /// <summary>What to do, as the author wrote it.</summary>
    public string Text { get; set; } = string.Empty;

    /// <summary>A photograph of this step, or null. A Media asset id, never a URL.</summary>
    public Guid? PictureAssetId { get; set; }

    /// <summary>
    /// How long this step takes unattended, in seconds, or null for a step that is not timed. Bounded by
    /// <see cref="RecipeStepLimits.MinTimerSeconds"/> and <see cref="RecipeStepLimits.MaxTimerSeconds"/>: this is a
    /// timer a cook starts in the kitchen, not a two-day ferment, which is prose in the step's own text.
    /// </summary>
    public int? TimerSeconds { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>The ingredient lines this step uses.</summary>
    public ICollection<RecipeStepIngredientLine> IngredientLines { get; } = [];
}

/// <summary>
/// That one step uses one ingredient line (RC-04). Its own table rather than a list on the step, so the database
/// itself is what stops a reference outliving the line it names.
/// </summary>
/// <remarks>
/// Both foreign keys cascade. A line's deletion therefore takes every reference to it with it, whatever code does
/// or forgets: "a reference to a removed ingredient line is never left dangling" is a property of the schema and
/// not a rule somebody has to remember (PC-118). The application drops the reference itself, in the save that
/// removes the line, so that the editor is told — the cascade is the floor under that, not the mechanism.
/// </remarks>
public sealed class RecipeStepIngredientLine
{
    public Guid StepId { get; set; }

    public Guid IngredientLineId { get; set; }

    /// <summary>
    /// Its place among the step's references, from 1, in the order the editor named them. A column rather than
    /// something derived from the lines' own order, because a line's position is within its group and two lines in
    /// different groups share one — so there is no order to derive, only an order to keep.
    /// </summary>
    public int Position { get; set; }
}

/// <summary>What a step may be. The numbers live here, not at a call site.</summary>
public static class RecipeStepLimits
{
    /// <summary>How many ingredient lines one recipe may have, over every group.</summary>
    public const int MaxLines = 200;

    /// <summary>How many steps one recipe may have, over every group.</summary>
    public const int MaxSteps = 200;

    /// <summary>How many ingredient lines one step may reference.</summary>
    public const int MaxLinesPerStep = 40;

    /// <summary>A timer of under a second is not one.</summary>
    public const int MinTimerSeconds = 1;

    /// <summary>
    /// Twenty-four hours. A rest longer than a day is prose in the step — "leave the dough overnight" — and not a
    /// timer anyone starts and watches; a number that large is far more likely to be minutes entered as seconds.
    /// </summary>
    public const int MaxTimerSeconds = 86_400;
}
