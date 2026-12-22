using Microsoft.Extensions.DependencyInjection;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Household.Domain.Facade;
using PantryCooks.Household.Domain.Managers.Catalog;
using PantryCooks.Household.Domain.Managers.Households;
using PantryCooks.Household.Domain.Managers.ShoppingLists;
using PantryCooks.Household.Domain.Managers.Stores;
using PantryCooks.Household.Tests.Support;
using PantryCooks.Recipes.Contracts;
using static PantryCooks.Household.Tests.Support.HouseholdHost;

namespace PantryCooks.Household.Tests.Households;

/// <summary>
/// A shopping list grouped by aisle (SL-04, RP.5.4): each thing under its ingredient's aisle from Household's copy of
/// Catalog, the aisles in the order the household's store walks them, and anything nobody can place in "Other".
/// </summary>
public sealed class AisleTests : IAsyncLifetime
{
    private static readonly CancellationToken None = CancellationToken.None;

    private readonly Guid robert = Guid.CreateVersion7();
    private readonly Guid sam = Guid.CreateVersion7();
    private readonly Guid alex = Guid.CreateVersion7();

    private HouseholdHost host = null!;
    private string slug = null!;
    private Guid list;

    public async ValueTask InitializeAsync()
    {
        host = await CreateAsync();
        slug = await host.SharedAsync(robert);
        await host.JoinedAsync(robert, slug, sam, "Sam");
        list = Assert.Single(Succeeded(await ListsAsync(robert, slug)).Lists).Id;
    }

    public async ValueTask DisposeAsync() => await host.DisposeAsync();

    private Task<OperationResult<ShoppingListsServiceModel>> ListsAsync(Guid account, string household) =>
        host.InAsync(account, household, provider => provider.GetRequiredService<IShoppingListFacade>().ListsAsync(None));

    /// <summary>The recipe every test adds: something from four aisles, one Catalog has no aisle for, and one it never heard of.</summary>
    private RecipeShoppingV1 Supper() => host.Recipes.Publish(
        "Supper",
        FakeRecipes.Line("2 tbsp olive oil", "2 tbsp", "Olive-oil", unit: "tbsp"),
        FakeRecipes.Line("480 ml milk", "480 ml", "Milk", unit: "ml"),
        FakeRecipes.Line("1 tbsp chives", "1 tbsp", "Chives", unit: "tbsp"),
        FakeRecipes.Line("2 cups flour", "2 cups", "Flour", unit: "cup"),
        FakeRecipes.Line("1 tsp sumac", "1 tsp", "Sumac", unit: "tsp"),
        FakeRecipes.Line("A handful of something green"),
        FakeRecipes.Line("3 eggs", "3", "Egg", plainCount: true));

    private async Task<ShoppingListServiceModel> AddedAsync(Guid account, string household, Guid listId, RecipeShoppingV1 recipe) =>
        Succeeded((await host.AsAsync(account, async provider =>
        {
            host.Host.Clock.Advance(TimeSpan.FromSeconds(1));
            Assert.True((await provider.GetRequiredService<IHouseholdAccessFacade>().EnterAsync(household, None)).Succeeded);
            return await provider.GetRequiredService<IShoppingListFacade>().AddRecipeAsync(
                listId, new AddRecipeToListViewModel(recipe.RecipeId, null, null, [.. recipe.Lines.Select(line => line.LineId)]), null, None);
        })).Result).List;

    private Task<OperationResult<T>> In<T>(Guid account, string household, Func<IServiceProvider, Task<OperationResult<T>>> request) =>
        host.InAsync(account, household, request);

    private Task<OperationResult<ShoppingListServiceModel>> ReadAsync(Guid account, string household, Guid listId) =>
        In(account, household, provider => provider.GetRequiredService<IShoppingListFacade>().GetAsync(listId, None));

    private Task<OperationResult<StoreServiceModel>> CreateStoreAsync(Guid account, string household, string name) =>
        In(account, household, provider => provider.GetRequiredService<IStoreFacade>().CreateAsync(new CreateStoreViewModel(name), None));

    private Task<OperationResult<StoreServiceModel>> UpdateStoreAsync(
        Guid account, string household, Guid storeId, string name, IReadOnlyList<string> aisles, int version) =>
        In(account, household, provider => provider.GetRequiredService<IStoreFacade>()
            .UpdateAsync(storeId, new UpdateStoreViewModel(name, aisles, version), None));

    private Task<OperationResult<ShoppingListServiceModel>> ChooseAsync(Guid account, string household, Guid listId, Guid? storeId) =>
        In(account, household, provider => provider.GetRequiredService<IShoppingListFacade>()
            .ChooseStoreAsync(listId, new ChooseStoreViewModel(storeId), None));

    private static IEnumerable<string> Walk(ShoppingListServiceModel read) =>
        read.Aisles.Select(aisle => $"{aisle.Name}: {string.Join(", ", read.Items.Where(item => item.Aisle == aisle.Key).Select(item => item.Name))}");

    [Fact]
    public async Task Each_thing_is_under_its_aisle_in_catalogs_order_and_what_nobody_can_place_is_under_other_last()
    {
        await host.CatalogFilledAsync();

        var read = await AddedAsync(robert, slug, list, Supper());

        // Sumac is not in Catalog's copy and "something green" names no ingredient: both are under Other, never hidden.
        Assert.Equal(
            [
                "Produce: Chives",
                "Dairy and eggs: Milk, Egg",
                "Baking: Flour",
                "Oils, vinegars and condiments: Olive-oil",
                "Other: Sumac, A handful of something green",
            ],
            Walk(read));
        Assert.Null(read.Store);
        Assert.Equal(read.Items.Count, read.Aisles.Sum(aisle => read.Items.Count(item => item.Aisle == aisle.Key)));
    }

    [Fact]
    public async Task Before_the_copy_is_filled_everything_is_under_other_and_nothing_is_lost()
    {
        var read = await AddedAsync(robert, slug, list, Supper());

        Assert.Equal(["Other"], read.Aisles.Select(aisle => aisle.Name));
        Assert.Equal(7, read.Items.Count);
        Assert.All(read.Items, item => Assert.Equal(CatalogCopyLimits.OtherAisle, item.Aisle));
    }

    [Fact]
    public async Task An_ingredient_catalog_has_not_placed_and_one_in_an_aisle_the_copy_does_not_know_are_under_other()
    {
        host.Catalog.Ingredients.Add(FakeCatalog.Ingredient("sumac", null));
        host.Catalog.Ingredients.Remove(host.Catalog.Ingredients.Single(ingredient => ingredient.Key == "chives"));
        host.Catalog.Ingredients.Add(FakeCatalog.Ingredient("chives", "herb-garden"));
        await host.CatalogFilledAsync();

        var read = await AddedAsync(robert, slug, list, Supper());

        Assert.Equal("Other: Chives, Sumac, A handful of something green", Walk(read).Last());
    }

    [Fact]
    public async Task Catalog_moving_an_ingredient_moves_it_on_the_list_and_an_older_message_moves_nothing()
    {
        await host.CatalogFilledAsync();
        await AddedAsync(robert, slug, list, Supper());
        var milk = host.Catalog.Ingredients.Single(ingredient => ingredient.Key == "milk");

        Assert.Equal(DeliveryKind.Completed, (await host.Host.DeliverAsync(Changed(milk with { Version = 2, AisleKey = "beverages" }))).Kind);
        Assert.Contains("Beverages: Milk", Walk(Succeeded(await ReadAsync(robert, slug, list))));

        Assert.Equal(DeliveryKind.Completed, (await host.Host.DeliverAsync(Changed(milk with { Version = 1, AisleKey = "frozen" }))).Kind);
        Assert.Contains("Beverages: Milk", Walk(Succeeded(await ReadAsync(robert, slug, list))));
    }

    [Fact]
    public async Task A_merged_ingredient_is_in_its_survivors_aisle()
    {
        var flour = host.Catalog.Ingredients.Single(ingredient => ingredient.Key == "flour");
        host.Catalog.Ingredients.Add(new CatalogIngredientUpdate(Guid.NewGuid(), "sumac", "merged", flour.Id, 2, null));
        await host.CatalogFilledAsync();

        Assert.Contains("Baking: Flour, Sumac", Walk(await AddedAsync(robert, slug, list, Supper())));
    }

    [Fact]
    public async Task An_ingredient_message_with_nothing_to_keep_is_dead_lettered()
    {
        Assert.Equal(DeliveryKind.DeadLettered, (await host.Host.DeliverAsync(Changed(new CatalogIngredientUpdate(Guid.Empty, "milk", "active", null, 1, null)))).Kind);
        Assert.Equal(DeliveryKind.DeadLettered, (await host.Host.DeliverAsync(Changed(new CatalogIngredientUpdate(Guid.NewGuid(), "milk", "active", null, 0, null)))).Kind);
    }

    [Fact]
    public async Task The_copy_is_read_a_page_at_a_time_and_a_second_read_changes_nothing()
    {
        Assert.True(await host.CatalogFilledAsync() > host.Catalog.PageSize);
        Assert.Equal(0, await host.CatalogFilledAsync());
        Assert.Equal(host.Catalog.Ingredients.Count, (await host.RowsAsync<CatalogIngredient>()).Count);
        Assert.Equal(13, (await host.RowsAsync<CatalogAisle>()).Count);
    }

    [Fact]
    public async Task A_store_walks_its_own_order_first_and_every_aisle_it_has_not_placed_after_in_catalogs()
    {
        await host.CatalogFilledAsync();
        await AddedAsync(robert, slug, list, Supper());
        var store = Succeeded(await CreateStoreAsync(robert, slug, "Corner shop"));
        Assert.Equal("produce", store.Aisles[0].Key);

        var reordered = Succeeded(await UpdateStoreAsync(sam, slug, store.Id, "Corner shop", ["other", "oils-condiments", "dairy-eggs"], store.Version));
        Assert.Equal(["other", "oils-condiments", "dairy-eggs", "produce", "meat-seafood"], reordered.Aisles.Take(5).Select(aisle => aisle.Key));
        Assert.Equal(13, reordered.Aisles.Count);

        var read = Succeeded(await ChooseAsync(sam, slug, list, store.Id));
        Assert.Equal(("Corner shop", store.Id), (read.Store!.Name, read.Store.Id));
        Assert.Equal(["Other", "Oils, vinegars and condiments", "Dairy and eggs", "Produce", "Baking"], read.Aisles.Select(aisle => aisle.Name));

        // Everybody in the household reads the list in the store it is being shopped at.
        Assert.Equal(read.Aisles, Succeeded(await ReadAsync(robert, slug, list)).Aisles);

        // And back to none: Catalog's order.
        Assert.Equal("Produce", Succeeded(await ChooseAsync(robert, slug, list, null)).Aisles[0].Name);
    }

    [Fact]
    public async Task A_store_changed_since_the_page_read_it_is_refused_and_so_is_an_order_that_is_not_one()
    {
        await host.CatalogFilledAsync();
        var store = Succeeded(await CreateStoreAsync(robert, slug, "Corner shop"));
        Succeeded(await UpdateStoreAsync(sam, slug, store.Id, "Corner shop", ["frozen"], store.Version));

        Refused(await UpdateStoreAsync(robert, slug, store.Id, "Corner shop", ["produce"], store.Version), StoreErrorCodes.Changed);
        Refused(await UpdateStoreAsync(robert, slug, store.Id, "Corner shop", ["produce", "produce"], store.Version + 1), StoreErrorCodes.Invalid, "aisles");
        Refused(await UpdateStoreAsync(robert, slug, store.Id, "Corner shop", ["herb-garden"], store.Version + 1), StoreErrorCodes.Invalid, "aisles");
        Refused(await UpdateStoreAsync(robert, slug, store.Id, "  ", [], store.Version + 1), StoreErrorCodes.Invalid, "name");
        Refused(await UpdateStoreAsync(robert, slug, Guid.NewGuid(), "Corner shop", [], 1), StoreErrorCodes.NotFound);
    }

    [Fact]
    public async Task Store_names_are_one_each_ignoring_case_and_a_household_keeps_twenty()
    {
        Assert.Equal("Corner shop", Succeeded(await CreateStoreAsync(robert, slug, "  Corner   shop ")).Name);
        Refused(await CreateStoreAsync(sam, slug, "CORNER SHOP"), StoreErrorCodes.NameTaken, "name");
        Refused(await CreateStoreAsync(sam, slug, new string('x', StoreLimits.Name + 1)), StoreErrorCodes.Invalid, "name");

        for (var count = 1; count < StoreLimits.MaxStores; count++)
        {
            Succeeded(await CreateStoreAsync(robert, slug, $"Shop {count}"));
        }

        Refused(await CreateStoreAsync(robert, slug, "One too many"), StoreErrorCodes.Full);
        var stores = Succeeded(await In(robert, slug, provider => provider.GetRequiredService<IStoreFacade>().ListAsync(None)));
        Assert.Equal(StoreLimits.MaxStores, stores.Stores.Count);
    }

    [Fact]
    public async Task A_store_taken_away_takes_its_order_and_its_list_goes_back_to_catalogs_order()
    {
        await host.CatalogFilledAsync();
        await AddedAsync(robert, slug, list, Supper());
        var store = Succeeded(await CreateStoreAsync(robert, slug, "Corner shop"));
        Succeeded(await UpdateStoreAsync(robert, slug, store.Id, "Corner shop", ["other"], store.Version));
        Succeeded(await ChooseAsync(robert, slug, list, store.Id));

        Assert.True((await host.InAsync(sam, slug, provider => provider.GetRequiredService<IStoreFacade>().DeleteAsync(store.Id, None))).Succeeded);

        var read = Succeeded(await ReadAsync(robert, slug, list));
        Assert.Null(read.Store);
        Assert.Equal("Produce", read.Aisles[0].Name);
        Assert.Empty(await host.RowsAsync<StoreAisle>());
        Refused(await ChooseAsync(robert, slug, list, store.Id), StoreErrorCodes.NotFound);
    }

    [Fact]
    public async Task Another_households_stores_are_not_there_whatever_id_is_sent()
    {
        await host.CatalogFilledAsync();
        var ours = Succeeded(await CreateStoreAsync(robert, slug, "Corner shop"));
        var theirs = await host.SharedAsync(alex, "Household B", "Alex");
        var theirList = Assert.Single(Succeeded(await ListsAsync(alex, theirs)).Lists).Id;

        Assert.Empty(Succeeded(await In(alex, theirs, provider => provider.GetRequiredService<IStoreFacade>().ListAsync(None))).Stores);
        Refused(await UpdateStoreAsync(alex, theirs, ours.Id, "Mine now", ["frozen"], ours.Version), StoreErrorCodes.NotFound);
        Refused(await In(alex, theirs, async provider =>
        {
            var deleted = await provider.GetRequiredService<IStoreFacade>().DeleteAsync(ours.Id, None);
            return deleted.Succeeded ? OperationResult<bool>.Success(true) : deleted.Error!;
        }), StoreErrorCodes.NotFound);
        Refused(await ChooseAsync(alex, theirs, theirList, ours.Id), StoreErrorCodes.NotFound);
        Refused(await ChooseAsync(alex, theirs, list, null), ShoppingListErrorCodes.ListNotFound);

        // A name Household A uses is free in Household B, and A's store is as it was.
        Assert.Equal("Corner shop", Succeeded(await CreateStoreAsync(alex, theirs, "Corner shop")).Name);
        var still = Assert.Single(Succeeded(await In(robert, slug, provider => provider.GetRequiredService<IStoreFacade>().ListAsync(None))).Stores);
        Assert.Equal((ours.Id, "Corner shop", 1), (still.Id, still.Name, still.Version));
    }

    [Fact]
    public async Task A_closed_household_takes_its_stores_with_it()
    {
        await host.CatalogFilledAsync();
        var alone = await host.SharedAsync(alex, "Alone", "Alex");
        var store = Succeeded(await CreateStoreAsync(alex, alone, "Corner shop"));
        var theirList = Assert.Single(Succeeded(await ListsAsync(alex, alone)).Lists).Id;
        Succeeded(await UpdateStoreAsync(alex, alone, store.Id, "Corner shop", ["frozen"], store.Version));
        Succeeded(await ChooseAsync(alex, alone, theirList, store.Id));

        Assert.True((await host.Leave(alex, alone)).Succeeded);

        Assert.DoesNotContain(await host.RowsAsync<Store>(), row => row.Id == store.Id);
        Assert.DoesNotContain(await host.RowsAsync<StoreAisle>(), row => row.StoreId == store.Id);
    }

    [Fact]
    public async Task An_aisle_catalog_adds_later_is_read_on_the_next_refresh_and_until_then_its_things_are_under_other()
    {
        await host.CatalogFilledAsync();
        await AddedAsync(robert, slug, list, Supper());
        var sumac = FakeCatalog.Ingredient("sumac", "world-foods");
        Assert.Equal(DeliveryKind.Completed, (await host.Host.DeliverAsync(Changed(sumac))).Kind);
        Assert.Contains("Other: Sumac, A handful of something green", Walk(Succeeded(await ReadAsync(robert, slug, list))));

        host.Catalog.Aisles.Insert(12, new CatalogAisleUpdate("world-foods", "World foods", 12));
        host.Catalog.Aisles[^1] = host.Catalog.Aisles[^1] with { Position = 13 };
        Assert.Equal(2, await host.Host.InScopeAsync(provider => provider.GetRequiredService<ICatalogCopyFacade>().RefreshAislesAsync(None)));

        Assert.Equal(["World foods: Sumac", "Other: A handful of something green"], Walk(Succeeded(await ReadAsync(robert, slug, list))).TakeLast(2));
    }

    [Fact]
    public async Task Until_catalogs_aisles_are_read_an_order_is_not_refused_as_the_cooks_mistake_and_a_rename_still_saves()
    {
        var store = Succeeded(await CreateStoreAsync(robert, slug, "Corner shop"));

        Refused(await UpdateStoreAsync(robert, slug, store.Id, "Corner shop", ["frozen"], store.Version), StoreErrorCodes.AislesUnavailable);
        var renamed = Succeeded(await In(robert, slug, provider => provider.GetRequiredService<IStoreFacade>()
            .UpdateAsync(store.Id, new UpdateStoreViewModel("The corner shop", null, store.Version), None)));
        Assert.Equal(("The corner shop", 2), (renamed.Name, renamed.Version));
    }

    [Fact]
    public async Task A_rename_that_leaves_the_order_out_keeps_it_and_an_empty_order_clears_it()
    {
        await host.CatalogFilledAsync();
        var store = Succeeded(await CreateStoreAsync(robert, slug, "Corner shop"));
        store = Succeeded(await UpdateStoreAsync(robert, slug, store.Id, "Corner shop", ["frozen", "other"], store.Version));

        var renamed = Succeeded(await In(robert, slug, provider => provider.GetRequiredService<IStoreFacade>()
            .UpdateAsync(store.Id, new UpdateStoreViewModel("Market", null, store.Version), None)));
        Assert.Equal(["frozen", "other", "produce"], renamed.Aisles.Take(3).Select(aisle => aisle.Key));

        var cleared = Succeeded(await UpdateStoreAsync(robert, slug, store.Id, "Market", [], renamed.Version));
        Assert.Equal("produce", cleared.Aisles[0].Key);
    }

    [Fact]
    public async Task A_page_of_catalog_with_one_ingredient_that_cannot_be_kept_keeps_the_rest()
    {
        host.Catalog.Ingredients.Add(new CatalogIngredientUpdate(Guid.NewGuid(), "broken", "active", null, 0, "produce"));

        await host.CatalogFilledAsync();

        var held = await host.RowsAsync<CatalogIngredient>();
        Assert.DoesNotContain(held, ingredient => ingredient.Key == "broken");
        Assert.Equal(host.Catalog.Ingredients.Count - 1, held.Count);
    }

    private static IngredientChangedV1 Changed(CatalogIngredientUpdate update) =>
        new(update.Id, update.Key, update.State, update.MergedIntoId, update.Version, [], [], Aisle: update.AisleKey);
}
