using PantryCooks.Recipes.Domain.Managers.Recipes;

namespace PantryCooks.Recipes.Domain.Managers.Scaling;

/// <summary>The serving counts a recipe may be scaled to (RP.2.1, PC-231).</summary>
public static class ScalingLimits
{
    public const int MinServings = 1;

    public const int MaxServings = 100;
}

/// <summary>What became of one ingredient line on a scaled read (RP.2.1).</summary>
public static class ScaledLineStates
{
    /// <summary>Its measure was scaled and rounded: <c>amount</c> and <c>rest</c> are what a cook reads.</summary>
    public const string Scaled = "scaled";

    /// <summary>It has nothing to scale — no amount, or "to taste" — so its text is right at any count.</summary>
    public const string AsWritten = "as-written";

    /// <summary>
    /// It has an amount that was not scaled, and its text is shown as written: a page says so, so a cook adjusts it
    /// themselves. Its parse is waiting for a person (PC-145), it begins with no measure the grammar can read, it holds
    /// two ("1 cup plus 2 tbsp"), a person's reading differs from its text, or its amount is a pinch, a dash, a splash
    /// or a handful (PC-228).
    /// </summary>
    public const string NotScaled = "not-scaled";
}

/// <summary>What a scaled amount wants a cook to know (RP.2.1, PC-227).</summary>
public static class ScaledLineNotes
{
    /// <summary>The amount shown is more than 10% from the exact one: "about ½ egg".</summary>
    public const string About = "about";

    /// <summary>The exact amount was below the unit's smallest step and was raised to it: "⅛ tsp" for less.</summary>
    public const string Smallest = "smallest";

    /// <summary>A count of cans, jars or packages that is not whole: part of one is used, and its size never scales.</summary>
    public const string PartOfPackage = "part-of-package";

    /// <summary>
    /// A weighed ingredient Catalog has no density for, shown by volume in metric rather than weighed (RP.2.2): "no
    /// weight known".
    /// </summary>
    public const string NoWeight = "no-weight";

    /// <summary>
    /// An ingredient a recipe measures by the cup that Catalog has no density for, kept as a weight in US units (RP.2.2):
    /// "no volume known".
    /// </summary>
    public const string NoVolume = "no-volume";
}

/// <summary>
/// Which measuring system a read's amounts are in (RP.2.2, CK-02): the one the recipe is written in, and the one the
/// read asked for. Present on every read.
/// </summary>
/// <param name="Written">
/// The system most of the recipe's measured lines are in — <c>us</c> or <c>metric</c> — read from its trusted lines;
/// <c>us</c> when they say neither (spoons and counts belong to both).
/// </param>
/// <param name="Asked">The system the read asked for, or null when it asked for none and every line is as written.</param>
/// <param name="Conversions">The conversion rules' version — <c>units-v1</c> — that converted every amount.</param>
public sealed record RecipeUnitsServiceModel(string Written, string? Asked, string Conversions);

/// <summary>
/// How a read was scaled (RP.2.1, CK-01): to how many servings, from how many, by what factor and by which rounding
/// table. Present only when the read asked for a serving count and the recipe says how many it serves.
/// </summary>
/// <param name="Servings">The serving count asked for.</param>
/// <param name="RecipeServings">How many the recipe serves as written.</param>
/// <param name="Factor">The one asked for over the one written, in lowest terms: 6 servings of a 4 is 3 over 2.</param>
/// <param name="Rounding">The rounding table's version — <c>kitchen-v2</c> — that rounded every amount.</param>
public sealed record RecipeScalingServiceModel(
    int Servings, int RecipeServings, RecipeRationalServiceModel Factor, string Rounding);

/// <summary>
/// One ingredient line at the serving count asked for (RP.2.1). The author's <c>text</c> beside it is never changed;
/// this is the line as a cook reads it scaled, written on the server so every client shows the same figure.
/// </summary>
/// <param name="State">One of <see cref="ScaledLineStates"/>.</param>
/// <param name="Amount">
/// The scaled measure as a cook reads it — "6 oz", "1/2", "3 cans (15 oz each)" — when <c>scaled</c>; null otherwise.
/// </param>
/// <param name="Rest">
/// The rest of the author's line after the measure, word for word but for the counted word's number — "red onions,
/// cut into wedges" — when <c>scaled</c>; null otherwise, when the author's <c>text</c> is the whole line.
/// </param>
/// <param name="Quantity">The scaled amount in structure, when <c>scaled</c>.</param>
/// <param name="Unit">Catalog's unit key the amount is now in, or null for a count of things.</param>
/// <param name="Notes">Any of <see cref="ScaledLineNotes"/>; empty when there is nothing to add.</param>
public sealed record RecipeScaledLineServiceModel(
    string State,
    string? Amount,
    string? Rest,
    RecipeQuantityServiceModel? Quantity,
    string? Unit,
    IReadOnlyList<string> Notes);
