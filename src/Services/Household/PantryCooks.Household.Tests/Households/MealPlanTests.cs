using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Household.Domain;
using PantryCooks.Household.Domain.Facade;
using PantryCooks.Household.Domain.Gateways.Recipes;
using PantryCooks.Household.Domain.Managers.Households;
using PantryCooks.Household.Domain.Managers.MealPlans;
using PantryCooks.Household.Domain.Managers.Realtime;
using PantryCooks.Household.Domain.Managers.ShoppingLists;
using PantryCooks.Household.Tests.Support;
using PantryCooks.Recipes.Contracts;
using static PantryCooks.Household.Tests.Support.HouseholdHost;

namespace PantryCooks.Household.Tests.Households;

/// <summary>
/// The household's weekly meal plan (MP-01, RP.5.8): breakfast, lunch, dinner and snack for every day of a week, the
/// recipes planned into them, and the household the whole of it belongs to.
/// </summary>
public sealed class MealPlanTests : IAsyncLifetime
{
    private static readonly CancellationToken None = CancellationToken.None;

    private readonly Guid robert = Guid.CreateVersion7();
    private readonly Guid sam = Guid.CreateVersion7();
    private readonly Guid alex = Guid.CreateVersion7();

    private HouseholdHost host = null!;
    private string slug = null!;

    /// <summary>The Monday of the week the test clock is in.</summary>
    private DateOnly Monday => MealPlanWeek.StartOf(DateOnly.FromDateTime(host.Host.Clock.UtcNow.UtcDateTime));

    private string Week => Monday.ToString(MealPlanWeek.Format);

    public async ValueTask InitializeAsync()
    {
        host = await CreateAsync();
        slug = await host.SharedAsync(robert);
        await host.JoinedAsync(robert, slug, sam, "Sam");
    }

    public async ValueTask DisposeAsync() => await host.DisposeAsync();

    private Task<OperationResult<T>> In<T>(Guid account, string household, Func<IMealPlanFacade, Task<OperationResult<T>>> call) =>
        host.InAsync(account, household, provider => call(provider.GetRequiredService<IMealPlanFacade>()));

    private Task<OperationResult<MealPlanWeekServiceModel>> ReadAsync(Guid account, string household) =>
        WeekAsync(account, household, Week);

    private Task<OperationResult<MealPlanWeekServiceModel>> WeekAsync(Guid account, string household, string? week) =>
        In(account, household, plans => plans.WeekAsync(week, None));

    private async Task<OperationResult<PlannedServiceModel>> PlanAsync(
        Guid account,
        string household,
        DateOnly? date,
        string? meal,
        Guid? recipeId,
        int? servings = null,
        string? units = null,
        string? key = null,
        string? week = null) =>
        (await host.AsAsync(account, async provider =>
        {
            var entered = await provider.GetRequiredService<IHouseholdAccessFacade>().EnterAsync(household, None);
            if (!entered.Succeeded)
            {
                return new IdempotentOutcomeOf(entered.Error!);
            }

            var planned = await provider.GetRequiredService<IMealPlanFacade>().PlanAsync(
                week ?? Week, new PlanRecipeViewModel(date, meal, recipeId, servings, units), key, None);
            return new IdempotentOutcomeOf(planned.Result, planned.Replayed);
        })).Result;

    private async Task<bool> ReplayedAsync(
        Guid account, DateOnly date, string meal, Guid recipeId, string key) =>
        (await host.AsAsync(account, async provider =>
        {
            Assert.True((await provider.GetRequiredService<IHouseholdAccessFacade>().EnterAsync(slug, None)).Succeeded);
            var planned = await provider.GetRequiredService<IMealPlanFacade>().PlanAsync(
                Week, new PlanRecipeViewModel(date, meal, recipeId, null, null), key, None);
            Assert.True(planned.Result.Succeeded, planned.Result.Error?.Code);
            return planned.Replayed;
        }));

    private Task<OperationResult<PlannedServiceModel>> MoveAsync(
        Guid account, string household, Guid slotId, DateOnly? date, string? meal) =>
        In(account, household, plans => plans.MoveAsync(Week, slotId, new MovePlannedRecipeViewModel(date, meal), None));

    private Task<OperationResult<MealPlanWeekServiceModel>> MarkAsync(
        Guid account, string household, DateOnly? date, string? meal, string? marker) =>
        In(account, household, plans => plans.MarkAsync(Week, new MarkMealViewModel(date, meal, marker), None));

    /// <summary>Builds the week into a list, as a press of the button does. Answers the build and whether it replayed.</summary>
    private async Task<(OperationResult<BuiltFromPlanServiceModel> Result, bool Replayed)> BuildAsync(
        Guid account, string household, Guid? listId, string? key = null, string? week = null) =>
        await host.AsAsync(account, async provider =>
        {
            var entered = await provider.GetRequiredService<IHouseholdAccessFacade>().EnterAsync(household, None);
            if (!entered.Succeeded)
            {
                return (OperationResult<BuiltFromPlanServiceModel>.Failure(entered.Error!), false);
            }

            var built = await provider.GetRequiredService<IMealPlanFacade>().BuildListAsync(
                week ?? Week, new BuildListFromPlanViewModel(listId), key, None);
            return (built.Result, built.Replayed);
        });

    /// <summary>The household's first list, made the first time anybody asks for its lists.</summary>
    private async Task<Guid> ListAsync(Guid account, string household) =>
        Succeeded(await host.InAsync(account, household, provider =>
            provider.GetRequiredService<IShoppingListFacade>().ListsAsync(None))).Lists[0].Id;

    private async Task<ShoppingListServiceModel> ReadListAsync(Guid account, string household, Guid listId) =>
        Succeeded(await host.InAsync(account, household, provider =>
            provider.GetRequiredService<IShoppingListFacade>().GetAsync(listId, None)));

    private Task<OperationResult> RemoveAsync(Guid account, string household, Guid slotId) =>
        host.InAsync(account, household, provider =>
            provider.GetRequiredService<IMealPlanFacade>().RemoveAsync(Week, slotId, None));

    private RecipeShoppingV1 Tikka() =>
        host.Recipes.Publish("Chicken tikka masala", FakeRecipes.Line("2 onions", "2", "Onion"));

    private RecipeShoppingV1 Gnocchi() =>
        host.Recipes.Publish("Sheet-pan gnocchi", FakeRecipes.Line("500 g gnocchi", "500 g", "Gnocchi", unit: "g"));

    private static MealPlanMealServiceModel MealOf(MealPlanWeekServiceModel week, DateOnly date, string meal) =>
        week.Days.Single(day => day.Date == date).Meals.Single(row => row.Meal == meal);

    [Fact]
    public async Task A_week_nobody_has_planned_reads_as_seven_days_of_four_empty_meals()
    {
        var week = Succeeded(await ReadAsync(robert, slug));

        Assert.Equal(Monday, week.WeekStart);
        Assert.Equal(Monday.AddDays(6), week.WeekEnd);
        Assert.Equal(0, week.Planned);
        Assert.Equal(MealPlanLimits.MaxPerMeal, week.MaxPerMeal);

        // Seven days in order, each saying its own words, so no page formats a date.
        Assert.Equal([.. Enumerable.Range(0, 7).Select(offset => Monday.AddDays(offset))], week.Days.Select(day => day.Date));
        Assert.Equal(["Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun"], week.Days.Select(day => day.Day));
        Assert.Equal("Monday", week.Days[0].DayName);
        Assert.Equal(MealPlanWeek.DayLabel(Monday), week.Days[0].DateLabel);

        Assert.All(week.Days, day =>
        {
            Assert.Equal(["breakfast", "lunch", "dinner", "snack"], day.Meals.Select(meal => meal.Meal));
            Assert.Equal(["Breakfast", "Lunch", "Dinner", "Snack"], day.Meals.Select(meal => meal.Name));
            Assert.All(day.Meals, meal => Assert.Empty(meal.Recipes));
        });

        // And the weeks either side, so the page does no date arithmetic to walk through the plan.
        Assert.Equal(Monday.AddDays(-7), week.PreviousWeekStart);
        Assert.Equal(Monday.AddDays(7), week.NextWeekStart);
    }

    [Fact]
    public async Task A_recipe_is_planned_into_a_meal_with_the_title_and_slug_recipes_answered()
    {
        var recipe = Tikka();

        var planned = Succeeded(await PlanAsync(robert, slug, Monday, MealPlanMeals.Dinner, recipe.RecipeId, servings: 6, units: "metric"));

        Assert.Equal(recipe.RecipeId, planned.Slot.RecipeId);
        Assert.Equal("Chicken tikka masala", planned.Slot.Title);
        Assert.Equal("chicken-tikka-masala", planned.Slot.Slug);
        Assert.Equal(6, planned.Slot.Servings);
        Assert.Equal("Robert", planned.Slot.AddedBy);
        Assert.Equal(1, planned.Week.Planned);
        Assert.Equal([planned.Slot.Id], MealOf(planned.Week, Monday, MealPlanMeals.Dinner).Recipes.Select(row => row.Id));

        // Read from Recipes at the count and in the system the cook's page was showing (PC-414), and nowhere else.
        Assert.Equal([(recipe.RecipeId, 6, "metric")], host.Recipes.Reads);

        // And it is there on the next read, for everybody in the household.
        Assert.Single(MealOf(Succeeded(await ReadAsync(sam, slug)), Monday, MealPlanMeals.Dinner).Recipes);
    }

    [Fact]
    public async Task A_recipe_that_is_not_public_is_refused_and_nothing_is_planned()
    {
        Refused(await PlanAsync(robert, slug, Monday, MealPlanMeals.Dinner, Guid.CreateVersion7()), MealPlanErrorCodes.RecipeNotFound);

        Assert.Equal(0, Succeeded(await ReadAsync(robert, slug)).Planned);
    }

    [Fact]
    public async Task Recipes_not_answering_plans_nothing_and_says_so()
    {
        var recipe = Tikka();
        host.Recipes.Next = RecipeReadStatus.Unavailable;

        Refused(await PlanAsync(robert, slug, Monday, MealPlanMeals.Dinner, recipe.RecipeId), MealPlanErrorCodes.RecipesUnavailable);

        host.Recipes.Next = null;
        Assert.Equal(0, Succeeded(await ReadAsync(robert, slug)).Planned);
    }

    [Theory]
    [InlineData("2026-12-01")] // A Tuesday.
    [InlineData("2026-12-06")] // A Sunday.
    [InlineData("not-a-date")]
    [InlineData("")]
    [InlineData(null)]
    public async Task A_week_that_does_not_start_on_a_monday_is_refused(string? weekStart)
    {
        var refused = Refused(await WeekAsync(robert, slug, weekStart), MealPlanErrorCodes.Invalid, "weekStart");

        Assert.Contains("Monday", refused.FieldErrors["weekStart"][0], StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_week_years_away_may_be_read_but_not_planned_into()
    {
        const string far = "2046-11-26"; // A Monday, twenty years away.

        // Read, so a week planned long ago stays readable however long it has been.
        var week = Succeeded(await WeekAsync(robert, slug, far));
        Assert.Equal(new DateOnly(2046, 11, 26), week.WeekStart);
        Assert.Equal(0, week.Planned);

        // The weeks either side of it are not offered, because neither may be planned into.
        Assert.Null(week.PreviousWeekStart);
        Assert.Null(week.NextWeekStart);

        // Planned into, refused: that is not a week anybody is cooking.
        var refused = Refused(
            await PlanAsync(robert, slug, new DateOnly(2046, 11, 26), MealPlanMeals.Dinner, Tikka().RecipeId, week: far),
            MealPlanErrorCodes.Invalid,
            "weekStart");
        Assert.Contains("within a year", refused.FieldErrors["weekStart"][0], StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_day_outside_the_week_and_a_meal_nobody_eats_are_each_refused_by_name()
    {
        var recipe = Tikka();

        Refused(await PlanAsync(robert, slug, Monday.AddDays(7), MealPlanMeals.Dinner, recipe.RecipeId), MealPlanErrorCodes.Invalid, "date");
        Refused(await PlanAsync(robert, slug, Monday, "elevenses", recipe.RecipeId), MealPlanErrorCodes.Invalid, "meal");
        Refused(await PlanAsync(robert, slug, Monday, MealPlanMeals.Dinner, Guid.Empty), MealPlanErrorCodes.Invalid, "recipeId");
        Refused(
            await PlanAsync(robert, slug, Monday, MealPlanMeals.Dinner, recipe.RecipeId, servings: 0),
            MealPlanErrorCodes.Invalid,
            "servings");

        // Nothing was read of Recipes for any of them: the request was wrong before the recipe mattered.
        Assert.Empty(host.Recipes.Reads);
    }

    [Fact]
    public async Task Planning_one_recipe_into_one_meal_twice_plans_one_dinner()
    {
        var recipe = Tikka();
        var first = Succeeded(await PlanAsync(robert, slug, Monday, MealPlanMeals.Dinner, recipe.RecipeId));

        // A second press, by the same cook and by another, with no idempotency key at all.
        var again = Succeeded(await PlanAsync(robert, slug, Monday, MealPlanMeals.Dinner, recipe.RecipeId));
        var bySam = Succeeded(await PlanAsync(sam, slug, Monday, MealPlanMeals.Dinner, recipe.RecipeId));

        Assert.Equal(first.Slot.Id, again.Slot.Id);
        Assert.Equal(first.Slot.Id, bySam.Slot.Id);
        Assert.Equal("Robert", bySam.Slot.AddedBy);
        Assert.Equal(1, bySam.Week.Planned);
    }

    [Fact]
    public async Task A_retry_with_the_same_key_is_a_replay_and_plans_nothing_more()
    {
        var recipe = Tikka();
        const string key = "0199b0d0-1111-7000-8000-00000000abcd";

        Assert.False(await ReplayedAsync(robert, Monday, MealPlanMeals.Dinner, recipe.RecipeId, key));
        Assert.True(await ReplayedAsync(robert, Monday, MealPlanMeals.Dinner, recipe.RecipeId, key));

        Assert.Equal(1, Succeeded(await ReadAsync(robert, slug)).Planned);

        // A replay tells the household nothing: it was told the first time, and nothing has changed since.
        Assert.Single(host.Live.Told, told => told.Notice.Change == HouseholdChangeKinds.Plan);
    }

    [Fact]
    public async Task A_meal_holds_as_many_recipes_as_it_may_and_says_so()
    {
        for (var at = 0; at < MealPlanLimits.MaxPerMeal; at++)
        {
            Succeeded(await PlanAsync(robert, slug, Monday, MealPlanMeals.Dinner, host.Recipes.Publish($"Dinner {at}").RecipeId));
        }

        Refused(await PlanAsync(robert, slug, Monday, MealPlanMeals.Dinner, Gnocchi().RecipeId), MealPlanErrorCodes.MealFull);

        // The same recipe into another meal of the same day is fine: it is that meal that was full.
        Succeeded(await PlanAsync(robert, slug, Monday, MealPlanMeals.Lunch, Gnocchi().RecipeId));
    }

    [Fact]
    public async Task A_planned_recipe_moves_to_another_day_and_meal()
    {
        var planned = Succeeded(await PlanAsync(robert, slug, Monday, MealPlanMeals.Dinner, Tikka().RecipeId));

        var moved = Succeeded(await MoveAsync(sam, slug, planned.Slot.Id, Monday.AddDays(2), MealPlanMeals.Lunch));
        var week = moved.Week;

        Assert.Equal(planned.Slot.Id, moved.Slot.Id);
        Assert.Empty(moved.Warnings);
        Assert.Empty(MealOf(week, Monday, MealPlanMeals.Dinner).Recipes);
        Assert.Equal([planned.Slot.Id], MealOf(week, Monday.AddDays(2), MealPlanMeals.Lunch).Recipes.Select(row => row.Id));

        // Who planned it is who planned it: moving a meal is not planning it again.
        Assert.Equal("Robert", MealOf(week, Monday.AddDays(2), MealPlanMeals.Lunch).Recipes[0].AddedBy);
    }

    [Fact]
    public async Task Moving_to_a_full_meal_is_refused_and_moving_where_it_already_is_changes_nothing()
    {
        var planned = Succeeded(await PlanAsync(robert, slug, Monday, MealPlanMeals.Dinner, Tikka().RecipeId));
        for (var at = 0; at < MealPlanLimits.MaxPerMeal; at++)
        {
            Succeeded(await PlanAsync(robert, slug, Monday, MealPlanMeals.Lunch, host.Recipes.Publish($"Lunch {at}").RecipeId));
        }

        Refused(await MoveAsync(robert, slug, planned.Slot.Id, Monday, MealPlanMeals.Lunch), MealPlanErrorCodes.MealFull);

        var back = Succeeded(await MoveAsync(robert, slug, planned.Slot.Id, Monday, MealPlanMeals.Dinner));
        Assert.Equal(
            [planned.Slot.Id], MealOf(back.Week, Monday, MealPlanMeals.Dinner).Recipes.Select(row => row.Id));
    }

    [Fact]
    public async Task Taking_a_recipe_out_twice_takes_it_out_once_and_then_says_there_is_nothing_there()
    {
        var planned = Succeeded(await PlanAsync(robert, slug, Monday, MealPlanMeals.Dinner, Tikka().RecipeId));

        Assert.True((await RemoveAsync(sam, slug, planned.Slot.Id)).Succeeded);
        Refused(await RemoveAsync(sam, slug, planned.Slot.Id), MealPlanErrorCodes.NotFound);
        Refused(await MoveAsync(sam, slug, planned.Slot.Id, Monday, MealPlanMeals.Lunch), MealPlanErrorCodes.NotFound);

        Assert.Equal(0, Succeeded(await ReadAsync(robert, slug)).Planned);
    }

    [Fact]
    public async Task One_households_plan_is_not_another_households()
    {
        var theirs = await host.SharedAsync(alex, "The Other House", "Alex");
        var planned = Succeeded(await PlanAsync(robert, slug, Monday, MealPlanMeals.Dinner, Tikka().RecipeId));

        // Alex is in no household of Robert's, so Robert's week is not there at all.
        Refused(await ReadAsync(alex, slug), HouseholdErrorCodes.NotFound);
        Refused(await RemoveAsync(alex, slug, planned.Slot.Id), HouseholdErrorCodes.NotFound);

        // And inside their own household, the slot Robert planned is nothing: not refused for being somebody else's,
        // which would say it exists, but absent.
        Assert.Equal(0, Succeeded(await ReadAsync(alex, theirs)).Planned);
        Refused(await RemoveAsync(alex, theirs, planned.Slot.Id), MealPlanErrorCodes.NotFound);
        Refused(await MoveAsync(alex, theirs, planned.Slot.Id, Monday, MealPlanMeals.Lunch), MealPlanErrorCodes.NotFound);

        // Robert's is untouched.
        Assert.Equal(1, Succeeded(await ReadAsync(robert, slug)).Planned);
    }

    [Fact]
    public async Task A_week_is_only_ever_the_week_the_route_named()
    {
        var planned = Succeeded(await PlanAsync(robert, slug, Monday, MealPlanMeals.Dinner, Tikka().RecipeId));
        var next = Monday.AddDays(7).ToString(MealPlanWeek.Format);

        // Next week is empty, and nothing of this week's may be moved or taken out through next week's route.
        Assert.Equal(0, Succeeded(await WeekAsync(robert, slug, next)).Planned);
        Refused(
            await host.InAsync(robert, slug, provider => provider.GetRequiredService<IMealPlanFacade>()
                .RemoveAsync(next, planned.Slot.Id, None)),
            MealPlanErrorCodes.NotFound);
    }

    [Fact]
    public async Task The_households_open_pages_are_told_only_about_a_change_that_was_made()
    {
        var planned = Succeeded(await PlanAsync(robert, slug, Monday, MealPlanMeals.Dinner, Tikka().RecipeId));
        Refused(await PlanAsync(robert, slug, Monday, MealPlanMeals.Dinner, Guid.CreateVersion7()), MealPlanErrorCodes.RecipeNotFound);
        Succeeded(await MoveAsync(sam, slug, planned.Slot.Id, Monday.AddDays(1), MealPlanMeals.Lunch));
        Assert.True((await RemoveAsync(sam, slug, planned.Slot.Id)).Succeeded);
        Refused(await RemoveAsync(sam, slug, planned.Slot.Id), MealPlanErrorCodes.NotFound);

        var plans = host.Live.Told.Where(told => told.Notice.Change == HouseholdChangeKinds.Plan).ToList();

        // Three writes, three notices; the two refusals said nothing.
        Assert.Equal(3, plans.Count);
        Assert.All(plans, told => Assert.Null(told.Notice.ListId));
        Assert.Equal(["Robert", "Sam", "Sam"], plans.Select(told => told.Notice.By));
    }

    [Fact]
    public async Task A_broken_transport_does_not_cost_a_planned_meal()
    {
        host.Live.Broken = true;

        var planned = Succeeded(await PlanAsync(robert, slug, Monday, MealPlanMeals.Dinner, Tikka().RecipeId));

        Assert.Equal([planned.Slot.Id], MealOf(Succeeded(await ReadAsync(sam, slug)), Monday, MealPlanMeals.Dinner).Recipes.Select(row => row.Id));
    }

    [Fact]
    public async Task A_deleted_account_keeps_the_plan_and_loses_who_planned_it()
    {
        var planned = Succeeded(await PlanAsync(sam, slug, Monday, MealPlanMeals.Dinner, Tikka().RecipeId));
        Assert.Equal("Sam", planned.Slot.AddedBy);

        Assert.Equal(DeliveryKind.Completed, (await host.DeletedAsync(sam)).Kind);

        var dinner = MealOf(Succeeded(await ReadAsync(robert, slug)), Monday, MealPlanMeals.Dinner).Recipes;
        Assert.Equal([planned.Slot.Id], dinner.Select(row => row.Id));
        Assert.Null(dinner[0].AddedBy);
        Assert.All(await host.RowsAsync<MealPlanSlot>(), slot => Assert.Null(slot.AddedByAccountId));
    }

    // --- Eating out and skipped (MP-13, RP.5.9) ----------------------------------------------------------------

    [Fact]
    public async Task A_meal_is_marked_as_one_the_household_is_not_cooking()
    {
        var week = Succeeded(await MarkAsync(robert, slug, Monday, MealPlanMeals.Dinner, MealMarkers.EatingOut));

        var dinner = MealOf(week, Monday, MealPlanMeals.Dinner);
        Assert.Equal(MealMarkers.EatingOut, dinner.Marker);
        Assert.Equal("Eating out", dinner.MarkerName);
        Assert.Equal("Robert", dinner.MarkedBy);
        Assert.Equal(1, week.Marked);

        // The mark is a fact about that one cell: every other meal of the week is as it was.
        Assert.Single(week.Days.SelectMany(day => day.Meals), meal => meal.Marker is not null);
        Assert.Null(MealOf(week, Monday, MealPlanMeals.Lunch).Marker);
        Assert.Null(MealOf(week, Monday.AddDays(1), MealPlanMeals.Dinner).Marker);

        // And everybody in the household reads it.
        Assert.Equal("Eating out", MealOf(Succeeded(await ReadAsync(sam, slug)), Monday, MealPlanMeals.Dinner).MarkerName);
    }

    [Fact]
    public async Task A_marked_meal_holds_no_recipes_and_so_adds_nothing_to_a_list()
    {
        var week = Succeeded(await MarkAsync(robert, slug, Monday, MealPlanMeals.Dinner, MealMarkers.Skipped));

        // The restriction, as a fact about the answer rather than a rule the list builder must remember: there is
        // nothing in a marked meal to buy for (MP-02, RP.5.10).
        Assert.Empty(MealOf(week, Monday, MealPlanMeals.Dinner).Recipes);
        Assert.Equal(0, week.Planned);
        Assert.DoesNotContain(
            week.Days.SelectMany(day => day.Meals), meal => meal.Marker is not null && meal.Recipes.Count > 0);
    }

    [Fact]
    public async Task Marking_a_meal_twice_marks_it_once_and_the_second_mark_replaces_the_first()
    {
        Succeeded(await MarkAsync(robert, slug, Monday, MealPlanMeals.Dinner, MealMarkers.EatingOut));
        var week = Succeeded(await MarkAsync(sam, slug, Monday, MealPlanMeals.Dinner, MealMarkers.Skipped));

        Assert.Equal(MealMarkers.Skipped, MealOf(week, Monday, MealPlanMeals.Dinner).Marker);
        Assert.Equal("Sam", MealOf(week, Monday, MealPlanMeals.Dinner).MarkedBy);
        Assert.Equal(1, week.Marked);
        Assert.Single(await host.RowsAsync<MealPlanMarker>());
    }

    [Fact]
    public async Task A_mark_is_cleared_by_sending_none_and_clearing_twice_changes_nothing()
    {
        Succeeded(await MarkAsync(robert, slug, Monday, MealPlanMeals.Dinner, MealMarkers.EatingOut));

        var week = Succeeded(await MarkAsync(sam, slug, Monday, MealPlanMeals.Dinner, null));
        Assert.Null(MealOf(week, Monday, MealPlanMeals.Dinner).Marker);
        Assert.Equal(0, week.Marked);

        // A meal that was not marked is a meal that is not marked.
        Assert.Equal(0, Succeeded(await MarkAsync(sam, slug, Monday, MealPlanMeals.Lunch, null)).Marked);
        Assert.Empty(await host.RowsAsync<MealPlanMarker>());
    }

    [Fact]
    public async Task A_meal_a_recipe_is_planned_for_is_not_marked_and_the_recipe_is_left_alone()
    {
        var planned = Succeeded(await PlanAsync(robert, slug, Monday, MealPlanMeals.Dinner, Tikka().RecipeId));

        Refused(
            await MarkAsync(robert, slug, Monday, MealPlanMeals.Dinner, MealMarkers.EatingOut),
            MealPlanErrorCodes.MealPlanned);

        // Nothing a cook planned is destroyed by a mark: the recipe is where it was, and nothing is marked.
        var week = Succeeded(await ReadAsync(robert, slug));
        Assert.Equal([planned.Slot.Id], MealOf(week, Monday, MealPlanMeals.Dinner).Recipes.Select(row => row.Id));
        Assert.Equal(0, week.Marked);

        // Taking it out first is what makes the mark possible, which is what the refusal says to do.
        Assert.True((await RemoveAsync(robert, slug, planned.Slot.Id)).Succeeded);
        Assert.Equal("Eating out", MealOf(
            Succeeded(await MarkAsync(robert, slug, Monday, MealPlanMeals.Dinner, MealMarkers.EatingOut)),
            Monday,
            MealPlanMeals.Dinner).MarkerName);
    }

    [Fact]
    public async Task Planning_a_recipe_into_a_marked_meal_clears_the_mark_and_says_so()
    {
        Succeeded(await MarkAsync(robert, slug, Monday, MealPlanMeals.Dinner, MealMarkers.EatingOut));

        var planned = Succeeded(await PlanAsync(sam, slug, Monday, MealPlanMeals.Dinner, Tikka().RecipeId));

        Assert.Null(MealOf(planned.Week, Monday, MealPlanMeals.Dinner).Marker);
        Assert.Equal(0, planned.Week.Marked);
        Assert.Equal(1, planned.Week.Planned);

        // What the write cost is said on the answer, against the field it is about (.claude/rules/api-contract.md).
        var warning = Assert.Single(planned.Warnings);
        Assert.Equal("meal", warning.Path);
        Assert.Contains("Eating out", warning.Message, StringComparison.Ordinal);
        Assert.Contains("Monday", warning.Message, StringComparison.Ordinal);

        // And a plan that cost nothing says nothing.
        Assert.Empty(Succeeded(await PlanAsync(sam, slug, Monday, MealPlanMeals.Lunch, Gnocchi().RecipeId)).Warnings);
    }

    [Fact]
    public async Task Moving_a_recipe_into_a_marked_meal_clears_that_mark_too()
    {
        var planned = Succeeded(await PlanAsync(robert, slug, Monday, MealPlanMeals.Dinner, Tikka().RecipeId));
        Succeeded(await MarkAsync(robert, slug, Monday.AddDays(2), MealPlanMeals.Lunch, MealMarkers.Skipped));

        var moved = Succeeded(await MoveAsync(sam, slug, planned.Slot.Id, Monday.AddDays(2), MealPlanMeals.Lunch));
        var week = moved.Week;

        Assert.Null(MealOf(week, Monday.AddDays(2), MealPlanMeals.Lunch).Marker);
        Assert.Equal([planned.Slot.Id], MealOf(week, Monday.AddDays(2), MealPlanMeals.Lunch).Recipes.Select(row => row.Id));
        Assert.Equal(0, week.Marked);

        // And the cook is told which mark the move took off, as planning tells them (PC-467).
        var warning = Assert.Single(moved.Warnings);
        Assert.Equal("meal", warning.Path);
        Assert.Contains("Skipped", warning.Message, StringComparison.Ordinal);
        Assert.Contains("Wednesday", warning.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("elevenses")]
    [InlineData("")]
    [InlineData("eating out")]
    public async Task A_mark_nobody_knows_is_refused_by_name(string marker)
    {
        Refused(
            await MarkAsync(robert, slug, Monday, MealPlanMeals.Dinner, marker), MealPlanErrorCodes.Invalid, "marker");

        // And so are the day and the meal it would have been about.
        Refused(
            await MarkAsync(robert, slug, Monday.AddDays(7), MealPlanMeals.Dinner, MealMarkers.EatingOut),
            MealPlanErrorCodes.Invalid,
            "date");
        Refused(
            await MarkAsync(robert, slug, Monday, "elevenses", MealMarkers.EatingOut),
            MealPlanErrorCodes.Invalid,
            "meal");
    }

    [Fact]
    public async Task One_households_marks_are_not_another_households()
    {
        var theirs = await host.SharedAsync(alex, "The Other House", "Alex");
        Succeeded(await MarkAsync(robert, slug, Monday, MealPlanMeals.Dinner, MealMarkers.EatingOut));

        // Alex is in no household of Robert's, and their own week knows nothing of his.
        Refused(await MarkAsync(alex, slug, Monday, MealPlanMeals.Dinner, MealMarkers.Skipped), HouseholdErrorCodes.NotFound);
        Assert.Equal(0, Succeeded(await ReadAsync(alex, theirs)).Marked);

        // Alex marking the same cell in their own household leaves Robert's exactly as it was.
        Succeeded(await MarkAsync(alex, theirs, Monday, MealPlanMeals.Dinner, MealMarkers.Skipped));
        Assert.Equal(MealMarkers.EatingOut, MealOf(Succeeded(await ReadAsync(robert, slug)), Monday, MealPlanMeals.Dinner).Marker);
        Assert.Equal(MealMarkers.Skipped, MealOf(Succeeded(await ReadAsync(alex, theirs)), Monday, MealPlanMeals.Dinner).Marker);
    }

    [Fact]
    public async Task The_households_open_pages_are_told_a_meal_was_marked()
    {
        Succeeded(await MarkAsync(sam, slug, Monday, MealPlanMeals.Dinner, MealMarkers.EatingOut));
        Refused(
            await MarkAsync(sam, slug, Monday, "elevenses", MealMarkers.EatingOut), MealPlanErrorCodes.Invalid, "meal");

        var plans = host.Live.Told.Where(told => told.Notice.Change == HouseholdChangeKinds.Plan).ToList();

        Assert.Single(plans);
        Assert.Equal("Sam", plans[0].Notice.By);
    }

    [Fact]
    public async Task A_deleted_account_keeps_the_mark_and_loses_who_made_it()
    {
        Succeeded(await MarkAsync(sam, slug, Monday, MealPlanMeals.Dinner, MealMarkers.EatingOut));
        Succeeded(await MarkAsync(robert, slug, Monday, MealPlanMeals.Lunch, MealMarkers.Skipped));

        Assert.Equal(DeliveryKind.Completed, (await host.DeletedAsync(sam)).Kind);

        var week = Succeeded(await ReadAsync(robert, slug));
        var dinner = MealOf(week, Monday, MealPlanMeals.Dinner);
        Assert.Equal(MealMarkers.EatingOut, dinner.Marker);
        Assert.Null(dinner.MarkedBy);

        // And only that account's name goes: the people still in the household are still named.
        Assert.Equal("Robert", MealOf(week, Monday, MealPlanMeals.Lunch).MarkedBy);
        Assert.Equal(2, week.Marked);
    }

    [Fact]
    public async Task A_marked_meal_never_holds_a_recipe_through_any_sequence_of_writes()
    {
        // The invariant the prompt's restriction rests on (PC-469), put to every write that could break it: whatever
        // order they come in, no cell of the week ends with both a recipe in it and a mark on it.
        var recipes = new[] { Tikka().RecipeId, Gnocchi().RecipeId };
        var days = new[] { Monday, Monday.AddDays(1) };
        var meals = new[] { MealPlanMeals.Breakfast, MealPlanMeals.Dinner };
        var slots = new List<Guid>();
        var random = new Random(5_9);

        for (var step = 0; step < 60; step++)
        {
            var day = days[random.Next(days.Length)];
            var meal = meals[random.Next(meals.Length)];

            switch (random.Next(5))
            {
                case 0:
                    var planned = await PlanAsync(robert, slug, day, meal, recipes[random.Next(recipes.Length)]);
                    if (planned.Succeeded)
                    {
                        slots.Add(planned.Value.Slot.Id);
                    }

                    break;
                case 1 when slots.Count > 0:
                    await MoveAsync(sam, slug, slots[random.Next(slots.Count)], day, meal);
                    break;
                case 2:
                    await MarkAsync(sam, slug, day, meal, MealMarkers.EatingOut);
                    break;
                case 3:
                    await MarkAsync(robert, slug, day, meal, MealMarkers.Skipped);
                    break;
                default:
                    if (slots.Count > 0)
                    {
                        var at = random.Next(slots.Count);
                        await RemoveAsync(robert, slug, slots[at]);
                        slots.RemoveAt(at);
                    }
                    else
                    {
                        await MarkAsync(robert, slug, day, meal, null);
                    }

                    break;
            }

            // Read from the rows themselves, not from the answer that was just drawn from them.
            var rows = await host.RowsAsync<MealPlanSlot>();
            var marks = await host.RowsAsync<MealPlanMarker>();
            Assert.DoesNotContain(
                marks, mark => rows.Exists(row => row.Date == mark.Date && row.Meal == mark.Meal));

            // And the week a cook reads says the same thing.
            var week = Succeeded(await ReadAsync(robert, slug));
            Assert.DoesNotContain(
                week.Days.SelectMany(each => each.Meals), each => each.Marker is not null && each.Recipes.Count > 0);
            Assert.Equal(marks.Count(mark => MealPlanWeek.Holds(Monday, mark.Date)), week.Marked);
        }
    }

    [Fact]
    public async Task A_mark_counts_in_its_own_week_and_no_other()
    {
        var sunday = Monday.AddDays(6);
        var nextMonday = Monday.AddDays(7);
        var next = nextMonday.ToString(MealPlanWeek.Format);

        Succeeded(await MarkAsync(robert, slug, sunday, MealPlanMeals.Dinner, MealMarkers.EatingOut));
        Succeeded(await host.InAsync(robert, slug, provider => provider.GetRequiredService<IMealPlanFacade>()
            .MarkAsync(next, new MarkMealViewModel(nextMonday, MealPlanMeals.Dinner, MealMarkers.Skipped), None)));

        // This week holds the Sunday and not the Monday after it.
        var week = Succeeded(await ReadAsync(robert, slug));
        Assert.Equal(1, week.Marked);
        Assert.Equal(MealMarkers.EatingOut, MealOf(week, sunday, MealPlanMeals.Dinner).Marker);

        // And next week holds its own.
        var after = Succeeded(await WeekAsync(robert, slug, next));
        Assert.Equal(1, after.Marked);
        Assert.Equal(MealMarkers.Skipped, MealOf(after, nextMonday, MealPlanMeals.Dinner).Marker);
    }

    [Fact]
    public async Task A_mark_is_kept_as_this_service_writes_it_whatever_case_it_was_sent_in()
    {
        var week = Succeeded(await MarkAsync(robert, slug, Monday, MealPlanMeals.Dinner, "EATING-OUT"));

        Assert.Equal(MealMarkers.EatingOut, MealOf(week, Monday, MealPlanMeals.Dinner).Marker);
        Assert.Equal(MealMarkers.EatingOut, Assert.Single(await host.RowsAsync<MealPlanMarker>()).Marker);
    }

    [Fact]
    public async Task Clearing_a_mark_outside_the_week_or_of_a_meal_nobody_eats_clears_nothing()
    {
        Succeeded(await MarkAsync(robert, slug, Monday, MealPlanMeals.Dinner, MealMarkers.EatingOut));

        Refused(await MarkAsync(robert, slug, Monday.AddDays(7), MealPlanMeals.Dinner, null), MealPlanErrorCodes.Invalid, "date");
        Refused(await MarkAsync(robert, slug, Monday, "elevenses", null), MealPlanErrorCodes.Invalid, "meal");

        Assert.Single(await host.RowsAsync<MealPlanMarker>());
    }

    [Fact]
    public async Task Another_households_clearing_leaves_this_households_mark_where_it_is()
    {
        var theirs = await host.SharedAsync(alex, "The Other House", "Alex");
        Succeeded(await MarkAsync(robert, slug, Monday, MealPlanMeals.Dinner, MealMarkers.EatingOut));

        // The same cell, cleared in another household: it is not this household's cell at all.
        Succeeded(await MarkAsync(alex, theirs, Monday, MealPlanMeals.Dinner, null));

        Assert.Equal(
            MealMarkers.EatingOut, MealOf(Succeeded(await ReadAsync(robert, slug)), Monday, MealPlanMeals.Dinner).Marker);
        Assert.Single(await host.RowsAsync<MealPlanMarker>());
    }

    [Fact]
    public async Task The_households_open_pages_are_told_a_mark_was_cleared_too()
    {
        Succeeded(await MarkAsync(robert, slug, Monday, MealPlanMeals.Dinner, MealMarkers.EatingOut));
        host.Live.Told.Clear();

        Succeeded(await MarkAsync(sam, slug, Monday, MealPlanMeals.Dinner, null));

        var told = Assert.Single(host.Live.Told, each => each.Notice.Change == HouseholdChangeKinds.Plan);
        Assert.Equal("Sam", told.Notice.By);
    }

    [Fact]
    public async Task A_replayed_plan_that_cleared_a_mark_says_the_same_thing_and_writes_nothing_more()
    {
        var recipe = Tikka();
        const string key = "0199b0d0-2222-7000-8000-00000000abcd";
        Succeeded(await MarkAsync(robert, slug, Monday, MealPlanMeals.Dinner, MealMarkers.EatingOut));

        var first = await host.AsAsync(robert, async provider =>
        {
            Assert.True((await provider.GetRequiredService<IHouseholdAccessFacade>().EnterAsync(slug, None)).Succeeded);
            return await provider.GetRequiredService<IMealPlanFacade>().PlanAsync(
                Week, new PlanRecipeViewModel(Monday, MealPlanMeals.Dinner, recipe.RecipeId, null, null), key, None);
        });
        var again = await host.AsAsync(robert, async provider =>
        {
            Assert.True((await provider.GetRequiredService<IHouseholdAccessFacade>().EnterAsync(slug, None)).Succeeded);
            return await provider.GetRequiredService<IMealPlanFacade>().PlanAsync(
                Week, new PlanRecipeViewModel(Monday, MealPlanMeals.Dinner, recipe.RecipeId, null, null), key, None);
        });

        Assert.False(first.Replayed);
        Assert.True(again.Replayed);
        Assert.Equal(
            Succeeded(first.Result).Warnings.Select(warning => warning.Message),
            Succeeded(again.Result).Warnings.Select(warning => warning.Message));
        Assert.Empty(await host.RowsAsync<MealPlanMarker>());
        Assert.Single(await host.RowsAsync<MealPlanSlot>());
    }

    // --- The week's list (MP-02, RP.5.10) ------------------------------------------------------------------------

    /// <summary>Plans <paramref name="recipes"/> recipes of <paramref name="lines"/> lines each across the week.</summary>
    private async Task PlanManyAsync(int recipes, int lines)
    {
        for (var at = 0; at < recipes; at++)
        {
            var recipe = host.Recipes.Publish(
                $"Dinner {at}",
                [.. Enumerable.Range(0, lines).Select(line => FakeRecipes.Line($"{line + 1} g thing {line}", $"{line + 1} g", $"Thing {at}-{line}", unit: "g"))]);
            Succeeded(await PlanAsync(
                robert, slug, Monday.AddDays(at % 7), MealPlanMeals.All[(at / 7) % MealPlanMeals.All.Count], recipe.RecipeId));
        }
    }

    /// <summary>A recipe whose lines a build can put on a list: one optional, which a build leaves off.</summary>
    private RecipeShoppingV1 Traybake() => host.Recipes.Publish(
        "Chicken traybake",
        FakeRecipes.Line("480 ml stock", "480 ml", "Stock", unit: "ml"),
        FakeRecipes.Line("2 onions", "2", "Onion", plainCount: true),
        FakeRecipes.Line("chives, to garnish", "1", "Chives", optional: true));

    [Fact]
    public async Task The_weeks_plan_is_built_into_a_list_as_the_lines_its_recipes_ask_for()
    {
        var listId = await ListAsync(robert, slug);
        var traybake = Traybake();
        Succeeded(await PlanAsync(robert, slug, Monday, MealPlanMeals.Dinner, traybake.RecipeId, servings: 6, units: "metric"));
        Succeeded(await PlanAsync(robert, slug, Monday.AddDays(2), MealPlanMeals.Lunch, Gnocchi().RecipeId));

        var built = Succeeded((await BuildAsync(robert, slug, listId)).Result);

        // Two recipes, and the optional line left off as a recipe's own page leaves it off (PC-417).
        Assert.Equal(2, built.Recipes);
        Assert.Equal(3, built.Added);
        Assert.Equal(0, built.AlreadyThere);
        Assert.Empty(built.Warnings);
        Assert.Equal(listId, built.List.Id);
        Assert.DoesNotContain(built.List.Lines, line => line.Label.Contains("hives", StringComparison.Ordinal));

        // Each line says the recipe it came from, so the list reads as RP.5.2's own adds do.
        Assert.Equal(["Chicken traybake", "Sheet-pan gnocchi"], built.List.Recipes.Select(recipe => recipe.Title).Order());

        // And Recipes was asked at the count and in the system each was planned at (PC-471).
        Assert.Contains((traybake.RecipeId, 6, "metric"), host.Recipes.Reads);
    }

    [Fact]
    public async Task Building_the_same_week_twice_does_not_double_the_list()
    {
        var listId = await ListAsync(robert, slug);
        Succeeded(await PlanAsync(robert, slug, Monday, MealPlanMeals.Dinner, Traybake().RecipeId));

        var first = Succeeded((await BuildAsync(robert, slug, listId)).Result);
        var again = Succeeded((await BuildAsync(sam, slug, listId)).Result);

        Assert.Equal(2, first.Added);
        Assert.Equal(0, again.Added);
        Assert.Equal(2, again.AlreadyThere);

        // The list holds one of each line, however many times the button was pressed, by whoever pressed it.
        Assert.Equal(2, again.List.Lines.Count);
        Assert.Equal(2, (await host.RowsAsync<ShoppingListLine>()).Count);

        // And a third press, after another recipe is planned, adds only what is new.
        Succeeded(await PlanAsync(robert, slug, Monday.AddDays(1), MealPlanMeals.Dinner, Gnocchi().RecipeId));
        var third = Succeeded((await BuildAsync(robert, slug, listId)).Result);
        Assert.Equal(1, third.Added);
        Assert.Equal(2, third.AlreadyThere);
        Assert.Equal(3, third.List.Lines.Count);
    }

    [Fact]
    public async Task A_retry_with_the_same_key_answers_the_first_build_and_writes_nothing_more()
    {
        var listId = await ListAsync(robert, slug);
        const string key = "0199b0d0-3333-7000-8000-00000000abcd";
        Succeeded(await PlanAsync(robert, slug, Monday, MealPlanMeals.Dinner, Traybake().RecipeId));

        var first = await BuildAsync(robert, slug, listId, key);
        var again = await BuildAsync(robert, slug, listId, key);

        Assert.False(first.Replayed);
        Assert.True(again.Replayed);
        Assert.Equal(Succeeded(first.Result).Added, Succeeded(again.Result).Added);
        Assert.Equal(2, (await host.RowsAsync<ShoppingListLine>()).Count);

        // One build is one funnel event and one notice; a replay is neither.
        Assert.Single(host.Live.Told, told => told.Notice.Change == HouseholdChangeKinds.List);
    }

    [Fact]
    public async Task One_recipe_planned_for_two_meals_buys_for_both()
    {
        var listId = await ListAsync(robert, slug);
        var traybake = Traybake();
        Succeeded(await PlanAsync(robert, slug, Monday, MealPlanMeals.Dinner, traybake.RecipeId));
        Succeeded(await PlanAsync(robert, slug, Monday.AddDays(3), MealPlanMeals.Lunch, traybake.RecipeId));

        var built = Succeeded((await BuildAsync(robert, slug, listId)).Result);

        // Two planned meals, so two lots of its lines — and the list adds them up into one thing to buy (RP.5.3).
        Assert.Equal(4, built.Added);
        var stock = Assert.Single(built.List.Items, item => item.Name == "Stock");
        Assert.Equal("960 ml", Assert.Single(stock.Entries).Amount);
        Assert.Equal(2, Assert.Single(stock.Entries).From.Count);

        // And pressing again still adds nothing.
        Assert.Equal(0, Succeeded((await BuildAsync(robert, slug, listId)).Result).Added);
    }

    [Fact]
    public async Task A_meal_the_household_is_not_cooking_puts_nothing_on_the_list()
    {
        var listId = await ListAsync(robert, slug);
        Succeeded(await PlanAsync(robert, slug, Monday, MealPlanMeals.Dinner, Traybake().RecipeId));
        Succeeded(await MarkAsync(robert, slug, Monday.AddDays(1), MealPlanMeals.Dinner, MealMarkers.EatingOut));
        Succeeded(await MarkAsync(robert, slug, Monday.AddDays(2), MealPlanMeals.Dinner, MealMarkers.Skipped));

        var built = Succeeded((await BuildAsync(robert, slug, listId)).Result);

        // The restriction, which holds because a marked meal has no recipes in it at all (PC-469).
        Assert.Equal(1, built.Recipes);
        Assert.Equal(2, built.Added);
    }

    [Fact]
    public async Task A_recipe_that_could_not_be_read_is_left_out_and_said_and_the_rest_still_reaches_the_list()
    {
        var listId = await ListAsync(robert, slug);
        var traybake = Traybake();
        var gnocchi = Gnocchi();
        Succeeded(await PlanAsync(robert, slug, Monday, MealPlanMeals.Dinner, traybake.RecipeId));
        Succeeded(await PlanAsync(robert, slug, Monday.AddDays(1), MealPlanMeals.Dinner, gnocchi.RecipeId));

        // Recipes has forgotten the second one by the time the list is built.
        host.Recipes.Unpublish(gnocchi.RecipeId);
        var built = Succeeded((await BuildAsync(robert, slug, listId)).Result);

        Assert.Equal(1, built.Recipes);
        Assert.Equal(2, built.Added);
        var warning = Assert.Single(built.Warnings);
        Assert.Equal("listId", warning.Path);
        Assert.Contains("Sheet-pan gnocchi", warning.Message, StringComparison.Ordinal);

        // Nothing of it was written, so a build once Recipes answers again picks it up.
        host.Recipes.Restore(gnocchi);
        var after = Succeeded((await BuildAsync(robert, slug, listId)).Result);
        Assert.Empty(after.Warnings);
        Assert.Equal(1, after.Added);
        Assert.Equal(2, after.AlreadyThere);
    }

    [Fact]
    public async Task A_week_whose_recipes_cannot_be_read_at_all_builds_nothing_and_says_so()
    {
        var listId = await ListAsync(robert, slug);
        Succeeded(await PlanAsync(robert, slug, Monday, MealPlanMeals.Dinner, Traybake().RecipeId));
        host.Recipes.Next = RecipeReadStatus.Unavailable;

        Refused((await BuildAsync(robert, slug, listId)).Result, MealPlanErrorCodes.NothingToBuildWith);

        host.Recipes.Next = null;
        Assert.Empty(await host.RowsAsync<ShoppingListLine>());
    }

    [Fact]
    public async Task A_week_with_nothing_planned_builds_nothing_and_is_not_a_refusal()
    {
        var listId = await ListAsync(robert, slug);

        var built = Succeeded((await BuildAsync(robert, slug, listId)).Result);

        Assert.Equal(0, built.Added);
        Assert.Equal(0, built.Recipes);
        Assert.Empty(built.List.Lines);
        Assert.Empty(host.Recipes.Reads);
    }

    [Fact]
    public async Task A_build_names_a_list_of_this_household_or_none_at_all()
    {
        var theirs = await host.SharedAsync(alex, "The Other House", "Alex");
        var ours = await ListAsync(robert, slug);
        var theirList = await ListAsync(alex, theirs);
        Succeeded(await PlanAsync(robert, slug, Monday, MealPlanMeals.Dinner, Traybake().RecipeId));

        Refused((await BuildAsync(robert, slug, null)).Result, MealPlanErrorCodes.Invalid, "listId");
        Refused((await BuildAsync(robert, slug, theirList)).Result, ShoppingListErrorCodes.ListNotFound);

        // Nothing was written anywhere, and the other household's own week builds nothing of ours.
        Assert.Empty(await host.RowsAsync<ShoppingListLine>());
        Assert.Equal(0, Succeeded((await BuildAsync(alex, theirs, theirList)).Result).Added);
        Assert.Equal(2, Succeeded((await BuildAsync(robert, slug, ours)).Result).Added);
    }

    [Fact]
    public async Task A_line_taken_off_the_list_comes_back_on_the_next_build_and_a_ticked_one_does_not()
    {
        var listId = await ListAsync(robert, slug);
        Succeeded(await PlanAsync(robert, slug, Monday, MealPlanMeals.Dinner, Traybake().RecipeId));
        var built = Succeeded((await BuildAsync(robert, slug, listId)).Result);

        // One line ticked off as bought, one taken off the list altogether.
        var ticked = built.List.Lines[0];
        var removed = built.List.Lines[1];
        Succeeded(await host.InAsync(robert, slug, provider => provider.GetRequiredService<IShoppingListFacade>()
            .CheckAsync(listId, ticked.Id, new CheckShoppingLineViewModel(true), None)));
        Assert.True((await host.InAsync(robert, slug, provider => provider.GetRequiredService<IShoppingListFacade>()
            .RemoveAsync(listId, removed.Id, None))).Succeeded);

        var again = Succeeded((await BuildAsync(robert, slug, listId)).Result);

        // The plan still asks for what was taken off, so it comes back; what is still on the list, ticked or not,
        // is not added again (PC-473).
        Assert.Equal(1, again.Added);
        Assert.Equal(1, again.AlreadyThere);
        Assert.Equal(2, again.List.Lines.Count);
        Assert.Single(again.List.Lines, line => line.Checked);
    }

    [Fact]
    public async Task Moving_a_planned_recipe_and_building_again_does_not_double_the_list()
    {
        var listId = await ListAsync(robert, slug);
        var planned = Succeeded(await PlanAsync(robert, slug, Monday, MealPlanMeals.Dinner, Traybake().RecipeId));
        Succeeded((await BuildAsync(robert, slug, listId)).Result);

        // A move keeps the planned meal's own id, which is what the list's lines remember (PC-472).
        Succeeded(await MoveAsync(robert, slug, planned.Slot.Id, Monday.AddDays(3), MealPlanMeals.Lunch));
        var again = Succeeded((await BuildAsync(robert, slug, listId)).Result);

        Assert.Equal(0, again.Added);
        Assert.Equal(2, again.AlreadyThere);
        Assert.Equal(2, again.List.Lines.Count);
    }

    [Fact]
    public async Task A_recipe_taken_out_of_the_plan_and_planned_again_is_built_again_as_a_new_meal()
    {
        // A known limit of keying on the planned meal (PC-477): the lines of a meal that was taken out stay on the
        // list, and planning the same recipe again is a new meal, so its lines are added again. The cook takes the
        // recipe off the list to undo it. Pinned here, so a change to it is a decision somebody makes.
        var listId = await ListAsync(robert, slug);
        var traybake = Traybake();
        var planned = Succeeded(await PlanAsync(robert, slug, Monday, MealPlanMeals.Dinner, traybake.RecipeId));
        Succeeded((await BuildAsync(robert, slug, listId)).Result);

        Assert.True((await RemoveAsync(robert, slug, planned.Slot.Id)).Succeeded);
        Succeeded(await PlanAsync(robert, slug, Monday, MealPlanMeals.Dinner, traybake.RecipeId));
        var again = Succeeded((await BuildAsync(robert, slug, listId)).Result);

        Assert.Equal(2, again.Added);
        Assert.Equal(4, again.List.Lines.Count);
    }

    [Fact]
    public async Task A_recipe_a_cook_added_themselves_is_not_what_a_build_counts_as_already_there()
    {
        // The other side of the same limit (PC-477): a line a cook put on the list from the recipe's own page has no
        // planned meal, so a build does not see it. Pinned, rather than discovered at the shop.
        var listId = await ListAsync(robert, slug);
        var traybake = Traybake();
        Succeeded(await PlanAsync(robert, slug, Monday, MealPlanMeals.Dinner, traybake.RecipeId));

        var byHand = Succeeded((await host.AsAsync(robert, async provider =>
        {
            Assert.True((await provider.GetRequiredService<IHouseholdAccessFacade>().EnterAsync(slug, None)).Succeeded);
            return await provider.GetRequiredService<IShoppingListFacade>().AddRecipeAsync(
                listId,
                new AddRecipeToListViewModel(traybake.RecipeId, null, null, [.. traybake.Lines.Select(line => line.LineId)]),
                null,
                None);
        })).Result);

        // A cook's own add carries no planned meal, so neither the build's skipping nor its index covers it.
        Assert.All(await host.RowsAsync<ShoppingListLine>(), line => Assert.Null(line.PlanSlotId));

        var built = Succeeded((await BuildAsync(robert, slug, listId)).Result);
        Assert.Equal(2, built.Added);
        Assert.Equal(0, built.AlreadyThere);
        Assert.Equal(byHand.Added + 2, built.List.Lines.Count);
    }

    [Fact]
    public async Task A_week_of_more_recipes_than_one_build_reads_is_refused_before_anything_is_read()
    {
        var listId = await ListAsync(robert, slug);
        await PlanManyAsync(MealPlanLimits.MaxRecipesInOneBuild + 1, lines: 1);

        host.Recipes.Reads.Clear();
        Refused((await BuildAsync(robert, slug, listId)).Result, MealPlanErrorCodes.Invalid);

        // Nothing was asked of Recipes and nothing was written: the week is too big before it is read.
        Assert.Empty(host.Recipes.Reads);
        Assert.Empty(await host.RowsAsync<ShoppingListLine>());
    }

    [Fact]
    public async Task A_build_that_would_pass_what_the_list_holds_writes_nothing_and_says_so()
    {
        var listId = await ListAsync(robert, slug);

        // Forty recipes of thirteen lines is 520, which is more than one list holds.
        await PlanManyAsync(MealPlanLimits.MaxRecipesInOneBuild, lines: 13);

        Refused((await BuildAsync(robert, slug, listId)).Result, ShoppingListErrorCodes.Full);

        // Whole, not half: the lines are read first and written once.
        Assert.Empty(await host.RowsAsync<ShoppingListLine>());
    }

    [Fact]
    public async Task The_database_refuses_a_second_line_for_one_planned_meal_and_recipe_line()
    {
        var listId = await ListAsync(robert, slug);
        Succeeded(await PlanAsync(robert, slug, Monday, MealPlanMeals.Dinner, Traybake().RecipeId));
        Succeeded((await BuildAsync(robert, slug, listId)).Result);
        var line = (await host.RowsAsync<ShoppingListLine>())[0];

        // The backstop behind the build's own skipping (PC-472): were two builds ever to get past the household's row,
        // the database is what keeps the list to one line per planned meal per recipe line.
        await Assert.ThrowsAnyAsync<DbUpdateException>(() => host.AsAsync(robert, async provider =>
        {
            Assert.True((await provider.GetRequiredService<IHouseholdAccessFacade>().EnterAsync(slug, None)).Succeeded);
            var context = provider.GetRequiredService<HouseholdDbContext>();
            context.Set<ShoppingListLine>().Add(new ShoppingListLine
            {
                Id = Guid.CreateVersion7(),
                HouseholdId = line.HouseholdId,
                ListId = line.ListId,
                Label = line.Label,
                RecipeId = line.RecipeId,
                RecipeLineId = line.RecipeLineId,
                PlanSlotId = line.PlanSlotId,
                AddedAt = host.Host.Clock.UtcNow,
            });

            return await context.SaveChangesAsync(None);
        }));
    }

    [Fact]
    public async Task A_planned_meal_taken_out_while_the_week_is_being_read_is_not_bought_for()
    {
        var listId = await ListAsync(robert, slug);
        var keep = Succeeded(await PlanAsync(robert, slug, Monday, MealPlanMeals.Dinner, Traybake().RecipeId));
        var going = Succeeded(await PlanAsync(robert, slug, Monday.AddDays(1), MealPlanMeals.Dinner, Gnocchi().RecipeId));

        // Somebody takes the second meal out of the plan while Recipes is being asked about the week.
        host.Recipes.WhileReading = async () => await RemoveAsync(robert, slug, going.Slot.Id);

        var built = Succeeded((await BuildAsync(robert, slug, listId)).Result);

        Assert.Equal(1, built.Recipes);
        Assert.Equal(2, built.Added);
        Assert.All(await host.RowsAsync<ShoppingListLine>(), line => Assert.Equal(keep.Slot.Id, line.PlanSlotId));
    }

    [Fact]
    public async Task A_build_with_a_warning_replayed_under_its_key_says_the_same_and_a_new_press_picks_the_recipe_up()
    {
        var listId = await ListAsync(robert, slug);
        const string key = "0199b0d0-4444-7000-8000-00000000abcd";
        Succeeded(await PlanAsync(robert, slug, Monday, MealPlanMeals.Dinner, Traybake().RecipeId));
        var gnocchi = Gnocchi();
        Succeeded(await PlanAsync(robert, slug, Monday.AddDays(1), MealPlanMeals.Dinner, gnocchi.RecipeId));
        host.Recipes.Unpublish(gnocchi.RecipeId);

        var first = await BuildAsync(robert, slug, listId, key);
        host.Recipes.Restore(gnocchi);
        var replay = await BuildAsync(robert, slug, listId, key);
        var pressedAgain = await BuildAsync(robert, slug, listId);

        // A retry of the same press answers that press, warnings and all; it does not build again.
        Assert.True(replay.Replayed);
        Assert.Equal(
            Succeeded(first.Result).Warnings.Select(warning => warning.Message),
            Succeeded(replay.Result).Warnings.Select(warning => warning.Message));

        // A fresh press is what picks up exactly what the first one missed.
        Assert.False(pressedAgain.Replayed);
        Assert.Equal(1, Succeeded(pressedAgain.Result).Added);
        Assert.Empty(Succeeded(pressedAgain.Result).Warnings);
    }

    [Fact]
    public async Task Two_presses_with_different_keys_add_each_line_once()
    {
        var listId = await ListAsync(robert, slug);
        Succeeded(await PlanAsync(robert, slug, Monday, MealPlanMeals.Dinner, Traybake().RecipeId));

        Assert.Equal(2, Succeeded((await BuildAsync(robert, slug, listId, "0199b0d0-5555-7000-8000-00000000abcd")).Result).Added);
        Assert.Equal(0, Succeeded((await BuildAsync(robert, slug, listId, "0199b0d0-6666-7000-8000-00000000abcd")).Result).Added);
        Assert.Equal(2, (await host.RowsAsync<ShoppingListLine>()).Count);
    }

    /// <summary>An outcome and whether it was a replay, carried out of a scope the host closes.</summary>
    private sealed record IdempotentOutcomeOf(OperationResult<PlannedServiceModel> Result, bool Replayed = false);
}
