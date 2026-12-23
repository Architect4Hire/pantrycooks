using Microsoft.Extensions.DependencyInjection;
using PantryCooks.BuildingBlocks.Idempotency;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Household.Domain.Facade;
using PantryCooks.Household.Domain.Managers.Realtime;
using PantryCooks.Household.Domain.Managers.ShoppingLists;
using PantryCooks.Household.Domain.Managers.Stores;
using PantryCooks.Household.Tests.Support;
using static PantryCooks.Household.Tests.Support.HouseholdHost;

namespace PantryCooks.Household.Tests.Households;

/// <summary>
/// What the household's open pages are told, and when (SL-06, NF-05, RP.5.7). A notice is the facade's, after the write:
/// a refusal tells nobody, a replay tells nobody twice, and every notice names the household it was for and the member
/// who made the change by the name they chose there — never an account id, and never anything of the list itself.
/// </summary>
public sealed class LiveNoticeTests : IAsyncLifetime
{
    private static readonly CancellationToken None = CancellationToken.None;

    private readonly Guid robert = Guid.CreateVersion7();
    private readonly Guid sam = Guid.CreateVersion7();

    private HouseholdHost host = null!;
    private string slug = null!;
    private Guid listId;

    public async ValueTask InitializeAsync()
    {
        host = await CreateAsync();
        slug = await host.SharedAsync(robert);
        await host.JoinedAsync(robert, slug, sam, "Sam");
        listId = Succeeded(await In(robert, lists => lists.ListsAsync(None))).Lists[0].Id;
        host.Live.Told.Clear();
    }

    public async ValueTask DisposeAsync() => await host.DisposeAsync();

    private Task<OperationResult<T>> In<T>(Guid account, Func<IShoppingListFacade, Task<OperationResult<T>>> call) =>
        host.InAsync(account, slug, provider => call(provider.GetRequiredService<IShoppingListFacade>()));

    private Task<IdempotentOutcome<AddedToListServiceModel>> TypeAsync(Guid account, string text, string? key = null) =>
        host.AsAsync(account, async provider =>
        {
            var entered = await provider.GetRequiredService<IHouseholdAccessFacade>().EnterAsync(slug, None);
            Assert.True(entered.Succeeded);
            return await provider.GetRequiredService<IShoppingListFacade>()
                .AddItemAsync(listId, new AddItemToListViewModel(text, null), key, None);
        });

    [Fact]
    public async Task Every_change_to_a_list_tells_the_household_once_who_made_it()
    {
        var typed = await TypeAsync(sam, "paper towels");
        Assert.True(typed.Result.Succeeded);
        var lineId = typed.Result.Value.List.Lines[0].Id;

        Assert.True(Succeeded(await In(robert, lists => lists.CheckLinesAsync(
            listId, new CheckShoppingLinesViewModel([lineId], true), None))).Ticked == 1);
        Assert.True((await In(robert, lists => lists.RenameListAsync(
            listId, new ShoppingListNameViewModel("The weekly shop"), None))).Succeeded);
        Assert.True((await In(robert, lists => lists.CreateListAsync(new ShoppingListNameViewModel("Costco"), None))).Succeeded);

        // One notice each, in order, and every one of them about this household and no other.
        Assert.Single(host.Live.Told.Select(told => told.HouseholdId).Distinct());
        Assert.Equal(
            [
                (HouseholdChangeKinds.List, (Guid?)listId, "Sam"),
                (HouseholdChangeKinds.List, listId, "Robert"),
                (HouseholdChangeKinds.List, listId, "Robert"),
                (HouseholdChangeKinds.Lists, null, "Robert"),
            ],
            host.Live.Told.Select(told => (told.Notice.Change, told.Notice.ListId, told.Notice.By)));
    }

    [Fact]
    public async Task A_refused_write_tells_nobody_because_nothing_changed()
    {
        // A name another list has, a list that is not there, and a line that is not on it.
        Assert.True((await In(robert, lists => lists.CreateListAsync(new ShoppingListNameViewModel("Costco"), None))).Succeeded);
        host.Live.Told.Clear();

        Assert.False((await In(robert, lists => lists.CreateListAsync(new ShoppingListNameViewModel("costco"), None))).Succeeded);
        Assert.False((await In(robert, lists => lists.GetAsync(Guid.CreateVersion7(), None))).Succeeded);
        Assert.False((await In(robert, lists => lists.CheckLinesAsync(
            listId, new CheckShoppingLinesViewModel([Guid.CreateVersion7()], true), None))).Succeeded);
        Assert.False((await In(robert, lists => lists.ChooseStoreAsync(
            listId, new ChooseStoreViewModel(Guid.CreateVersion7()), None))).Succeeded);

        Assert.Empty(host.Live.Told);
    }

    [Fact]
    public async Task A_replayed_add_tells_nobody_a_second_time()
    {
        var key = Guid.CreateVersion7().ToString();
        var first = await TypeAsync(sam, "dish soap", key);
        var again = await TypeAsync(sam, "dish soap", key);

        Assert.True(first is { Replayed: false, Result.Succeeded: true });
        Assert.True(again is { Replayed: true, Result.Succeeded: true });

        // The household was told the first time, and nothing has changed since.
        Assert.Single(host.Live.Told);
    }

    [Fact]
    public async Task A_change_to_the_household_stores_tells_the_household_about_its_stores()
    {
        var made = await host.InAsync(robert, slug, provider => provider.GetRequiredService<IStoreFacade>()
            .CreateAsync(new CreateStoreViewModel("Corner shop"), None));
        Assert.True(made.Succeeded);

        Assert.Equal(
            (HouseholdChangeKinds.Stores, (Guid?)null, "Robert"),
            host.Live.Told.Select(told => (told.Notice.Change, told.Notice.ListId, told.Notice.By)).Single());
    }

    [Fact]
    public async Task A_transport_that_is_broken_costs_the_notice_and_never_the_write()
    {
        host.Live.Broken = true;

        var typed = await TypeAsync(sam, "paper towels");

        // The line is on the list, and the answer says so: a cook's tick is saved whether or not the other devices hear
        // of it, and their next read is what puts them right.
        Assert.True(typed.Result.Succeeded);
        Assert.Equal("paper towels", typed.Result.Value.List.Lines.Single().Label);
        Assert.Single(host.Live.Told);

        // And the next change, with the transport still broken, is written too.
        host.Live.Told.Clear();
        var again = await TypeAsync(sam, "dish soap");
        Assert.True(again.Result.Succeeded);
        Assert.Equal(2, again.Result.Value.List.Lines.Count);
    }

    [Fact]
    public async Task A_notice_carries_no_part_of_the_list_and_no_account_id()
    {
        var typed = await TypeAsync(sam, "paper towels");
        Assert.True(typed.Result.Succeeded);

        // Three fields, and every one of them is the server's own: a kind, a list id, and a name chosen in this
        // household. There is nowhere in it for a line, a label, an amount or an account to travel.
        var (_, notice) = Assert.Single(host.Live.Told);
        Assert.Equal(3, typeof(HouseholdLiveNotice).GetProperties().Length);
        Assert.DoesNotContain("paper towels", notice.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(sam.ToString(), notice.ToString(), StringComparison.OrdinalIgnoreCase);
    }
}
