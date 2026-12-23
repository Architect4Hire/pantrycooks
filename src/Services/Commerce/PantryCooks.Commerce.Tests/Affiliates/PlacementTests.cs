using Microsoft.EntityFrameworkCore;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Commerce.Contracts;
using PantryCooks.Commerce.Domain;
using PantryCooks.Commerce.Domain.Managers.Affiliates;
using PantryCooks.Commerce.Tests.Support;

namespace PantryCooks.Commerce.Tests.Affiliates;

/// <summary>Which links a public page is told (GR-09, RP.4.6), and that the answer never depends on who asks.</summary>
public sealed class PlacementTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_recipe_is_told_the_links_for_what_it_uses_equipment_first_in_its_own_order()
    {
        await using var commerce = await CommerceHost.CreateAsync();
        var pot = await commerce.EquipmentAsync("dutch-oven");
        var wok = await commerce.EquipmentAsync("wok");
        var pepper = await commerce.IngredientAsync("black-pepper", "black pepper");
        await commerce.IngredientAsync("salt");

        await commerce.LinkedAsync(pepper, AffiliateSubjectKinds.Ingredient, "Aranya pepper", "Diaspora Co.", "https://spice.example.com/p");
        var potLink = await commerce.LinkedAsync(pot);
        await commerce.LinkedAsync(wok, product: "Carbon steel wok");

        // Salt has no link, so it is simply not in the answer.
        var links = await commerce.OnRecipeAsync("wok,dutch-oven", "salt,black-pepper");

        Assert.Equal(["Carbon steel wok", "Lodge 6-quart Dutch oven", "Aranya pepper"], links.Select(link => link.Product));
        Assert.Equal(
            new AffiliateLinkServiceModel(
                potLink.Id, "Lodge 6-quart Dutch oven", "Amazon", "https://shop.example.com/dutch-oven?tag=pantrycooks-20",
                AffiliateSubjectKinds.Equipment, "Dutch oven"),
            links[1]);
        Assert.Equal((AffiliateSubjectKinds.Ingredient, "black pepper"), (links[2].SubjectKind, links[2].Subject));
    }

    [Fact]
    public async Task A_recipe_shows_one_link_for_each_thing_the_newest_active_one()
    {
        await using var commerce = await CommerceHost.CreateAsync();
        var pot = await commerce.EquipmentAsync("dutch-oven");
        await commerce.LinkedAsync(pot, product: "The first pot");
        var second = await commerce.LinkedAsync(pot, product: "The second pot");

        Assert.Equal("The second pot", Assert.Single(await commerce.OnRecipeAsync("dutch-oven")).Product);

        // Turned off, it gives its place back to the one before it.
        await commerce.TurnedOffAsync(second);
        Assert.Equal("The first pot", Assert.Single(await commerce.OnRecipeAsync("dutch-oven")).Product);
    }

    [Fact]
    public async Task A_recipe_is_never_told_more_than_six()
    {
        await using var commerce = await CommerceHost.CreateAsync();
        var keys = Enumerable.Range(1, 8).Select(number => $"pan-{number}").ToList();
        foreach (var key in keys)
        {
            await commerce.LinkedAsync(await commerce.EquipmentAsync(key), product: key);
        }

        var links = await commerce.OnRecipeAsync(string.Join(',', keys));
        Assert.Equal(keys.Take(AffiliateLimits.MaxOnRecipe), links.Select(link => link.Product));
    }

    [Fact]
    public async Task A_recipe_with_nothing_to_buy_and_one_asking_about_nothing_are_told_nothing()
    {
        await using var commerce = await CommerceHost.CreateAsync();
        await commerce.LinkedAsync(await commerce.EquipmentAsync("dutch-oven"));

        Assert.Empty(await commerce.OnRecipeAsync());
        Assert.Empty(await commerce.OnRecipeAsync("wok", "dutch-oven"));
    }

    [Fact]
    public async Task A_link_follows_a_merge_whichever_name_the_recipe_still_uses()
    {
        await using var commerce = await CommerceHost.CreateAsync();
        var casserole = await commerce.EquipmentAsync("casserole-pot");
        var pot = await commerce.EquipmentAsync("dutch-oven");
        var link = await commerce.LinkedAsync(casserole);

        await commerce.EquipmentAsync("casserole-pot", state: TaxonomyTermStates.Merged, version: 2, id: casserole, into: pot);

        // A recipe Recipes has already moved names the survivor; one it has not yet names the old term.
        foreach (var key in new[] { "dutch-oven", "casserole-pot", "casserole-pot,dutch-oven" })
        {
            var shown = Assert.Single(await commerce.OnRecipeAsync(key));
            Assert.Equal((link.Id, "Dutch oven"), (shown.Id, shown.Subject));
        }
    }

    [Fact]
    public async Task An_ingredients_link_follows_its_merge_too()
    {
        await using var commerce = await CommerceHost.CreateAsync();
        var courgette = await commerce.IngredientAsync("courgette");
        var zucchini = await commerce.IngredientAsync("zucchini");
        await commerce.LinkedAsync(courgette, AffiliateSubjectKinds.Ingredient, "Seeds", "A shop");

        await commerce.IngredientAsync("courgette", state: IngredientStates.Merged, version: 2, id: courgette, into: zucchini);

        Assert.Equal("Zucchini", Assert.Single(await commerce.OnRecipeAsync(ingredients: "zucchini")).Subject);
        Assert.Equal("Zucchini", Assert.Single(await commerce.OnRecipeAsync(ingredients: "courgette")).Subject);
    }

    [Fact]
    public async Task Something_retired_is_sold_on_no_recipe_that_still_names_it_and_still_in_an_article()
    {
        await using var commerce = await CommerceHost.CreateAsync();
        var fruit = await commerce.IngredientAsync("dragon-fruit");
        var link = await commerce.LinkedAsync(fruit, AffiliateSubjectKinds.Ingredient, "A fruit", "A shop");
        await commerce.IngredientAsync("dragon-fruit", state: IngredientStates.Retired, version: 2, id: fruit);

        // The page and the desk give one answer.
        Assert.Empty(await commerce.OnRecipeAsync(ingredients: "dragon-fruit"));
        Assert.False((await commerce.Desk(desk => desk.GetAsync(link.Id, Cancel))).Value!.OnRecipes);

        // A writer placed it in an article on purpose, and only turning it off takes it out.
        Assert.Single((await commerce.Page(page => page.ByIdAsync(link.Id.ToString(), Cancel))).Value!.Links);
    }

    [Fact]
    public async Task An_article_is_told_its_links_in_the_order_it_names_them_without_the_ones_that_are_off()
    {
        await using var commerce = await CommerceHost.CreateAsync();
        var pot = await commerce.EquipmentAsync("dutch-oven");
        var one = await commerce.LinkedAsync(pot, product: "One");
        var two = await commerce.LinkedAsync(pot, product: "Two");
        var off = await commerce.TurnedOffAsync(await commerce.LinkedAsync(pot, product: "Off"));

        // Both of a roundup's pots, unlike a recipe's one.
        var read = await commerce.Page(page => page.ByIdAsync($"{two.Id},{off.Id},{Guid.CreateVersion7()},{one.Id}", Cancel));

        Assert.Equal(["Two", "One"], read.Value!.Links.Select(link => link.Product));
    }

    [Fact]
    public async Task A_read_of_something_that_is_not_an_id_or_of_too_many_is_refused()
    {
        await using var commerce = await CommerceHost.CreateAsync();
        var many = string.Join(',', Enumerable.Range(0, AffiliateLimits.MaxIds + 1).Select(_ => Guid.CreateVersion7()));
        var most = string.Join(',', Enumerable.Range(0, AffiliateLimits.MaxAsked + 1).Select(number => $"pan-{number}"));

        CommerceHost.Refused(await commerce.Page(page => page.ByIdAsync("not-an-id", Cancel)), AffiliateErrorCodes.ReadInvalid, "ids");
        CommerceHost.Refused(await commerce.Page(page => page.ByIdAsync(many, Cancel)), AffiliateErrorCodes.ReadInvalid, "ids");
        CommerceHost.Refused(await commerce.Page(page => page.ForRecipeAsync(most, null, Cancel)), AffiliateErrorCodes.ReadInvalid, "equipment");
        CommerceHost.Refused(await commerce.Page(page => page.ForRecipeAsync(null, most, Cancel)), AffiliateErrorCodes.ReadInvalid, "ingredients");
    }

    [Fact]
    public async Task Two_accounts_and_a_visitor_are_answered_exactly_alike()
    {
        await using var commerce = await CommerceHost.CreateAsync();
        await commerce.LinkedAsync(await commerce.EquipmentAsync("dutch-oven"));

        commerce.Caller.SignedIn(Guid.CreateVersion7());
        var one = await commerce.OnRecipeAsync("dutch-oven");
        commerce.Caller.SignedIn(Guid.CreateVersion7());
        var other = await commerce.OnRecipeAsync("dutch-oven");
        commerce.Caller.Anonymous();
        var visitor = await commerce.OnRecipeAsync("dutch-oven");

        Assert.Equal(one, other);
        Assert.Equal(one, visitor);
    }

    [Fact]
    public void A_link_has_nowhere_to_keep_or_carry_an_account()
    {
        // "Links carry no account data" as a shape: no column of the link's and no field of a public answer names an
        // account, a person or a household.
        using var context = new CommerceDbContext(new DbContextOptionsBuilder<CommerceDbContext>().UseSqlServer().Options);
        var columns = context.Model.FindEntityType(typeof(AffiliateLink))!.GetProperties().Select(property => property.Name);
        var fields = typeof(AffiliateLinkServiceModel).GetProperties().Select(property => property.Name);

        Assert.DoesNotContain(
            columns.Concat(fields),
            name => new[] { "Account", "User", "Author", "Household", "Email", "Session" }
                .Any(word => name.Contains(word, StringComparison.OrdinalIgnoreCase)));
    }
}
