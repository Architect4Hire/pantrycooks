using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.Household.Domain.Managers.Households;

namespace PantryCooks.Household.Domain.Managers.MealPlans;

/// <summary>
/// One recipe planned into one meal of one day (MP-01, RP.5.8). The plan is the household's: everybody in it plans, and
/// nobody outside it is told the week exists.
/// </summary>
/// <remarks>
/// <para>
/// A row is one recipe in one cell of the week, not a cell: several recipes may share a meal — a main and a pudding —
/// and a meal nobody has planned has no row at all, so an empty week is an empty table. <see cref="Position"/> keeps
/// them in the order they were planned.
/// </para>
/// <para>
/// <b>The title and the slug are Recipes'.</b> They are what Recipes answered when the recipe was planned, exactly as a
/// shopping-list line keeps them (PC-415), so a planned meal names something a week later whatever has happened to
/// Search; they are never taken from a request. A rename keeps the old slug as a redirect, so the link still leads
/// there (<c>.claude/rules/recipes.md</c>).
/// </para>
/// </remarks>
public sealed class MealPlanSlot : IHouseholdOwned
{
    public Guid Id { get; set; }

    public Guid HouseholdId { get; set; }

    /// <summary>The day it is planned for. A date, not an instant: a plan is read in days, not hours.</summary>
    public DateOnly Date { get; set; }

    /// <summary>One of <see cref="MealPlanMeals"/>.</summary>
    public string Meal { get; set; } = string.Empty;

    public Guid RecipeId { get; set; }

    /// <summary>Its title as Recipes answered it when it was planned.</summary>
    public string RecipeTitle { get; set; } = string.Empty;

    /// <summary>Its slug then. An old slug still leads to the recipe.</summary>
    public string RecipeSlug { get; set; } = string.Empty;

    /// <summary>
    /// The serving count the cook's page was showing, or null for the recipe's own: what the week's shopping list will
    /// be built at (MP-02, RP.5.10).
    /// </summary>
    public int? Servings { get; set; }

    /// <summary><c>us</c> or <c>metric</c> as the page was showing, or null for as written. The same pair (PC-414).</summary>
    public string? Units { get; set; }

    /// <summary>Where it sits among the recipes of its meal, from 0.</summary>
    public int Position { get; set; }

    public DateTimeOffset AddedAt { get; set; }

    /// <summary>Who planned it, by the name they chose in this household (PC-410); cleared by their account's erasure.</summary>
    public Guid? AddedByAccountId { get; set; }
}

/// <summary>
/// That a household is not cooking a meal (MP-13, RP.5.9): eating out, or skipping it altogether. One row per cell of
/// the week, which the database holds to one.
/// </summary>
/// <remarks>
/// <para>
/// A marker is a fact about a <b>cell</b> — a day and a meal — where a <see cref="MealPlanSlot"/> is a recipe in one;
/// so it is its own row rather than a slot with no recipe, and nothing on a slot is nullable for its sake.
/// </para>
/// <para>
/// <b>A marked meal holds no recipes</b>, which is what makes "a marked slot adds nothing to a list" a fact about the
/// data rather than a rule the list builder must remember (MP-02): marking a meal that has one is refused, and planning
/// a recipe into a marked meal clears the marker and says so.
/// </para>
/// </remarks>
public sealed class MealPlanMarker : IHouseholdOwned
{
    public Guid Id { get; set; }

    public Guid HouseholdId { get; set; }

    public DateOnly Date { get; set; }

    /// <summary>One of <see cref="MealPlanMeals"/>.</summary>
    public string Meal { get; set; } = string.Empty;

    /// <summary>One of <see cref="MealMarkers"/>.</summary>
    public string Marker { get; set; } = string.Empty;

    public DateTimeOffset MarkedAt { get; set; }

    /// <summary>Who marked it, by the name they chose in this household (PC-410); cleared by their account's erasure.</summary>
    public Guid? MarkedByAccountId { get; set; }
}

/// <summary>What a household is doing instead of cooking a meal (MP-13, RP.5.9).</summary>
public static class MealMarkers
{
    /// <summary>Eating out, so the meal is had and nothing is bought for it.</summary>
    public const string EatingOut = "eating-out";

    /// <summary>Not eaten at home at all: skipped.</summary>
    public const string Skipped = "skipped";

    public static readonly IReadOnlyList<string> All = [EatingOut, Skipped];

    /// <summary>What each is called on screen. The server's words, as a meal's name is.</summary>
    public static string NameOf(string marker) => marker switch
    {
        EatingOut => "Eating out",
        Skipped => "Skipped",
        _ => marker,
    };

    /// <summary>The marker that word names, or null: a request never sets one this does not know.</summary>
    public static string? Parse(string? marker) =>
        All.FirstOrDefault(known => string.Equals(known, marker?.Trim(), StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// The meals of a day, in the order a day is read. The same closed list the funnel's <c>recipe_planned</c> names
/// (<c>AnalyticsChoices.MealSlots</c>), because they are the same four meals.
/// </summary>
public static class MealPlanMeals
{
    public const string Breakfast = "breakfast";

    public const string Lunch = "lunch";

    public const string Dinner = "dinner";

    public const string Snack = "snack";

    /// <summary>In the order a day is eaten, which is the order a day is drawn.</summary>
    public static readonly IReadOnlyList<string> All = [Breakfast, Lunch, Dinner, Snack];

    /// <summary>What each is called on screen. The server's words, as an aisle's name is (RP.5.4).</summary>
    public static string NameOf(string meal) => meal switch
    {
        Breakfast => "Breakfast",
        Lunch => "Lunch",
        Dinner => "Dinner",
        Snack => "Snack",
        _ => meal,
    };

    /// <summary>The meal that word names, or null: a request never chooses a meal this does not know.</summary>
    public static string? Parse(string? meal) =>
        All.FirstOrDefault(known => string.Equals(known, meal?.Trim(), StringComparison.OrdinalIgnoreCase));
}

public static class MealPlanLimits
{
    /// <summary>How many recipes one meal holds: a main, its sides and a pudding, and not a library.</summary>
    public const int MaxPerMeal = 6;

    /// <summary>
    /// How far either side of today a week may be planned. A year each way is more than any household plans ahead and
    /// keeps a mistyped year out of the table.
    /// </summary>
    public const int Weeks = 53;

    /// <summary>
    /// How many planned recipes one build of the week's list reads (MP-02, RP.5.10). More than any week a household
    /// cooks, and a bound on the reads one press makes of Recipes.
    /// </summary>
    public const int MaxRecipesInOneBuild = 40;

    public const int RecipeTitle = 200;

    public const int RecipeSlug = 200;

    /// <summary>The serving counts Recipes scales to (RP.2.1), so the plan refuses what the recipe would.</summary>
    public const int MinServings = 1;

    public const int MaxServings = 100;
}

internal sealed class MealPlanMarkerConfiguration : IEntityTypeConfiguration<MealPlanMarker>
{
    public void Configure(EntityTypeBuilder<MealPlanMarker> builder)
    {
        builder.ToTable("MealPlanMarkers");
        builder.HasKey(marker => marker.Id);
        builder.Property(marker => marker.Id).ValueGeneratedNever();
        builder.Property(marker => marker.Meal).HasMaxLength(20).IsRequired();
        builder.Property(marker => marker.Marker).HasMaxLength(20).IsRequired();

        builder.HasOne<HouseholdRoot>().WithMany().HasForeignKey(marker => marker.HouseholdId).OnDelete(DeleteBehavior.Cascade);

        // One marker to a cell, which is what makes setting one twice set one.
        builder.HasIndex(marker => new { marker.HouseholdId, marker.Date, marker.Meal }).IsUnique();

        builder.HasIndex(marker => marker.MarkedByAccountId);
    }
}

internal sealed class MealPlanSlotConfiguration : IEntityTypeConfiguration<MealPlanSlot>
{
    public void Configure(EntityTypeBuilder<MealPlanSlot> builder)
    {
        builder.ToTable("MealPlanSlots");
        builder.HasKey(slot => slot.Id);
        builder.Property(slot => slot.Id).ValueGeneratedNever();
        builder.Property(slot => slot.Meal).HasMaxLength(20).IsRequired();
        builder.Property(slot => slot.RecipeTitle).HasMaxLength(MealPlanLimits.RecipeTitle).IsRequired();
        builder.Property(slot => slot.RecipeSlug).HasMaxLength(MealPlanLimits.RecipeSlug).IsRequired();
        builder.Property(slot => slot.Units).HasMaxLength(10);

        builder.HasOne<HouseholdRoot>().WithMany().HasForeignKey(slot => slot.HouseholdId).OnDelete(DeleteBehavior.Cascade);

        // A week is read by its days, so the household and the date lead.
        builder.HasIndex(slot => new { slot.HouseholdId, slot.Date, slot.Meal, slot.Position });

        // One recipe is in one meal once: planning it twice plants nothing twice, in the database and not only above it.
        builder.HasIndex(slot => new { slot.HouseholdId, slot.Date, slot.Meal, slot.RecipeId }).IsUnique();

        builder.HasIndex(slot => slot.AddedByAccountId);
    }
}
