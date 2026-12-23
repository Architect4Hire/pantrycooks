using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PantryCooks.BuildingBlocks.Idempotency;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Household.Domain.Facade;
using PantryCooks.Household.Domain.Gateways.Catalog;
using PantryCooks.Household.Domain.Managers.Catalog;
using PantryCooks.Household.Domain.Managers.ShoppingLists;
using PantryCooks.Household.Tests.Support;
using PantryCooks.Recipes.Contracts;
using static PantryCooks.Household.Tests.Support.HouseholdHost;

namespace PantryCooks.Household.Tests.Households;

/// <summary>
/// Free-text and non-food items (SL-07, RP.5.6): what a cook types goes on the list as they wrote it, and is an ingredient
/// only when the cook chose one for it — never because the words happen to match.
/// </summary>
public sealed class TypedItemTests : IAsyncLifetime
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
        await host.CatalogFilledAsync();
        slug = await host.SharedAsync(robert);
        await host.JoinedAsync(robert, slug, sam, "Sam");
        list = await ListIdAsync(robert, slug);
    }

    public async ValueTask DisposeAsync() => await host.DisposeAsync();

    private async Task<Guid> ListIdAsync(Guid account, string household) =>
        Succeeded(await host.InAsync(account, household, provider =>
            provider.GetRequiredService<IShoppingListFacade>().ListsAsync(None))).Lists[0].Id;

    private Task<OperationResult<ShoppingListServiceModel>> ReadAsync(Guid account, string household, Guid listId) =>
        host.InAsync(account, household, provider => provider.GetRequiredService<IShoppingListFacade>().GetAsync(listId, None));

    private Task<IdempotentOutcome<AddedToListServiceModel>> TypeAsync(
        Guid account, string? text, string? ingredientKey = null, string? key = null, string? household = null, Guid? listId = null) =>
        host.AsAsync(account, async provider =>
        {
            host.Host.Clock.Advance(TimeSpan.FromSeconds(1));
            Assert.True((await provider.GetRequiredService<IHouseholdAccessFacade>().EnterAsync(household ?? slug, None)).Succeeded);
            return await provider.GetRequiredService<IShoppingListFacade>().AddItemAsync(
                listId ?? list, new AddItemToListViewModel(text, ingredientKey), key, None);
        });

    private async Task<ShoppingListServiceModel> TypedAsync(Guid account, string text, string? ingredientKey = null)
    {
        var added = (await TypeAsync(account, text, ingredientKey)).Result;
        Assert.True(added.Succeeded, added.Error?.Code);
        Assert.Equal(1, added.Value!.Added);
        return added.Value.List;
    }

    private async Task AddPancakesAsync()
    {
        var recipe = host.Recipes.Publish("Pancakes", FakeRecipes.Line("480 ml milk", "480 ml", "Milk", unit: "ml"));
        var added = await host.AsAsync(robert, async provider =>
        {
            host.Host.Clock.Advance(TimeSpan.FromSeconds(1));
            Assert.True((await provider.GetRequiredService<IHouseholdAccessFacade>().EnterAsync(slug, None)).Succeeded);
            return await provider.GetRequiredService<IShoppingListFacade>().AddRecipeAsync(
                list, new AddRecipeToListViewModel(recipe.RecipeId, null, null, [recipe.Lines[0].LineId]), null, None);
        });
        Assert.True(added.Result.Succeeded);
    }

    [Fact]
    public async Task What_a_cook_types_goes_on_as_they_wrote_it_and_stands_alone_under_other()
    {
        var read = await TypedAsync(sam, "  2 packs   of paper towels ");
        read = await TypedAsync(robert, "Dish soap");

        // Kept as typed, each run of space one space; nothing parsed out of it, no recipe, nobody's ingredient.
        Assert.Equal([("2 packs of paper towels", null, null), ("Dish soap", null, null)],
            read.Lines.Select(line => (line.Label, line.Amount, line.Recipe)));
        var rows = await host.RowsAsync<ShoppingListLine>();
        Assert.All(rows, row => Assert.Equal((null, null, null, null, false), (row.IngredientKey, row.IngredientName, row.QuantityKind, row.Unit, row.PlainCount)));
        Assert.Equal([sam, robert], rows.OrderBy(row => row.AddedAt).Select(row => row.AddedByAccountId!.Value));

        // Two things to buy, each its own item, both in "Other" — never hidden.
        Assert.Equal((2, 0), (read.ToBuy, read.Ticked));
        Assert.Equal(["2 packs of paper towels", "Dish soap"], read.Items.Select(item => item.Name));
        Assert.All(read.Items, item => Assert.Equal((CatalogCopyLimits.OtherAisle, null, null), (item.Aisle, item.Entries.Single().Words, item.Entries.Single().Amount)));
        Assert.Equal(CatalogCopyLimits.OtherAisle, Assert.Single(read.Aisles).Key);
        Assert.Empty(read.Recipes);
    }

    [Fact]
    public async Task Words_that_name_an_ingredient_are_not_matched_to_it_unless_the_cook_chose_it()
    {
        await AddPancakesAsync();
        var read = await TypedAsync(robert, "milk");

        // "milk" typed is not the recipe's milk: two items, the typed one in "Other", nothing added up.
        Assert.Equal([("Milk", "dairy-eggs"), ("milk", CatalogCopyLimits.OtherAisle)], read.Items.Select(item => (item.Name, item.Aisle)));
        Assert.Null((await host.RowsAsync<ShoppingListLine>()).Single(row => row.Label == "milk").IngredientKey);
    }

    [Fact]
    public async Task A_chosen_ingredient_puts_the_words_under_it_in_its_aisle_beside_what_recipes_asked_for()
    {
        await AddPancakesAsync();
        await TypedAsync(sam, "whole milk, the big one", "milk");
        var read = await TypedAsync(robert, "MILK", "milk");

        // One item, Milk, in its aisle: the recipe's amount and both typed lines, none of them added up into another.
        var milk = Assert.Single(read.Items);
        Assert.Equal(("Milk", "dairy-eggs"), (milk.Name, milk.Aisle));
        Assert.Equal(
            [(null, "480 ml", "Pancakes"), ("whole milk, the big one", null, null), (null, null, null)],
            milk.Entries.Select(entry => (entry.Words, entry.Amount, entry.From.Single().Recipe?.Title)));
        Assert.Equal(3, read.ToBuy);

        // The words the cook typed are kept, and the ingredient is the name Household's copy of Catalog holds.
        var typed = (await host.RowsAsync<ShoppingListLine>()).Where(row => row.RecipeId is null).OrderBy(row => row.AddedAt).ToList();
        Assert.Equal([("whole milk, the big one", "milk", "Milk"), ("MILK", "milk", "Milk")],
            typed.Select(row => (row.Label, row.IngredientKey, row.IngredientName)));
    }

    [Fact]
    public async Task A_merged_ingredient_is_added_as_its_survivor()
    {
        var flour = host.Catalog.Ingredients.Single(ingredient => ingredient.Key == "flour");
        host.Catalog.Ingredients.Add(new CatalogIngredientUpdate(Guid.NewGuid(), "plain-flour", CatalogCopyLimits.Merged, flour.Id, 2, null));
        await host.CatalogFilledAsync();

        var read = await TypedAsync(robert, "plain flour", "plain-flour");

        Assert.Equal(("Flour", "baking"), (Assert.Single(read.Items).Name, read.Items[0].Aisle));
        Assert.Equal("flour", Assert.Single(await host.RowsAsync<ShoppingListLine>()).IngredientKey);
    }

    [Fact]
    public async Task An_ingredient_the_list_cannot_name_is_refused_and_nothing_is_added()
    {
        host.Catalog.Ingredients.Add(new CatalogIngredientUpdate(Guid.NewGuid(), "lovage", "retired", null, 1, "produce", "Lovage"));
        await host.CatalogFilledAsync();

        Refused((await TypeAsync(robert, "lovage", "lovage")).Result, ShoppingListErrorCodes.IngredientUnknown, "ingredientKey");
        Refused((await TypeAsync(robert, "sumac", "sumac")).Result, ShoppingListErrorCodes.IngredientUnknown, "ingredientKey");
        Refused((await TypeAsync(robert, "sumac", new string('s', CatalogCopyLimits.Key + 1))).Result, ShoppingListErrorCodes.IngredientUnknown, "ingredientKey");
        Assert.Empty(await host.RowsAsync<ShoppingListLine>());

        // A blank choice is no choice: the words go on as words.
        Assert.Null(Assert.Single((await TypedAsync(robert, "sumac", "  ")).Items).Entries.Single().Words);
    }

    [Fact]
    public async Task Nothing_typed_too_much_typed_or_a_list_that_is_not_here_is_refused()
    {
        Refused((await TypeAsync(robert, null)).Result, ShoppingListErrorCodes.Invalid, "text");
        Refused((await TypeAsync(robert, "   ")).Result, ShoppingListErrorCodes.Invalid, "text");
        Refused((await TypeAsync(robert, new string('a', ShoppingListLimits.Typed + 1))).Result, ShoppingListErrorCodes.Invalid, "text");
        Refused((await TypeAsync(robert, "bread", listId: Guid.NewGuid())).Result, ShoppingListErrorCodes.ListNotFound);
        Assert.Empty(await host.RowsAsync<ShoppingListLine>());

        await TypedAsync(robert, new string('a', ShoppingListLimits.Typed));
    }

    [Fact]
    public async Task A_full_list_takes_nothing_more()
    {
        var many = host.Recipes.Publish("Feast", [.. Enumerable.Range(0, 200).Select(index => FakeRecipes.Line($"{index} thing"))]);
        for (var add = 0; add < 2; add++)
        {
            var added = await host.AsAsync(robert, async provider =>
            {
                Assert.True((await provider.GetRequiredService<IHouseholdAccessFacade>().EnterAsync(slug, None)).Succeeded);
                return await provider.GetRequiredService<IShoppingListFacade>().AddRecipeAsync(
                    list, new AddRecipeToListViewModel(many.RecipeId, null, null, [.. many.Lines.Select(line => line.LineId)]), null, None);
            });
            Assert.True(added.Result.Succeeded);
        }

        for (var typed = 0; typed < 100; typed++)
        {
            await TypedAsync(robert, $"thing {typed}");
        }

        Refused((await TypeAsync(robert, "one more")).Result, ShoppingListErrorCodes.Full);
        Assert.Equal(ShoppingListLimits.MaxLines, (await host.RowsAsync<ShoppingListLine>()).Count);
    }

    [Fact]
    public async Task A_second_press_with_the_same_key_adds_nothing_more()
    {
        var first = await TypeAsync(robert, "bin bags", key: "add-bin-bags");
        var replay = await TypeAsync(robert, "bin bags", key: "add-bin-bags");

        Assert.False(first.Replayed);
        Assert.True(replay.Replayed);
        Assert.Single(await host.RowsAsync<ShoppingListLine>());

        // The same words spaced differently are the same press.
        Assert.True((await TypeAsync(robert, "  bin   bags ", key: "add-bin-bags")).Replayed);

        // The same key for something else is the client's mistake, not a second add.
        Assert.False((await TypeAsync(robert, "bin liners", key: "add-bin-bags")).Result.Succeeded);
        Assert.Single(await host.RowsAsync<ShoppingListLine>());
    }

    [Fact]
    public async Task A_typed_line_is_ticked_off_and_taken_off_like_any_other()
    {
        var read = await TypedAsync(robert, "paper towels");
        var line = Assert.Single(read.Lines);

        var ticked = Succeeded(await host.InAsync(sam, slug, provider => provider.GetRequiredService<IShoppingListFacade>()
            .CheckAsync(list, line.Id, new CheckShoppingLineViewModel(true), None)));
        Assert.True(ticked.Checked);

        Assert.True((await host.InAsync(sam, slug, provider =>
            provider.GetRequiredService<IShoppingListFacade>().RemoveAsync(list, line.Id, None))).Succeeded);
        Assert.Empty(Succeeded(await ReadAsync(robert, slug, list)).Lines);
    }

    [Fact]
    public async Task Another_household_cannot_type_onto_this_households_list_or_read_it()
    {
        await TypedAsync(robert, "paper towels");
        var theirs = await host.SharedAsync(alex, "The Neighbours", "Alex");

        // Alex's own household, this household's list: the list is not in theirs.
        Refused((await TypeAsync(alex, "dish soap", household: theirs, listId: list)).Result, ShoppingListErrorCodes.ListNotFound);
        Refused(await ReadAsync(alex, theirs, list), ShoppingListErrorCodes.ListNotFound);

        // And their own list holds only what they typed.
        var own = await ListIdAsync(alex, theirs);
        await TypeAsync(alex, "dish soap", household: theirs, listId: own);
        Assert.Equal(["dish soap"], Succeeded(await ReadAsync(alex, theirs, own)).Lines.Select(line => line.Label));
        Assert.Equal(["paper towels"], Succeeded(await ReadAsync(robert, slug, list)).Lines.Select(line => line.Label));
    }

    [Fact]
    public async Task The_copy_keeps_each_ingredients_name_and_fills_one_it_was_never_told()
    {
        var milk = host.Catalog.Ingredients.Single(ingredient => ingredient.Key == "milk");
        Assert.Equal("Milk", (await host.RowsAsync<CatalogIngredient>()).Single(row => row.Id == milk.Id).Name);

        // A copy kept before RP.5.6 had no names; the next read of the same version fills the name and moves nothing else.
        await host.Host.QueryAsync(context => context.CatalogIngredients.Where(row => row.Id == milk.Id)
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.Name, (string?)null).SetProperty(row => row.AisleKey, "beverages")));
        Assert.True(await host.CatalogFilledAsync() >= 1);
        var filled = (await host.RowsAsync<CatalogIngredient>()).Single(row => row.Id == milk.Id);
        Assert.Equal(("Milk", "beverages"), (filled.Name, filled.AisleKey));

        // A rename reaches the copy by event, as an aisle does.
        var renamed = new IngredientChangedV1(
            milk.Id, "milk", "active", null, 2, [new IngredientNameV1("fr-FR", "Lait", null), new IngredientNameV1("en-US", "Whole milk", null)],
            [], Aisle: "dairy-eggs");
        Assert.Equal(DeliveryKind.Completed, (await host.Host.DeliverAsync(renamed)).Kind);
        Assert.Equal("Whole milk", (await host.RowsAsync<CatalogIngredient>()).Single(row => row.Id == milk.Id).Name);
    }

    [Fact]
    public void The_name_is_the_default_locales_singular_and_none_is_none()
    {
        IngredientNameV1[] names = [new("fr-FR", "Lait", null), new("en-US", "  Milk ", "Milks")];
        Assert.Equal("Milk", CatalogGateway.Map(new IngredientChangedV1(Guid.NewGuid(), "milk", "active", null, 1, names, [])).Name);
        Assert.Null(CatalogGateway.Map(new IngredientChangedV1(Guid.NewGuid(), "milk", "merged", Guid.NewGuid(), 2, [], [])).Name);
        Assert.Null(CatalogGateway.Map(new IngredientV1(Guid.NewGuid(), "lait", "active", null, 1, [new("fr-FR", "Lait", null)], [])).Name);
        Assert.Equal("a name too long", new CatalogIngredientUpdate(Guid.NewGuid(), "milk", "active", null, 1, null, new string('m', CatalogCopyLimits.Name + 1)).Problem());
    }
}
