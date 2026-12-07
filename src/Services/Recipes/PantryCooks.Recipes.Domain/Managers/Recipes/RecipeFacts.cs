using PantryCooks.Recipes.Domain.Managers.Parsing;

namespace PantryCooks.Recipes.Domain.Managers.Recipes;

/// <summary>
/// How hard a recipe is to make (RC-05): the "Level" a recipe page shows beside its times, and the facet search
/// filters on (SR-03). A closed list — three words a cook reads the same way on every recipe — and never free text.
/// </summary>
public static class RecipeDifficulties
{
    public const string Easy = "easy";

    public const string Medium = "medium";

    public const string Hard = "hard";

    /// <summary>Every value, easiest first: the order a form offers them in.</summary>
    public static IReadOnlyList<string> All { get; } = [Easy, Medium, Hard];
}

/// <summary>
/// What a recipe's times and yield may be. The numbers live here, not at a call site, and they are the family
/// schema's (PF-04, <c>urn:pantrycooks:schema:v1:recipe</c>) so that every recipe PantryCooks keeps can be handed to
/// PantryPress and CreatorPantry as a valid document (PC-121).
/// </summary>
public static class RecipeFactLimits
{
    /// <summary>
    /// Thirty days, in minutes. A cure, a ferment or a preserved lemon takes weeks; a figure beyond a month is far
    /// more likely to be seconds entered as minutes. Three parts at this ceiling still sum well inside an
    /// <see cref="int"/>.
    /// </summary>
    public const int MaxMinutes = 43_200;

    /// <summary>A serving count is a whole number of people, and at least one.</summary>
    public const int MinServings = 1;

    /// <summary>A recipe for a crowd, not a production run.</summary>
    public const int MaxServings = 1_000;

    /// <summary>The author's wording for what it makes — "About 24 cookies", not a paragraph.</summary>
    public const int YieldText = 100;
}

/// <summary>
/// The facts under a recipe's title (RC-05): its times, what it makes and how hard it is. Each is null when the
/// author did not say, which is never the same as zero — a cook time of 0 is a no-cook salad, a missing one is a
/// recipe that does not say.
/// </summary>
/// <param name="PrepMinutes">Hands-on preparation, in minutes, or null.</param>
/// <param name="CookMinutes">Cooking, in minutes, or null; 0 when there is none.</param>
/// <param name="RestMinutes">Resting, chilling, rising or marinating, in minutes, or null.</param>
/// <param name="YieldText">The author's own words for what it makes, or null.</param>
/// <param name="Servings">How many it serves, a whole number of at least one, or null.</param>
/// <param name="Difficulty">One of <see cref="RecipeDifficulties"/>, or null.</param>
/// <param name="Batch">The measured batch (RP.1.8, PC-124), or null.</param>
/// <remarks>
/// There is no total. Total time is computed from the three parts every time a recipe is read
/// (<see cref="RecipeFactRules.TotalMinutes"/>), never entered and never stored (PC-122), so it cannot disagree with
/// the parts it is the sum of.
/// </remarks>
internal sealed record RecipeFacts(
    int? PrepMinutes,
    int? CookMinutes,
    int? RestMinutes,
    string? YieldText,
    int? Servings,
    string? Difficulty,
    YieldBatch? Batch = null)
{
    /// <summary>A recipe whose author has said none of it.</summary>
    public static RecipeFacts None { get; } = new(null, null, null, null, null, null);
}

/// <summary>The measured batch a recipe makes: an amount or a range, and what it is counted in.</summary>
/// <param name="Quantity">An amount or a range, never to taste.</param>
/// <param name="UnitKey">Catalog's unit key, or null for a count of things.</param>
/// <param name="UnitText">The author's word for what is counted, or null.</param>
internal sealed record YieldBatch(LineQuantity Quantity, string? UnitKey, string? UnitText);

/// <summary>
/// The rules for a recipe's times, yield and difficulty (RC-05), and the one computation they have: total time.
/// </summary>
internal static class RecipeFactRules
{
    /// <summary>
    /// The facts as they will be written, with every problem added to <paramref name="errors"/> under the path of
    /// the field it is about, so a form shows each beside its own field and an editor fixes them all in one go.
    /// </summary>
    /// <remarks>
    /// The request's <c>times.totalMinutes</c> is refused rather than ignored (PC-123): the API skips a field it does
    /// not know, so without the refusal a client sending one would believe it had been kept.
    /// </remarks>
    public static RecipeFacts Check(
        RecipeTimesViewModel? times,
        RecipeYieldViewModel? yield,
        string? difficulty,
        List<(string Field, string Message)> errors)
    {
        if (times?.TotalMinutes is not null)
        {
            errors.Add(("times.totalMinutes",
                "Total time is worked out from the prep, cook and rest times; it is not entered. Leave it out."));
        }

        var prep = Minutes(times?.PrepMinutes, "times.prepMinutes", errors);
        var cook = Minutes(times?.CookMinutes, "times.cookMinutes", errors);
        var rest = Minutes(times?.RestMinutes, "times.restMinutes", errors);

        var yieldText = string.IsNullOrWhiteSpace(yield?.Text) ? null : yield.Text.Trim();
        if (yieldText is { Length: > RecipeFactLimits.YieldText })
        {
            errors.Add(("yield.text", $"Use at most {RecipeFactLimits.YieldText} characters."));
        }

        var servings = yield?.Servings;
        if (servings is < RecipeFactLimits.MinServings or > RecipeFactLimits.MaxServings)
        {
            errors.Add(("yield.servings",
                $"Give a whole number of servings between {RecipeFactLimits.MinServings} and {RecipeFactLimits.MaxServings}."));
        }

        var level = string.IsNullOrWhiteSpace(difficulty) ? null : difficulty.Trim();
        if (level is not null && !RecipeDifficulties.All.Contains(level, StringComparer.Ordinal))
        {
            errors.Add(("difficulty", $"Choose one of: {string.Join(", ", RecipeDifficulties.All)}."));
        }

        return new RecipeFacts(prep, cook, rest, yieldText, servings, level, Batch(yield?.Batch, errors));
    }

    /// <summary>
    /// The measured batch, or null. A batch is an amount and what it is counted in: an amount is required, and to
    /// taste is not one (PC-124).
    /// </summary>
    private static YieldBatch? Batch(RecipeYieldBatchViewModel? batch, List<(string Field, string Message)> errors)
    {
        if (batch is null)
        {
            return null;
        }

        if (batch.Quantity is null)
        {
            errors.Add(("yield.batch.quantity", "Give the batch's amount, or leave the batch out."));
            return null;
        }

        var quantity = QuantityRules.Check(batch.Quantity, "yield.batch.quantity", allowToTaste: false, errors);
        var unit = QuantityRules.Unit(batch.Unit, "yield.batch.unit", errors);
        var unitText = QuantityRules.Words(batch.UnitText, RecipeParseLengths.UnitText, "yield.batch.unitText", errors);

        return quantity is null ? null : new YieldBatch(quantity, unit, unitText);
    }

    /// <summary>
    /// Total time: the sum of the parts the author entered, or null when they entered none (PC-122). A part left
    /// out adds nothing, exactly as a part entered as 0 does — the author has said nothing about it, and the sum of
    /// what they did say is the honest figure. Computed here, on the server, so the page, the SSR render, the
    /// structured data and the apps cannot disagree about it (<c>.claude/rules/frontend.md</c>).
    /// </summary>
    public static int? TotalMinutes(int? prepMinutes, int? cookMinutes, int? restMinutes) =>
        prepMinutes is null && cookMinutes is null && restMinutes is null
            ? null
            : (prepMinutes ?? 0) + (cookMinutes ?? 0) + (restMinutes ?? 0);

    private static int? Minutes(int? minutes, string field, List<(string Field, string Message)> errors)
    {
        if (minutes is < 0 or > RecipeFactLimits.MaxMinutes)
        {
            errors.Add((field,
                $"Give a whole number of minutes from 0 to {RecipeFactLimits.MaxMinutes} (30 days)."));
        }

        return minutes;
    }
}
