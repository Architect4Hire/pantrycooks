using Microsoft.Extensions.DependencyInjection;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Household.Domain.Facade;
using PantryCooks.Household.Domain.Gateways.Recipes;
using PantryCooks.Household.Domain.Managers.Households;
using PantryCooks.Household.Domain.Managers.MealPlans;
using PantryCooks.Household.Domain.Managers.Realtime;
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

    private Task<OperationResult<MealPlanWeekServiceModel>> MoveAsync(
        Guid account, string household, Guid slotId, DateOnly? date, string? meal) =>
        In(account, household, plans => plans.MoveAsync(Week, slotId, new MovePlannedRecipeViewModel(date, meal), None));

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

        var week = Succeeded(await MoveAsync(sam, slug, planned.Slot.Id, Monday.AddDays(2), MealPlanMeals.Lunch));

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

        var week = Succeeded(await MoveAsync(robert, slug, planned.Slot.Id, Monday, MealPlanMeals.Dinner));
        Assert.Equal([planned.Slot.Id], MealOf(week, Monday, MealPlanMeals.Dinner).Recipes.Select(row => row.Id));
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

    /// <summary>An outcome and whether it was a replay, carried out of a scope the host closes.</summary>
    private sealed record IdempotentOutcomeOf(OperationResult<PlannedServiceModel> Result, bool Replayed = false);
}
