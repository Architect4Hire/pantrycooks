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
            // A second apart, as two adds are, so "the line that came first" is a fact and not a coin toss (RP.5.3).
            host.Host.Clock.Advance(TimeSpan.FromSeconds(1));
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

        // The structure is kept beside the words, which is what a read adds lines up from (RP.5.3).
        var milk = (await host.RowsAsync<ShoppingListLine>()).Single(line => line.Label == "Milk");
        Assert.Equal(("amount", 480L, 1L, "ml", "milk", robert),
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

        // Cooking it twice this week is a real thing to do: two lines, read as one thing to buy (RP.5.3).
        await AddAsync(sam, slug, list, recipe.RecipeId, milk, key: "press-2");
        var twice = Succeeded(await ReadAsync(robert, slug, list));
        Assert.Equal(2, twice.Lines.Count);
        Assert.Equal(("960 ml", 2, 1), (Assert.Single(Assert.Single(twice.Items).Entries).Amount, twice.Items[0].Entries[0].From.Count, twice.ToBuy));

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

    private RecipeShoppingV1 Crepes() => host.Recipes.Publish(
        "Crepes",
        FakeRecipes.Line("2 cups milk", "2 cups", "Milk", unit: "cup"),
        FakeRecipes.Line("2 eggs", "2", "Egg", plainCount: true),
        FakeRecipes.Line("200 g flour", "200 g", "Flour", unit: "g"));

    private Task<OperationResult<ShoppingListServiceModel>> CheckLinesAsync(
        Guid account, string household, Guid listId, IEnumerable<Guid> lineIds, bool check) =>
        host.InAsync(account, household, provider => provider.GetRequiredService<IShoppingListFacade>()
            .CheckLinesAsync(listId, new CheckShoppingLinesViewModel([.. lineIds], check), CancellationToken.None));

    private Task<OperationResult<ShoppingListServiceModel>> RemoveLinesAsync(
        Guid account, string household, Guid listId, IEnumerable<Guid> lineIds) =>
        host.InAsync(account, household, provider => provider.GetRequiredService<IShoppingListFacade>()
            .RemoveLinesAsync(listId, new RemoveShoppingLinesViewModel([.. lineIds]), CancellationToken.None));

    private static ShoppingListEntryServiceModel Entry(ShoppingListServiceModel list, string name, int index = 0) =>
        list.Items.Single(item => item.Name == name).Entries[index];

    [Fact]
    public async Task The_same_ingredient_from_two_recipes_reads_as_one_thing_in_the_units_that_came_first()
    {
        var pancakes = Pancakes();
        var crepes = Crepes();
        var list = await ListIdAsync(robert, slug);
        await AddAsync(robert, slug, list, pancakes.RecipeId, [pancakes.Lines[0].LineId, pancakes.Lines[1].LineId]);
        var added = await AddAsync(sam, slug, list, crepes.RecipeId, crepes.Lines.Select(line => line.LineId));

        var read = added.Result.Value!.List;

        // 480 ml and 2 cups (473.176 ml) of milk: one line, in the millilitres that came first, rounded once.
        var milk = Entry(read, "Milk");
        Assert.Equal(("950 ml", false), (milk.Amount, milk.About));
        Assert.Equal([("480 ml", "Pancakes"), ("2 cups", "Crepes")], milk.From.Select(source => (source.Amount, source.Recipe!.Title)));

        // Pancakes' eggs were added before counts were plain (the fake says so for Crepes only): kept apart, never guessed.
        Assert.Equal(["3", "2"], read.Items.Single(item => item.Name == "Egg").Entries.Select(entry => entry.Amount));
        Assert.Equal(["200 g"], read.Items.Single(item => item.Name == "Flour").Entries.Select(entry => entry.Amount));

        // Every line is still there as it was added, and the drawer's count is the page's.
        Assert.Equal(5, read.Lines.Count);
        Assert.Equal((4, 0), (read.ToBuy, read.Ticked));
        var summary = Assert.Single(Succeeded(await ListsAsync(robert, slug)).Lists);
        Assert.Equal((4, 0), (summary.ToBuy, summary.Ticked));
    }

    [Fact]
    public async Task Ticking_one_thing_ticks_every_line_of_it_and_what_is_added_afterwards_is_still_to_buy()
    {
        var pancakes = Pancakes();
        var crepes = Crepes();
        var list = await ListIdAsync(robert, slug);
        await AddAsync(robert, slug, list, pancakes.RecipeId, [pancakes.Lines[0].LineId]);
        await AddAsync(robert, slug, list, crepes.RecipeId, [crepes.Lines[0].LineId]);
        var milk = Entry(Succeeded(await ReadAsync(robert, slug, list)), "Milk");

        var ticked = Succeeded(await CheckLinesAsync(sam, slug, list, milk.From.Select(source => source.LineId), true));
        Assert.True(Entry(ticked, "Milk").Checked);
        Assert.All(await host.RowsAsync<ShoppingListLine>(), row => Assert.Equal(sam, row.CheckedByAccountId));
        Assert.Equal((0, 1), (ticked.ToBuy, ticked.Ticked));

        // Pancakes again, after the shop: the milk bought stays bought, and the new milk is a line of its own to buy.
        var again = (await AddAsync(robert, slug, list, pancakes.RecipeId, [pancakes.Lines[0].LineId])).Result.Value!.List;
        var entries = Assert.Single(again.Items).Entries;
        Assert.Equal([("950 ml", true), ("480 ml", false)], entries.Select(entry => (entry.Amount, entry.Checked)));
        Assert.Equal((1, 1), (again.ToBuy, again.Ticked));

        // Put back, the three lines are one thing again.
        var back = Succeeded(await CheckLinesAsync(robert, slug, list, entries[0].From.Select(source => source.LineId), false));
        Assert.Equal(("1.45 L", 3), (Entry(back, "Milk").Amount, Entry(back, "Milk").From.Count));
    }

    [Fact]
    public async Task Taking_one_thing_off_takes_each_of_its_lines_and_a_line_already_gone_is_gone()
    {
        var pancakes = Pancakes();
        var crepes = Crepes();
        var list = await ListIdAsync(robert, slug);
        await AddAsync(robert, slug, list, pancakes.RecipeId, [pancakes.Lines[0].LineId, pancakes.Lines[1].LineId]);
        await AddAsync(robert, slug, list, crepes.RecipeId, [crepes.Lines[0].LineId]);
        var milk = Entry(Succeeded(await ReadAsync(robert, slug, list)), "Milk").From.Select(source => source.LineId).ToList();

        // Sam took one of the two off a moment before.
        Assert.True((await host.InAsync(sam, slug, provider => provider.GetRequiredService<IShoppingListFacade>()
            .RemoveAsync(list, milk[0], CancellationToken.None))).Succeeded);

        var after = Succeeded(await RemoveLinesAsync(robert, slug, list, milk));
        Assert.Equal(["Egg"], after.Items.Select(item => item.Name));
        Assert.Equal(["Egg"], Succeeded(await RemoveLinesAsync(robert, slug, list, milk)).Items.Select(item => item.Name));

        // Ticking lines that are all gone says so, so the page reads the list again.
        Refused(await CheckLinesAsync(robert, slug, list, milk, true), ShoppingListErrorCodes.LineNotFound);
    }

    [Fact]
    public async Task Lines_to_tick_or_take_off_are_one_at_least_and_a_list_full_at_most()
    {
        var list = await ListIdAsync(robert, slug);
        var tooMany = Enumerable.Range(0, ShoppingListLimits.MaxLines + 1).Select(_ => Guid.NewGuid()).ToList();

        foreach (var ids in new[] { [], [Guid.Empty], tooMany })
        {
            Refused(await CheckLinesAsync(robert, slug, list, ids, true), ShoppingListErrorCodes.Invalid, "lineIds");
            Refused(await RemoveLinesAsync(robert, slug, list, ids), ShoppingListErrorCodes.Invalid, "lineIds");
        }

        Refused(await CheckLinesAsync(robert, slug, Guid.NewGuid(), [Guid.NewGuid()], true), ShoppingListErrorCodes.ListNotFound);
        Refused(await RemoveLinesAsync(robert, slug, Guid.NewGuid(), [Guid.NewGuid()]), ShoppingListErrorCodes.ListNotFound);
    }

    [Fact]
    public async Task Another_households_lines_are_never_ticked_or_taken_off_whichever_list_is_named()
    {
        var pancakes = Pancakes();
        var ours = await ListIdAsync(robert, slug);
        await AddAsync(robert, slug, ours, pancakes.RecipeId, [pancakes.Lines[0].LineId]);
        var milk = Assert.Single(Succeeded(await ReadAsync(robert, slug, ours)).Lines).Id;

        var theirs = await host.SharedAsync(alex, "Household B", "Alex");
        var theirList = await ListIdAsync(alex, theirs);
        await AddAsync(alex, theirs, theirList, pancakes.RecipeId, [pancakes.Lines[0].LineId]);

        // Household A's list from inside B is not there; A's line on B's own list is not one of B's lines.
        Refused(await CheckLinesAsync(alex, theirs, ours, [milk], true), ShoppingListErrorCodes.ListNotFound);
        Refused(await RemoveLinesAsync(alex, theirs, ours, [milk]), ShoppingListErrorCodes.ListNotFound);
        Refused(await CheckLinesAsync(alex, theirs, theirList, [milk], true), ShoppingListErrorCodes.LineNotFound);
        var theirRead = Succeeded(await RemoveLinesAsync(alex, theirs, theirList, [milk]));

        // B's own milk is B's, and merged with nothing of A's.
        Assert.Equal(("480 ml", 1), (Entry(theirRead, "Milk").Amount, Entry(theirRead, "Milk").From.Count));
        var untouched = (await host.RowsAsync<ShoppingListLine>()).Single(row => row.Id == milk);
        Assert.Null(untouched.CheckedAt);
        Assert.Equal(("480 ml", false), (Entry(Succeeded(await ReadAsync(robert, slug, ours)), "Milk").Amount, Entry(Succeeded(await ReadAsync(robert, slug, ours)), "Milk").Checked));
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
