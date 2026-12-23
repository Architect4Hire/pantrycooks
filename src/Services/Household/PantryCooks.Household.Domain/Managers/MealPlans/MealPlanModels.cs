using System.Globalization;
using PantryCooks.BuildingBlocks.Problems;

namespace PantryCooks.Household.Domain.Managers.MealPlans;

/// <summary>
/// A recipe into one meal of one day (MP-01, RP.5.8). The day and the meal say where; the recipe is read from Recipes,
/// which is where its title, its slug and whether it is public at all come from.
/// </summary>
/// <param name="Date">The day, inside the week the route names.</param>
/// <param name="Meal">One of <see cref="MealPlanMeals"/>.</param>
/// <param name="RecipeId">The recipe.</param>
/// <param name="Servings">The serving count the cook's page was showing, or null for the recipe's own.</param>
/// <param name="Units"><c>us</c> or <c>metric</c> as the page was showing, or null for as written.</param>
public sealed record PlanRecipeViewModel(DateOnly? Date, string? Meal, Guid? RecipeId, int? Servings, string? Units);

/// <summary>Moves a planned recipe to another day or meal — the same week's, because the week is the route's.</summary>
public sealed record MovePlannedRecipeViewModel(DateOnly? Date, string? Meal);

/// <summary>
/// Marks a meal as one the household is not cooking (MP-13, RP.5.9), or clears the mark.
/// </summary>
/// <param name="Date">The day, inside the week the route names.</param>
/// <param name="Meal">One of <see cref="MealPlanMeals"/>.</param>
/// <param name="Marker">One of <see cref="MealMarkers"/>, or null to clear whatever is there.</param>
public sealed record MarkMealViewModel(DateOnly? Date, string? Meal, string? Marker);

/// <summary>
/// Builds the week's plan into one of the household's shopping lists (MP-02, RP.5.10). The week is the route's and the
/// household the caller's; the only choice is which list.
/// </summary>
/// <param name="ListId">The list it goes on, one of the household's own.</param>
public sealed record BuildListFromPlanViewModel(Guid? ListId);

/// <summary>What a week's plan put on a list (MP-02, RP.5.10).</summary>
/// <param name="Added">How many lines this build put on the list.</param>
/// <param name="AlreadyThere">
/// How many of the plan's lines were on the list already, from this build having been made before: what makes pressing
/// twice not double the list (PC-472).
/// </param>
/// <param name="Recipes">How many planned recipes it was built from.</param>
/// <param name="Warnings">
/// What the build cost: a recipe it could not read and so left out. Pressing again picks it up, because nothing of it
/// was written.
/// </param>
/// <param name="List">The list as it now reads, so a page draws one server answer.</param>
public sealed record BuiltFromPlanServiceModel(
    int Added,
    int AlreadyThere,
    int Recipes,
    IReadOnlyList<MealPlanWarningServiceModel> Warnings,
    ShoppingLists.ShoppingListServiceModel List);

/// <summary>What a write cost the cook, having been made anyway (<c>.claude/rules/api-contract.md</c>, "Shapes").</summary>
/// <param name="Path">The request field it is about.</param>
public sealed record MealPlanWarningServiceModel(string Path, string Message);

/// <summary>One recipe planned into a meal.</summary>
/// <param name="Id">Names it in a request, to move it or take it out.</param>
/// <param name="Servings">The count it is planned for, or null for the recipe's own.</param>
/// <param name="AddedBy">
/// Who planned it, by the name they chose in this household (PC-410); null where they have left or their account is
/// gone. Never an account id, which no answer carries.
/// </param>
public sealed record PlannedRecipeServiceModel(
    Guid Id, Guid RecipeId, string Title, string Slug, int? Servings, string? AddedBy);

/// <summary>
/// One meal of a planned day, whether or not anything is in it: the recipes planned into it, or the mark saying the
/// household is not cooking it (MP-13, RP.5.9). Never both — a marked meal holds no recipes.
/// </summary>
/// <param name="Meal">One of <see cref="MealPlanMeals"/>, which a request names it by.</param>
/// <param name="Name">What it is called on screen: the server's word, so no page keeps a list of them.</param>
/// <param name="Marker">One of <see cref="MealMarkers"/>, or null when the household is cooking it (or has not said).</param>
/// <param name="MarkerName">That marker in words — "Eating out" — or null, as the server's words throughout.</param>
/// <param name="MarkedBy">
/// Who marked it, by the name they chose in this household (PC-410); null where they have left, their account is gone,
/// or nothing is marked.
/// </param>
public sealed record MealPlanMealServiceModel(
    string Meal,
    string Name,
    IReadOnlyList<PlannedRecipeServiceModel> Recipes,
    string? Marker = null,
    string? MarkerName = null,
    string? MarkedBy = null);

/// <summary>
/// One day of the week, with its four meals in the order a day is eaten. The day's words are the server's, as an
/// aisle's name is: a browser formatting a date would read it in its own zone and could name the day before.
/// </summary>
/// <param name="Day">Short, as a week is drawn: "Mon".</param>
/// <param name="DayName">In full, as it is read aloud: "Monday".</param>
/// <param name="DateLabel">The day of the month and its month: "29 December".</param>
public sealed record MealPlanDayServiceModel(
    DateOnly Date,
    string Day,
    string DayName,
    string DateLabel,
    IReadOnlyList<MealPlanMealServiceModel> Meals);

/// <summary>
/// One week of a household's plan (MP-01, RP.5.8): seven days, each with its four meals, drawn exactly as the server
/// answers them.
/// </summary>
/// <param name="WeekStart">The Monday the week begins on, which names it in every route.</param>
/// <param name="WeekEnd">Its Sunday.</param>
/// <param name="Label">The week as a cook reads it: "29 December – 4 January".</param>
/// <param name="PreviousWeekStart">The week before, or null at the earliest week a plan may be written for.</param>
/// <param name="NextWeekStart">The week after, or null at the latest.</param>
/// <param name="Planned">How many recipes are planned this week.</param>
/// <param name="Marked">How many of its meals are marked as ones the household is not cooking (MP-13, RP.5.9).</param>
/// <param name="MaxPerMeal">How many recipes one meal holds.</param>
public sealed record MealPlanWeekServiceModel(
    DateOnly WeekStart,
    DateOnly WeekEnd,
    string Label,
    DateOnly? PreviousWeekStart,
    DateOnly? NextWeekStart,
    int Planned,
    int Marked,
    int MaxPerMeal,
    IReadOnlyList<MealPlanDayServiceModel> Days);

/// <summary>
/// A recipe is now in one cell of the week: the answer to planning one and to moving one, which are the same fact
/// about the plan and cost the same thing (MP-13, RP.5.9).
/// </summary>
/// <param name="Slot">The recipe, where it now is.</param>
/// <param name="Week">The week as it now reads, so a page draws one server answer.</param>
/// <param name="Warnings">
/// What the write cost: today, only that it cleared the meal's mark (MP-13, RP.5.9). Empty otherwise, and empty on
/// every read.
/// </param>
public sealed record PlannedServiceModel(
    PlannedRecipeServiceModel Slot,
    MealPlanWeekServiceModel Week,
    IReadOnlyList<MealPlanWarningServiceModel> Warnings);

/// <summary>
/// A week of a plan, by the Monday it starts on (MP-01, RP.5.8). The page names the week it wants — it knows what day
/// it is where the cook is standing, and the household has no time zone of its own — and this refuses everything that
/// is not a Monday inside the years a plan may be written for.
/// </summary>
public static class MealPlanWeek
{
    /// <summary>How a week start is written in a route and in an answer.</summary>
    public const string Format = "yyyy-MM-dd";

    /// <summary>The Monday <paramref name="date"/> falls in.</summary>
    public static DateOnly StartOf(DateOnly date) => date.AddDays(-(((int)date.DayOfWeek + 6) % 7));

    /// <summary>
    /// The Monday that word names, or null: a date this cannot read and one that is not a Monday are refused the same
    /// way, because each is a request nobody should send. <b>Any</b> Monday may be read — a week planned two years ago
    /// is still the household's and must still be readable — and <see cref="Within"/> is what a write is held to.
    /// </summary>
    public static DateOnly? Parse(string? weekStart) =>
        DateOnly.TryParseExact(weekStart?.Trim(), Format, CultureInfo.InvariantCulture, DateTimeStyles.None, out var start)
        && start == StartOf(start)
            ? start
            : null;

    /// <summary>Whether a week may be planned into: within <see cref="MealPlanLimits.Weeks"/> either way.</summary>
    public static bool Within(DateOnly weekStart, DateOnly today)
    {
        var thisWeek = StartOf(today);
        return weekStart >= thisWeek.AddDays(-7 * MealPlanLimits.Weeks)
            && weekStart <= thisWeek.AddDays(7 * MealPlanLimits.Weeks);
    }

    /// <summary>Whether a day is inside the week the route named.</summary>
    public static bool Holds(DateOnly weekStart, DateOnly date) => date >= weekStart && date <= weekStart.AddDays(6);

    /// <summary>"29 December – 4 January": the week as it is read, the year said only when it is not this one.</summary>
    public static string LabelFor(DateOnly weekStart, DateOnly today)
    {
        var end = weekStart.AddDays(6);
        var year = weekStart.Year == today.Year && end.Year == today.Year ? string.Empty : $" {end.Year}";
        return $"{DayLabel(weekStart)} – {DayLabel(end)}{year}";
    }

    /// <summary>"29 December".</summary>
    public static string DayLabel(DateOnly date) => date.ToString("d MMMM", CultureInfo.InvariantCulture);

    /// <summary>"Mon".</summary>
    public static string ShortDay(DateOnly date) => date.ToString("ddd", CultureInfo.InvariantCulture);

    /// <summary>"Monday".</summary>
    public static string LongDay(DateOnly date) => date.ToString("dddd", CultureInfo.InvariantCulture);
}

public static class MealPlanErrorCodes
{
    /// <summary>The week, the day, the meal, the recipe or the serving count: the field says which.</summary>
    public const string Invalid = "household.meal_plan.invalid";

    /// <summary>Nothing of the household's plan has that id. A recipe somebody else took out looks the same.</summary>
    public const string NotFound = "household.meal_plan.not_found";

    /// <summary>That meal holds as many recipes as it may.</summary>
    public const string MealFull = "household.meal_plan.meal_full.unprocessable";

    /// <summary>
    /// A recipe is planned for that meal, so it is not one the household is skipping (MP-13, RP.5.9): taking the
    /// recipe out is the cook's own hand, never a marker's.
    /// </summary>
    public const string MealPlanned = "household.meal_plan.meal_planned.unprocessable";

    /// <summary>
    /// A published recipe with that id is not there: never one, or not public any more, or an account's own private
    /// copy, which all answer alike. The same code a shopping list answers, because it is the same fact.
    /// </summary>
    public const string RecipeNotFound = ShoppingLists.ShoppingListErrorCodes.RecipeNotFound;

    /// <summary>Recipes did not answer. Nothing was written; the same request may succeed.</summary>
    public const string RecipesUnavailable = ShoppingLists.ShoppingListErrorCodes.RecipesUnavailable;

    /// <summary>
    /// Not one of the week's planned recipes could be read, so there was nothing to build with (MP-02, RP.5.10).
    /// Nothing was written and the same request may succeed.
    /// </summary>
    public const string NothingToBuildWith = "household.meal_plan.recipes_unavailable";
}
