using Microsoft.Extensions.DependencyInjection;
using PantryCooks.BuildingBlocks.Idempotency;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Household.Domain.Facade;
using PantryCooks.Household.Domain.Gateways.Recipes;
using PantryCooks.Household.Domain.Managers.Households;
using PantryCooks.Household.Domain.Managers.ShoppingLists;
using PantryCooks.Household.Tests.Support;
using PantryCooks.Recipes.Contracts;
using static PantryCooks.Household.Tests.Support.HouseholdHost;

namespace PantryCooks.Household.Tests.Households;

/// <summary>A recipe's chosen lines onto a household's shopping list (SL-01, RP.5.2), and the list itself.</summary>
public sealed class ShoppingListTests : IAsyncLifetime
{
    private readonly Guid robert = Guid.CreateVersion7();
    private readonly Guid sam = Guid.CreateVersion7();
    private readonly Guid alex = Guid.CreateVersion7();

    private HouseholdHost host = null!;
    private string slug = null!;

    public async ValueTask InitializeAsync()
    {
        host = await CreateAsync();
        slug = await host.SharedAsync(robert);
        await host.JoinedAsync(robert, slug, sam, "Sam");
    }

    public async ValueTask DisposeAsync() => await host.DisposeAsync();

    private RecipeShoppingV1 Pancakes() => host.Recipes.Publish(
        "Pancakes",
        FakeRecipes.Line("480 ml milk", "480 ml", "Milk", unit: "ml"),
        FakeRecipes.Line("3 eggs", "3", "Egg"),
        FakeRecipes.Line("1 cup plus 2 tbsp flour", ingredient: "Flour"),
        FakeRecipes.Line("Salt, to taste"),
        FakeRecipes.Line("1 tbsp chives", "1 tbsp", "Chives", optional: true));

    private Task<OperationResult<ShoppingListsServiceModel>> ListsAsync(Guid account, string household) =>
        host.InAsync(account, household, provider => provider.GetRequiredService<IShoppingListFacade>().ListsAsync(CancellationToken.None));

    private async Task<Guid> ListIdAsync(Guid account, string household) =>
        Assert.Single(Succeeded(await ListsAsync(account, household)).Lists).Id;

    private Task<OperationResult<ShoppingListServiceModel>> ReadAsync(Guid account, string household, Guid listId) =>
        host.InAsync(account, household, provider => provider.GetRequiredService<IShoppingListFacade>().GetAsync(listId, CancellationToken.None));

    private Task<IdempotentOutcome<AddedToListServiceModel>> AddAsync(
        Guid account, string household, Guid listId, Guid recipeId, IEnumerable<Guid> lineIds,
        int? servings = null, string? units = null, string? key = null) =>
        host.AsAsync(account, async provider =>
        {
            Assert.True((await provider.GetRequiredService<IHouseholdAccessFacade>().EnterAsync(household, CancellationToken.None)).Succeeded);
            return await provider.GetRequiredService<IShoppingListFacade>().AddRecipeAsync(
                listId, new AddRecipeToListViewModel(recipeId, servings, units, [.. lineIds]), key, CancellationToken.None);
        });

    private Task<OperationResult<ShoppingListLineServiceModel>> CheckAsync(Guid account, Guid listId, Guid lineId, bool check) =>
        host.InAsync(account, slug, provider => provider.GetRequiredService<IShoppingListFacade>()
            .CheckAsync(listId, lineId, new CheckShoppingLineViewModel(check), CancellationToken.None));

    [Fact]
    public async Task A_household_has_one_list_made_the_first_time_anybody_asks()
    {
        var first = await ListIdAsync(robert, slug);

        Assert.Equal(first, await ListIdAsync(sam, slug));
        var list = Assert.Single(Succeeded(await ListsAsync(robert, slug)).Lists);
        Assert.Equal((ShoppingListLimits.DefaultName, 0, 0), (list.Name, list.ToBuy, list.Ticked));
    }

    [Fact]
    public async Task The_chosen_lines_go_on_as_the_page_showed_them_and_in_the_recipes_order()
    {
        var recipe = Pancakes();
        var list = await ListIdAsync(robert, slug);

        // Ticked in another order, and one of them twice.
        var chosen = new[] { recipe.Lines[3], recipe.Lines[0], recipe.Lines[2], recipe.Lines[1], recipe.Lines[0] }.Select(line => line.LineId);
        var added = await AddAsync(robert, slug, list, recipe.RecipeId, chosen, servings: 6, units: "metric");

        Assert.True(added.Result.Succeeded, added.Result.Error?.Code);
        Assert.Equal(4, added.Result.Value!.Added);
        Assert.Equal((recipe.RecipeId, 6, "metric"), Assert.Single(host.Recipes.Reads));

        // A name and an amount where Recipes gave both; the whole line where its amount is in its words.
        Assert.Equal(
            [("Milk", "480 ml"), ("Egg", "3"), ("1 cup plus 2 tbsp flour", null), ("Salt, to taste", null)],
            added.Result.Value.List.Lines.Select(line => (line.Label, line.Amount)));
        Assert.All(added.Result.Value.List.Lines, line => Assert.Equal(("Pancakes", "pancakes"), (line.Recipe!.Title, line.Recipe.Slug)));
        Assert.Equal(new ShoppingListRecipeServiceModel(recipe.RecipeId, "Pancakes", "pancakes", 4), Assert.Single(added.Result.Value.List.Recipes));

        // The structure is kept beside the words, for the merge that comes next (RP.5.3).
        var milk = (await host.RowsAsync<ShoppingListLine>()).Single(line => line.Label == "Milk");
        Assert.Equal(("amount", 2L, 1L, "ml", "milk", robert),
            (milk.QuantityKind, milk.Numerator, milk.Denominator, milk.Unit, milk.IngredientKey, milk.AddedByAccountId!.Value));
    }

    [Fact]
    public async Task Adding_a_recipe_again_adds_it_again_and_a_second_press_with_the_same_key_does_not()
    {
        var recipe = Pancakes();
        var list = await ListIdAsync(robert, slug);
        var milk = new[] { recipe.Lines[0].LineId };

        var first = await AddAsync(robert, slug, list, recipe.RecipeId, milk, key: "press-1");
        var replay = await AddAsync(robert, slug, list, recipe.RecipeId, milk, key: "press-1");
        Assert.False(first.Replayed);
        Assert.True(replay.Replayed);
        Assert.Single(host.Recipes.Reads);

        // Cooking it twice this week is a real thing to do: merging is the next prompt's.
        await AddAsync(sam, slug, list, recipe.RecipeId, milk, key: "press-2");
        Assert.Equal(2, Succeeded(await ReadAsync(robert, slug, list)).Lines.Count);

        // Analytics: one event per add that happened, none for the replay.
        await host.Host.WriteAnalyticsAsync();
        Assert.Equal(2, (await host.Host.AnalyticsAsync()).Count(row => row.EventName == "list_lines_added"));
    }

    [Fact]
    public async Task A_recipe_that_changed_or_went_adds_nothing_and_says_why()
    {
        var recipe = Pancakes();
        var list = await ListIdAsync(robert, slug);

        var changed = await AddAsync(robert, slug, list, recipe.RecipeId, [recipe.Lines[0].LineId, Guid.NewGuid()]);
        Refused(changed.Result, ShoppingListErrorCodes.RecipeChanged);

        host.Recipes.Unpublish(recipe.RecipeId);
        Refused((await AddAsync(robert, slug, list, recipe.RecipeId, [recipe.Lines[0].LineId])).Result, ShoppingListErrorCodes.RecipeNotFound);

        host.Recipes.Next = RecipeReadStatus.Unavailable;
        Refused((await AddAsync(robert, slug, list, recipe.RecipeId, [recipe.Lines[0].LineId])).Result, ShoppingListErrorCodes.RecipesUnavailable);

        host.Recipes.Next = RecipeReadStatus.Refused;
        Refused((await AddAsync(robert, slug, list, recipe.RecipeId, [recipe.Lines[0].LineId], units: "imperial")).Result,
            ShoppingListErrorCodes.Invalid);

        Assert.Empty(Succeeded(await ReadAsync(robert, slug, list)).Lines);
    }

    [Fact]
    public async Task Nothing_chosen_no_recipe_or_a_list_that_is_not_here_is_refused_before_recipes_is_asked()
    {
        var recipe = Pancakes();
        var list = await ListIdAsync(robert, slug);

        Refused((await AddAsync(robert, slug, list, recipe.RecipeId, [])).Result, ShoppingListErrorCodes.Invalid, "lineIds");
        Refused((await AddAsync(robert, slug, list, Guid.Empty, [recipe.Lines[0].LineId])).Result, ShoppingListErrorCodes.Invalid, "recipeId");
        Refused((await AddAsync(robert, slug, Guid.NewGuid(), recipe.RecipeId, [recipe.Lines[0].LineId])).Result, ShoppingListErrorCodes.ListNotFound);
        Assert.Empty(host.Recipes.Reads);
    }

    [Fact]
    public async Task A_list_holds_five_hundred_lines_exactly_and_a_recipe_that_would_pass_it_adds_none()
    {
        var many = host.Recipes.Publish("Feast", [.. Enumerable.Range(0, 201).Select(index => FakeRecipes.Line($"{index} thing"))]);
        var list = await ListIdAsync(robert, slug);
        var all = many.Lines.Select(line => line.LineId).ToList();

        // One recipe adds at most 200 at once.
        Refused((await AddAsync(robert, slug, list, many.RecipeId, all)).Result, ShoppingListErrorCodes.Invalid, "lineIds");

        foreach (var take in new[] { 200, 200, 99 })
        {
            Assert.True((await AddAsync(robert, slug, list, many.RecipeId, all.Take(take))).Result.Succeeded);
        }

        Refused((await AddAsync(robert, slug, list, many.RecipeId, all.Take(2))).Result, ShoppingListErrorCodes.Full);
        Assert.True((await AddAsync(robert, slug, list, many.RecipeId, all.Take(1))).Result.Succeeded);
        Assert.Equal(500, Succeeded(await ReadAsync(robert, slug, list)).ToBuy);
        Refused((await AddAsync(robert, slug, list, many.RecipeId, all.Take(1))).Result, ShoppingListErrorCodes.Full);
    }

    [Fact]
    public async Task Anybody_ticks_a_line_off_twice_ticked_is_ticked_once_and_it_can_be_put_back()
    {
        var recipe = Pancakes();
        var list = await ListIdAsync(robert, slug);
        await AddAsync(robert, slug, list, recipe.RecipeId, [recipe.Lines[0].LineId, recipe.Lines[1].LineId]);
        var milk = Succeeded(await ReadAsync(robert, slug, list)).Lines[0];

        Assert.True(Succeeded(await CheckAsync(sam, list, milk.Id, true)).Checked);
        var firstTick = (await host.RowsAsync<ShoppingListLine>()).Single(line => line.Id == milk.Id);
        host.Host.Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.True(Succeeded(await CheckAsync(robert, list, milk.Id, true)).Checked);

        var row = (await host.RowsAsync<ShoppingListLine>()).Single(line => line.Id == milk.Id);
        Assert.Equal((firstTick.CheckedAt, sam), (row.CheckedAt, row.CheckedByAccountId!.Value));
        var read = Succeeded(await ReadAsync(robert, slug, list));
        Assert.Equal((1, 1), (read.ToBuy, read.Ticked));

        Assert.False(Succeeded(await CheckAsync(robert, list, milk.Id, false)).Checked);
        Assert.Null((await host.RowsAsync<ShoppingListLine>()).Single(line => line.Id == milk.Id).CheckedByAccountId);
    }

    [Fact]
    public async Task A_line_taken_off_is_gone_for_everybody()
    {
        var recipe = Pancakes();
        var list = await ListIdAsync(robert, slug);
        await AddAsync(robert, slug, list, recipe.RecipeId, [recipe.Lines[0].LineId]);
        var milk = Assert.Single(Succeeded(await ReadAsync(robert, slug, list)).Lines);

        Assert.True((await host.InAsync(sam, slug, provider => provider.GetRequiredService<IShoppingListFacade>()
            .RemoveAsync(list, milk.Id, CancellationToken.None))).Succeeded);

        Assert.Empty(Succeeded(await ReadAsync(robert, slug, list)).Lines);
        Refused(await CheckAsync(robert, list, milk.Id, true), ShoppingListErrorCodes.LineNotFound);
    }

    [Fact]
    public async Task Another_households_list_and_lines_are_not_there_whatever_id_is_sent()
    {
        var recipe = Pancakes();
        var ours = await ListIdAsync(robert, slug);
        await AddAsync(robert, slug, ours, recipe.RecipeId, [recipe.Lines[0].LineId]);
        var milk = Assert.Single(Succeeded(await ReadAsync(robert, slug, ours)).Lines);

        var theirs = await host.SharedAsync(alex, "Household B", "Alex");
        var theirList = await ListIdAsync(alex, theirs);
        Assert.NotEqual(ours, theirList);

        // From inside their own household, Alex names Household A's list and line.
        Refused(await ReadAsync(alex, theirs, ours), ShoppingListErrorCodes.ListNotFound);
        Refused((await AddAsync(alex, theirs, ours, recipe.RecipeId, [recipe.Lines[1].LineId])).Result, ShoppingListErrorCodes.ListNotFound);
        Refused(await host.InAsync(alex, theirs, provider => provider.GetRequiredService<IShoppingListFacade>()
            .CheckAsync(ours, milk.Id, new CheckShoppingLineViewModel(true), CancellationToken.None)), ShoppingListErrorCodes.LineNotFound);
        Refused(await host.InAsync(alex, theirs, provider => provider.GetRequiredService<IShoppingListFacade>()
            .CheckAsync(theirList, milk.Id, new CheckShoppingLineViewModel(true), CancellationToken.None)), ShoppingListErrorCodes.LineNotFound);
        Refused(await host.InAsync(alex, theirs, provider => provider.GetRequiredService<IShoppingListFacade>()
            .RemoveAsync(theirList, milk.Id, CancellationToken.None)), ShoppingListErrorCodes.LineNotFound);

        // And from outside it, the household itself is not there.
        Refused(await ListsAsync(alex, slug), HouseholdErrorCodes.NotFound);

        var untouched = Succeeded(await ReadAsync(robert, slug, ours));
        Assert.Equal((1, 0), (untouched.ToBuy, untouched.Ticked));
        Assert.Empty(Succeeded(await ReadAsync(alex, theirs, theirList)).Lines);
    }

    [Fact]
    public async Task A_deleted_account_leaves_its_lines_for_the_others_and_names_nobody()
    {
        var recipe = Pancakes();
        var list = await ListIdAsync(robert, slug);
        await AddAsync(sam, slug, list, recipe.RecipeId, [recipe.Lines[0].LineId]);
        await CheckAsync(sam, list, Succeeded(await ReadAsync(robert, slug, list)).Lines[0].Id, true);

        await host.DeletedAsync(sam);

        var line = Assert.Single(await host.RowsAsync<ShoppingListLine>());
        Assert.Equal(((Guid?)null, (Guid?)null), (line.AddedByAccountId, line.CheckedByAccountId));
        Assert.Equal(1, Succeeded(await ReadAsync(robert, slug, list)).Ticked);
    }

    [Fact]
    public async Task A_household_closed_takes_its_list_with_it()
    {
        var recipe = Pancakes();
        var alone = await host.SharedAsync(alex, "Alone", "Alex");
        var list = await ListIdAsync(alex, alone);
        await AddAsync(alex, alone, list, recipe.RecipeId, [recipe.Lines[0].LineId]);

        Assert.True((await host.Leave(alex, alone)).Succeeded);

        Assert.DoesNotContain(await host.RowsAsync<ShoppingList>(), row => row.Id == list);
        Assert.DoesNotContain(await host.RowsAsync<ShoppingListLine>(), row => row.ListId == list);
    }
}
