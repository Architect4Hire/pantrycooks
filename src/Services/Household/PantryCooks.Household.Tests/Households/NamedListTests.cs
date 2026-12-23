using Microsoft.Extensions.DependencyInjection;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Household.Domain.Facade;
using PantryCooks.Household.Domain.Managers.ShoppingLists;
using PantryCooks.Household.Tests.Support;
using PantryCooks.Recipes.Contracts;
using static PantryCooks.Household.Tests.Support.HouseholdHost;

namespace PantryCooks.Household.Tests.Households;

/// <summary>
/// Several named lists to a household (SL-05, RP.5.5): the weekly shop, Costco, the party. Anybody in the household makes,
/// renames and deletes them; names are one each, ignoring case; and one always stays.
/// </summary>
public sealed class NamedListTests : IAsyncLifetime
{
    private static readonly CancellationToken None = CancellationToken.None;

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

    private Task<OperationResult<T>> In<T>(Guid account, string household, Func<IShoppingListFacade, Task<OperationResult<T>>> call) =>
        host.InAsync(account, household, provider => call(provider.GetRequiredService<IShoppingListFacade>()));

    private Task<OperationResult<ShoppingListsServiceModel>> ListsAsync(Guid account, string household) =>
        In(account, household, lists => lists.ListsAsync(None));

    /// <summary>A new list, a second after the last thing, so "oldest first" is a fact and not a coin toss.</summary>
    private Task<OperationResult<ShoppingListSummaryServiceModel>> MakeListAsync(Guid account, string household, string? name)
    {
        host.Host.Clock.Advance(TimeSpan.FromSeconds(1));
        return In(account, household, lists => lists.CreateListAsync(new ShoppingListNameViewModel(name), None));
    }

    private Task<OperationResult<ShoppingListSummaryServiceModel>> RenameAsync(Guid account, string household, Guid listId, string? name) =>
        In(account, household, lists => lists.RenameListAsync(listId, new ShoppingListNameViewModel(name), None));

    private Task<OperationResult<bool>> DeleteAsync(Guid account, string household, Guid listId) =>
        In(account, household, async lists =>
        {
            var deleted = await lists.DeleteListAsync(listId, None);
            return deleted.Succeeded ? OperationResult<bool>.Success(true) : deleted.Error!;
        });

    private async Task<AddedToListServiceModel> AddAsync(Guid account, Guid listId, RecipeShoppingV1 recipe) =>
        Succeeded((await host.AsAsync(account, async provider =>
        {
            host.Host.Clock.Advance(TimeSpan.FromSeconds(1));
            Assert.True((await provider.GetRequiredService<IHouseholdAccessFacade>().EnterAsync(slug, None)).Succeeded);
            return await provider.GetRequiredService<IShoppingListFacade>().AddRecipeAsync(
                listId, new AddRecipeToListViewModel(recipe.RecipeId, null, null, [.. recipe.Lines.Select(line => line.LineId)]), null, None);
        })).Result);

    private RecipeShoppingV1 Pancakes() => host.Recipes.Publish(
        "Pancakes", FakeRecipes.Line("480 ml milk", "480 ml", "Milk", unit: "ml"), FakeRecipes.Line("3 eggs", "3", "Egg"));

    [Fact]
    public async Task A_household_makes_named_lists_each_with_its_own_lines()
    {
        var first = Assert.Single(Succeeded(await ListsAsync(robert, slug)).Lists);
        var costco = Succeeded(await MakeListAsync(sam, slug, "  Costco   run "));
        Assert.Equal(("Costco run", 0, 0), (costco.Name, costco.ToBuy, costco.Ticked));

        await AddAsync(robert, costco.Id, Pancakes());

        var lists = Succeeded(await ListsAsync(robert, slug)).Lists;
        Assert.Equal([(ShoppingListLimits.DefaultName, 0), ("Costco run", 2)], lists.Select(list => (list.Name, list.ToBuy)));
        Assert.Empty(Succeeded(await In(robert, slug, facade => facade.GetAsync(first.Id, None))).Lines);
        Assert.Equal(2, Succeeded(await In(sam, slug, facade => facade.GetAsync(costco.Id, None))).Lines.Count);
    }

    [Fact]
    public async Task Names_are_one_each_ignoring_case_and_a_household_keeps_twenty()
    {
        var first = Assert.Single(Succeeded(await ListsAsync(robert, slug)).Lists);
        Refused(await MakeListAsync(robert, slug, "SHOPPING LIST"), ShoppingListErrorCodes.NameTaken, "name");
        Refused(await MakeListAsync(robert, slug, "   "), ShoppingListErrorCodes.Invalid, "name");
        Refused(await MakeListAsync(robert, slug, new string('x', ShoppingListLimits.Name + 1)), ShoppingListErrorCodes.Invalid, "name");

        for (var count = 1; count < ShoppingListLimits.MaxLists; count++)
        {
            Succeeded(await MakeListAsync(robert, slug, $"List {count}"));
        }

        Refused(await MakeListAsync(sam, slug, "One too many"), ShoppingListErrorCodes.ListsFull);
        Assert.Equal(ShoppingListLimits.MaxLists, Succeeded(await ListsAsync(robert, slug)).Lists.Count);
        Assert.Equal(first.Id, Succeeded(await ListsAsync(robert, slug)).Lists[0].Id);
    }

    [Fact]
    public async Task A_list_is_renamed_by_anybody_and_never_to_another_lists_name()
    {
        var first = Assert.Single(Succeeded(await ListsAsync(robert, slug)).Lists);
        var party = Succeeded(await MakeListAsync(robert, slug, "Party"));

        Assert.Equal("Weekly shop", Succeeded(await RenameAsync(sam, slug, first.Id, "Weekly shop")).Name);
        Assert.Equal("PARTY", Succeeded(await RenameAsync(sam, slug, party.Id, "PARTY")).Name);
        Refused(await RenameAsync(sam, slug, party.Id, "weekly SHOP"), ShoppingListErrorCodes.NameTaken, "name");
        Refused(await RenameAsync(sam, slug, party.Id, ""), ShoppingListErrorCodes.Invalid, "name");
        Refused(await RenameAsync(sam, slug, Guid.NewGuid(), "Somewhere"), ShoppingListErrorCodes.ListNotFound);
    }

    [Fact]
    public async Task Deleting_a_list_takes_its_lines_and_leaves_the_others_and_the_last_one_always_stays()
    {
        var first = Assert.Single(Succeeded(await ListsAsync(robert, slug)).Lists);
        var party = Succeeded(await MakeListAsync(robert, slug, "Party"));
        await AddAsync(robert, first.Id, Pancakes());
        await AddAsync(sam, party.Id, Pancakes());

        Succeeded(await DeleteAsync(sam, slug, party.Id));

        Assert.Equal([first.Id], Succeeded(await ListsAsync(robert, slug)).Lists.Select(list => list.Id));
        Assert.All(await host.RowsAsync<ShoppingListLine>(), line => Assert.Equal(first.Id, line.ListId));
        Assert.Equal(2, (await host.RowsAsync<ShoppingListLine>()).Count);

        Refused(await DeleteAsync(robert, slug, first.Id), ShoppingListErrorCodes.Last);
        Refused(await DeleteAsync(robert, slug, party.Id), ShoppingListErrorCodes.ListNotFound);
        Refused(await In(robert, slug, facade => facade.GetAsync(party.Id, None)), ShoppingListErrorCodes.ListNotFound);
    }

    [Fact]
    public async Task Another_households_lists_are_never_renamed_or_deleted_and_its_names_are_its_own()
    {
        var ours = Assert.Single(Succeeded(await ListsAsync(robert, slug)).Lists);
        var party = Succeeded(await MakeListAsync(robert, slug, "Party"));
        var theirs = await host.SharedAsync(alex, "Household B", "Alex");
        Succeeded(await ListsAsync(alex, theirs));

        Refused(await RenameAsync(alex, theirs, ours.Id, "Mine now"), ShoppingListErrorCodes.ListNotFound);
        Refused(await DeleteAsync(alex, theirs, party.Id), ShoppingListErrorCodes.ListNotFound);
        Assert.Equal("Party", Succeeded(await MakeListAsync(alex, theirs, "Party")).Name);

        Assert.Equal([ShoppingListLimits.DefaultName, "Party"], Succeeded(await ListsAsync(robert, slug)).Lists.Select(list => list.Name));
        Assert.Equal(2, Succeeded(await ListsAsync(alex, theirs)).Lists.Count);
    }
}
