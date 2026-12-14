using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Recipes.Domain.Managers.Ingredients;
using PantryCooks.Recipes.Domain.Managers.Parsing;
using PantryCooks.Recipes.Domain.Managers.Recipes;
using PantryCooks.Recipes.Domain.Managers.Tags;
using PantryCooks.Recipes.Tests.Support;
using static PantryCooks.Recipes.Tests.Support.TestIngredients;

namespace PantryCooks.Recipes.Tests.Recipes;

/// <summary>
/// A recipe's diet tags and allergen flags (RP.1.9, RC-07): computed from its ingredients on every read, "not confirmed"
/// whenever any ingredient is unknown — never "free of" — and overridden only by a moderator, with a reason, on the
/// record (PC-149..PC-152).
/// </summary>
public class TagTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    private static string StateOf(AdminRecipeServiceModel recipe, string tag) =>
        recipe.Tags.Diets.Concat(recipe.Tags.Allergens).Single(each => each.Key == tag).State;

    private static AdminRecipeTagServiceModel TagOf(AdminRecipeServiceModel recipe, string tag) =>
        recipe.Tags.Diets.Concat(recipe.Tags.Allergens).Single(each => each.Key == tag);

    private static async Task<RecipesHost> KitchenAsync()
    {
        var recipes = await RecipesHost.CreateAsync();
        foreach (var ingredient in new[]
        {
            Reviewed("rice", "rice"),
            Reviewed("carrot", "carrot", "carrots"),
            Reviewed("butter", "butter", contains: ["milk"], unsuitable: ["vegan"]),
            Reviewed("egg", "egg", "eggs", contains: ["eggs"], unsuitable: ["vegan"]),
            Reviewed("salmon", "salmon", contains: ["fish"], unsuitable: ["vegetarian", "vegan"]),
            Reviewed("shrimp", "shrimp", contains: ["crustacean-shellfish"], unsuitable: ["vegetarian", "vegan"]),
            Reviewed("almonds", "almond", "almonds", contains: ["tree-nuts"]),
            Reviewed("peanuts", "peanut", "peanuts", contains: ["peanuts"]),
            Reviewed("flour", "flour", contains: ["wheat"], unsuitable: ["gluten-free"]),
            Reviewed("tofu", "tofu", contains: ["soybeans"]),
            Reviewed("tahini", "tahini", contains: ["sesame"]),
            Reviewed("honey", "honey", unsuitable: ["vegan"]),
            Reviewed("barley", "barley", unsuitable: ["gluten-free"]),

            // Reviewed for nothing: Catalog has not answered. Every tag it touches is not confirmed.
            Ingredient("mystery-sauce", "mystery sauce", allergens: new Dictionary<string, string>(), diets: new Dictionary<string, string>()),
        })
        {
            Assert.Equal(IngredientApplication.Applied, await recipes.ApplyIngredientAsync(ingredient));
        }

        return recipes;
    }

    // ---- Each tag, from its ingredients ---------------------------------------------------------------------

    [Fact]
    public async Task A_recipe_of_reviewed_plants_is_free_of_every_allergen_and_suits_every_ingredient_diet()
    {
        await using var recipes = await KitchenAsync();
        var recipe = await recipes.WithLinesAsync("plain", "1 C rice", "2 carrots");

        Assert.All(recipe.Tags.Allergens, tag => Assert.Equal((RecipeTagStates.DoesNotContain, RecipeTagBases.Computed), (tag.State, tag.Basis)));
        foreach (var diet in new[] { "vegetarian", "vegan", "gluten-free", "dairy-free" })
        {
            Assert.Equal(RecipeTagStates.Suitable, StateOf(recipe, diet));
        }

        // Amounts decide these, and nutrition per serving does not exist yet (PC-150).
        Assert.Equal(RecipeTagStates.NotConfirmed, StateOf(recipe, "low-carb"));
        Assert.Equal(RecipeTagStates.NotConfirmed, StateOf(recipe, "high-protein"));
        Assert.True(TagOf(recipe, "low-carb").NeedsNutrition);
    }

    [Theory]
    [InlineData("1 Tbsp butter", "milk")]
    [InlineData("2 eggs", "eggs")]
    [InlineData("4 oz salmon", "fish")]
    [InlineData("4 oz shrimp", "crustacean-shellfish")]
    [InlineData("¼ C almonds", "tree-nuts")]
    [InlineData("¼ C peanuts", "peanuts")]
    [InlineData("1 C flour", "wheat")]
    [InlineData("8 oz tofu", "soybeans")]
    [InlineData("2 Tbsp tahini", "sesame")]
    public async Task Each_allergen_is_contained_by_the_line_whose_ingredient_contains_it(string line, string allergen)
    {
        await using var recipes = await KitchenAsync();
        var recipe = await recipes.WithLinesAsync("allergen", "1 C rice", line);

        var tag = TagOf(recipe, allergen);
        Assert.Equal(RecipeTagStates.Contains, tag.State);
        Assert.Equal([recipe.IngredientGroups[0].Lines[1].Id], tag.LineIds);

        // The others stay free of it: one allergen says nothing about another.
        Assert.All(recipe.Tags.Allergens.Where(other => other.Key != allergen), other => Assert.Equal(RecipeTagStates.DoesNotContain, other.State));
    }

    [Theory]
    [InlineData("4 oz salmon", "vegetarian")]
    [InlineData("4 oz shrimp", "vegetarian")]
    [InlineData("1 Tbsp butter", "vegan")]
    [InlineData("2 eggs", "vegan")]
    [InlineData("1 Tbsp honey", "vegan")]
    [InlineData("1 C flour", "gluten-free")]
    [InlineData("1 C barley", "gluten-free")]
    [InlineData("1 Tbsp butter", "dairy-free")]
    public async Task Each_diet_is_unsuited_by_the_line_whose_ingredient_does_not_suit_it(string line, string diet)
    {
        await using var recipes = await KitchenAsync();
        var recipe = await recipes.WithLinesAsync("diet", "1 C rice", line);

        var tag = TagOf(recipe, diet);
        Assert.Equal(RecipeTagStates.NotSuitable, tag.State);
        Assert.Equal([recipe.IngredientGroups[0].Lines[1].Id], tag.LineIds);
    }

    [Fact]
    public async Task Honey_is_vegetarian_but_not_vegan_and_butter_is_vegetarian_but_not_dairy_free()
    {
        await using var recipes = await KitchenAsync();
        var recipe = await recipes.WithLinesAsync("glaze", "1 Tbsp butter", "1 Tbsp honey");

        Assert.Equal(RecipeTagStates.Suitable, StateOf(recipe, "vegetarian"));
        Assert.Equal(RecipeTagStates.NotSuitable, StateOf(recipe, "vegan"));
        Assert.Equal(RecipeTagStates.NotSuitable, StateOf(recipe, "dairy-free"));
        Assert.Equal(RecipeTagStates.Suitable, StateOf(recipe, "gluten-free"));
    }

    [Fact]
    public async Task An_optional_line_counts_because_a_cook_may_well_add_it()
    {
        await using var recipes = await KitchenAsync();
        var recipe = await recipes.WithLinesAsync("garnish", "1 C rice", "¼ C peanuts (optional)");

        Assert.Equal(RecipeTagStates.Contains, StateOf(recipe, "peanuts"));
    }

    // ---- Unknown is never free of ---------------------------------------------------------------------------

    [Fact]
    public async Task An_ingredient_the_catalogue_does_not_know_makes_every_tag_not_confirmed_and_never_free_of()
    {
        await using var recipes = await KitchenAsync();
        var recipe = await recipes.WithLinesAsync("unknown", "1 C rice", "1 Tbsp lemon juice");
        var lemon = recipe.IngredientGroups[0].Lines[1].Id;

        Assert.All(recipe.Tags.Allergens, tag =>
        {
            Assert.Equal(RecipeTagStates.NotConfirmed, tag.State);
            Assert.Equal([lemon], tag.LineIds);
        });

        foreach (var diet in new[] { "vegetarian", "vegan", "gluten-free", "dairy-free" })
        {
            Assert.Equal(RecipeTagStates.NotConfirmed, StateOf(recipe, diet));
        }
    }

    [Fact]
    public async Task An_unknown_line_still_lets_a_known_one_say_contains()
    {
        await using var recipes = await KitchenAsync();
        var recipe = await recipes.WithLinesAsync("mixed", "1 Tbsp lemon juice", "1 C flour");

        Assert.Equal(RecipeTagStates.Contains, StateOf(recipe, "wheat"));
        Assert.Equal(RecipeTagStates.NotSuitable, StateOf(recipe, "gluten-free"));
        Assert.Equal(RecipeTagStates.NotConfirmed, StateOf(recipe, "milk"));
    }

    [Fact]
    public async Task An_ingredient_catalogue_has_not_answered_for_is_unknown()
    {
        await using var recipes = await KitchenAsync();
        var recipe = await recipes.WithLinesAsync("sauce", "1 C rice", "2 Tbsp mystery sauce");

        Assert.All(recipe.Tags.Allergens, tag => Assert.Equal(RecipeTagStates.NotConfirmed, tag.State));
        Assert.Equal(RecipeTagStates.NotConfirmed, StateOf(recipe, "vegan"));
    }

    [Fact]
    public async Task A_line_waiting_for_a_person_is_unknown_even_when_its_ingredient_is_known()
    {
        await using var recipes = await KitchenAsync();

        // Rice, but offered beside something else: the parser sends it to a person (alternative-noted).
        var recipe = await recipes.WithLinesAsync("waiting", "1 C rice (or 1 C quinoa)");
        Assert.Equal(ParseStatuses.NeedsReview, ParsingStatus(recipe));

        Assert.All(recipe.Tags.Allergens, tag => Assert.Equal(RecipeTagStates.NotConfirmed, tag.State));
    }

    [Fact]
    public async Task A_line_a_person_confirmed_as_no_ingredient_stays_unknown()
    {
        await using var recipes = await KitchenAsync();
        var recipe = await recipes.WithLinesAsync("skewers", "1 C rice", "8 wooden skewers");
        var skewers = recipe.IngredientGroups[0].Lines[1].Id;

        var confirmed = await recipes.Editor(facade => facade.ConfirmLineAsync(
            recipe.Id, skewers, new ConfirmIngredientLineViewModel(recipe.Version, Item: "wooden skewers"), None));

        // "No ingredient" cannot tell skewers from a food the catalogue lacks, so it never makes a recipe free of
        // anything; a moderator's override is how skewers are settled.
        Assert.All(confirmed.Value!.Tags.Allergens, tag => Assert.Equal(RecipeTagStates.NotConfirmed, tag.State));
    }

    [Fact]
    public async Task A_recipe_with_no_lines_is_not_confirmed_for_anything()
    {
        await using var recipes = await KitchenAsync();
        var recipe = await recipes.WithLinesAsync("empty");

        Assert.All(recipe.Tags.Allergens.Concat(recipe.Tags.Diets), tag => Assert.Equal(RecipeTagStates.NotConfirmed, tag.State));
    }

    [Fact]
    public async Task An_ingredient_known_only_from_a_message_without_answers_is_unknown_until_they_arrive()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var id = Guid.CreateVersion7();

        // A message from before RP.1.9: no answers at all.
        await recipes.ApplyIngredientAsync(Ingredient("rice", "rice", id: id, version: 3));
        var recipe = await recipes.WithLinesAsync("caught-up", "1 C rice");
        Assert.Equal(RecipeTagStates.NotConfirmed, StateOf(recipe, "milk"));

        // The same version, now with them — the backfill's copy — is applied, and the next read knows.
        Assert.Equal(IngredientApplication.Applied, await recipes.ApplyIngredientAsync(Reviewed("rice", "rice", id: id, version: 3)));
        var read = await recipes.Editor(facade => facade.GetAsync(recipe.Id, None));
        Assert.Equal(RecipeTagStates.DoesNotContain, StateOf(read.Value!, "milk"));

        // And applied once: the same version again changes nothing.
        Assert.Equal(IngredientApplication.AlreadyCurrent, await recipes.ApplyIngredientAsync(Reviewed("rice", "rice", id: id, version: 3)));
    }

    // ---- Recomputed, never stored ---------------------------------------------------------------------------

    [Fact]
    public async Task An_edit_changes_the_tags_on_the_next_read_with_nothing_stored()
    {
        await using var recipes = await KitchenAsync();
        var recipe = await recipes.WithLinesAsync("edited", "1 C rice");
        Assert.Equal(RecipeTagStates.Suitable, StateOf(recipe, "vegan"));

        var line = recipe.IngredientGroups[0].Lines[0];
        var saved = await recipes.SaveLinesAsync(recipe, (line.Id, line.Text), (null, "1 Tbsp butter"));

        Assert.Equal(RecipeTagStates.NotSuitable, StateOf(saved.Value!, "vegan"));
        Assert.Equal(RecipeTagStates.Contains, StateOf(saved.Value!, "milk"));
    }

    [Fact]
    public async Task Catalog_changing_an_ingredient_s_answer_reaches_every_recipe_on_its_next_read()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var id = Guid.CreateVersion7();
        await recipes.ApplyIngredientAsync(Reviewed("oats", "oats", id: id));
        var recipe = await recipes.WithLinesAsync("oats", "1 C oats");
        Assert.Equal(RecipeTagStates.Suitable, StateOf(recipe, "gluten-free"));

        await recipes.ApplyIngredientAsync(Reviewed("oats", "oats", unsuitable: ["gluten-free"], id: id, version: 2));

        var read = await recipes.Editor(facade => facade.GetAsync(recipe.Id, None));
        Assert.Equal(RecipeTagStates.NotSuitable, StateOf(read.Value!, "gluten-free"));
    }

    [Fact]
    public async Task A_merged_ingredient_is_judged_by_the_one_it_was_merged_into()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var (scallion, greenOnion) = (Guid.CreateVersion7(), Guid.CreateVersion7());
        await recipes.ApplyIngredientAsync(Reviewed("scallion", "scallion", id: scallion));
        await recipes.ApplyIngredientAsync(Reviewed("green-onion", "green onion", id: greenOnion));
        var recipe = await recipes.WithLinesAsync("merged", "2 scallion");

        await recipes.ApplyIngredientAsync(Ingredient("scallion", "scallion", id: scallion, version: 2, state: IngredientStates.Merged, mergedInto: greenOnion,
            allergens: new Dictionary<string, string>(), diets: new Dictionary<string, string>()));
        await recipes.ApplyIngredientAsync(Reviewed("green-onion", "green onion", contains: ["sesame"], id: greenOnion, version: 2));

        var read = await recipes.Editor(facade => facade.GetAsync(recipe.Id, None));
        Assert.Equal(RecipeTagStates.Contains, StateOf(read.Value!, "sesame"));
    }

    [Fact]
    public async Task A_visitor_sees_every_tag_s_state_and_basis_and_nothing_about_who_or_why()
    {
        await using var recipes = await KitchenAsync();
        var recipe = await recipes.WithLinesAsync("public-tags", "1 C rice", "1 Tbsp butter");
        await recipes.Editor(facade => facade.PublishAsync(recipe.Id, recipe.Version, None));

        var page = await recipes.Public(facade => facade.GetBySlugAsync("public-tags", None));

        Assert.Equal(["vegetarian", "vegan", "gluten-free", "dairy-free", "low-carb", "high-protein"], page.Value!.Tags.Diets.Select(tag => tag.Key));
        Assert.Equal(IngredientFacts.Allergens, page.Value.Tags.Allergens.Select(tag => tag.Key));
        Assert.Equal(new RecipeTagServiceModel("milk", "Milk", RecipeTagStates.Contains, RecipeTagBases.Computed), page.Value.Tags.Allergens[0]);
    }

    // ---- A moderator's override -----------------------------------------------------------------------------

    [Fact]
    public async Task A_moderator_overrides_a_tag_with_a_reason_and_the_record_says_who_when_and_why()
    {
        await using var recipes = await KitchenAsync();
        var recipe = await recipes.WithLinesAsync("skewered", "1 C rice", "8 wooden skewers");
        Assert.Equal(RecipeTagStates.NotConfirmed, StateOf(recipe, "peanuts"));
        var moderator = Guid.CreateVersion7();
        recipes.Caller.SignedIn(moderator, PlatformRoleNames.Moderator);

        var set = await SetAsync(recipes, recipe, "peanuts", RecipeTagStates.DoesNotContain, "The unknown line is wooden skewers, not food.");

        Assert.True(set.Succeeded, set.Error?.Code);
        var tag = TagOf(set.Value!, "peanuts");
        Assert.Equal((RecipeTagStates.DoesNotContain, RecipeTagBases.Override, RecipeTagStates.NotConfirmed), (tag.State, tag.Basis, tag.ComputedState));
        Assert.Equal(("The unknown line is wooden skewers, not food.", moderator, false), (tag.Override!.Reason, tag.Override.ModeratorAccountId, tag.Override.Lapsed));
        Assert.Equal(recipe.Version + 1, set.Value!.Version);

        var audit = Assert.Single((await recipes.Host.InScopeAsync(provider => Tags(provider).AuditAsync(recipe.Id, None))).Value!);
        Assert.Equal(
            ("peanuts", RecipeTagAuditActions.Set, RecipeTagStates.NotConfirmed, RecipeTagStates.DoesNotContain, moderator),
            (audit.Tag, audit.Action, audit.FromState, audit.ToState, audit.ActorAccountId));
    }

    [Fact]
    public async Task A_permissive_override_lapses_when_the_lines_change_and_a_cautious_one_holds()
    {
        await using var recipes = await KitchenAsync();
        var recipe = await recipes.WithLinesAsync("lapse", "1 C rice", "8 wooden skewers");

        var first = (await SetAsync(recipes, recipe, "peanuts", RecipeTagStates.DoesNotContain, "Skewers are not food.")).Value!;
        var second = (await SetAsync(recipes, first, "sesame", RecipeTagStates.Contains, "The photo shows sesame on top.")).Value!;

        // A line added: what the permissive override was made against is gone.
        var lines = second.IngredientGroups[0].Lines;
        var edited = (await recipes.SaveLinesAsync(second, (lines[0].Id, lines[0].Text), (lines[1].Id, lines[1].Text), (null, "1 Tbsp lemon juice"))).Value!;

        var peanuts = TagOf(edited, "peanuts");
        Assert.True(peanuts.Override!.Lapsed);
        Assert.Equal((RecipeTagStates.NotConfirmed, RecipeTagBases.Computed), (peanuts.State, peanuts.Basis));

        var sesame = TagOf(edited, "sesame");
        Assert.False(sesame.Override!.Lapsed);
        Assert.Equal((RecipeTagStates.Contains, RecipeTagBases.Override), (sesame.State, sesame.Basis));
    }

    [Fact]
    public async Task A_permissive_override_lapses_when_catalog_corrects_an_ingredient_s_answer()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var oatDrink = Guid.CreateVersion7();
        await recipes.ApplyIngredientAsync(Ingredient("oat-drink", "oat drink", id: oatDrink,
            allergens: new Dictionary<string, string>(), diets: new Dictionary<string, string>()));
        var recipe = await recipes.WithLinesAsync("oat-drink", "1 C oat drink");
        Assert.Equal(RecipeTagStates.NotConfirmed, StateOf(recipe, "milk"));

        var set = (await SetAsync(recipes, recipe, "milk", RecipeTagStates.DoesNotContain, "The brand we tested is dairy-free.")).Value!;
        Assert.Equal(RecipeTagStates.DoesNotContain, StateOf(set, "milk"));

        // Catalog learns the drink is made with milk. The lines are unchanged; the facts they rest on are not.
        await recipes.ApplyIngredientAsync(Reviewed("oat-drink", "oat drink", contains: ["milk"], unsuitable: ["vegan"], id: oatDrink, version: 2));

        var read = (await recipes.Editor(facade => facade.GetAsync(recipe.Id, None))).Value!;
        var milk = TagOf(read, "milk");
        Assert.True(milk.Override!.Lapsed);
        Assert.Equal((RecipeTagStates.Contains, RecipeTagBases.Computed), (milk.State, milk.Basis));

        await recipes.Editor(facade => facade.PublishAsync(read.Id, read.Version, None));
        var page = (await recipes.Public(facade => facade.GetBySlugAsync("oat-drink", None))).Value!;
        Assert.Equal(RecipeTagStates.Contains, page.Tags.Allergens.Single(tag => tag.Key == "milk").State);
    }

    [Fact]
    public async Task Any_change_in_what_catalog_says_about_the_ingredients_lapses_a_permissive_override()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var sauce = Guid.CreateVersion7();
        await recipes.ApplyIngredientAsync(Reviewed("rice", "rice"));
        await recipes.ApplyIngredientAsync(Ingredient("house-sauce", "house sauce", id: sauce,
            allergens: new Dictionary<string, string>(), diets: new Dictionary<string, string>()));
        var recipe = await recipes.WithLinesAsync("house", "1 C rice", "2 Tbsp house sauce");

        var set = (await SetAsync(recipes, recipe, "milk", RecipeTagStates.DoesNotContain, "The kitchen's sauce has no dairy.")).Value!;
        Assert.Equal(RecipeTagStates.DoesNotContain, StateOf(set, "milk"));

        // Catalog answers the sauce for eggs and nothing else: milk is still unknown, but what the moderator judged
        // against has changed, so the judgement is looked at again.
        await recipes.ApplyIngredientAsync(Ingredient("house-sauce", "house sauce", id: sauce, version: 2,
            allergens: new Dictionary<string, string> { ["eggs"] = IngredientFacts.Contains }, diets: new Dictionary<string, string>()));

        var read = (await recipes.Editor(facade => facade.GetAsync(recipe.Id, None))).Value!;
        Assert.True(TagOf(read, "milk").Override!.Lapsed);
        Assert.Equal(RecipeTagStates.NotConfirmed, StateOf(read, "milk"));
    }

    [Theory]
    [InlineData("¼ C peanuts", "peanuts", RecipeTagStates.DoesNotContain)]
    [InlineData("1 Tbsp butter", "vegan", RecipeTagStates.Suitable)]
    [InlineData("1 C flour", "gluten-free", RecipeTagStates.Suitable)]
    public async Task No_override_says_free_of_or_suitable_against_an_ingredient_known_otherwise(string line, string tag, string state)
    {
        await using var recipes = await KitchenAsync();
        var recipe = await recipes.WithLinesAsync("known", "1 C rice", line);

        var refused = await SetAsync(recipes, recipe, tag, state, "I am sure.");

        Assert.Equal(RecipeErrorCodes.RecipeInvalid, refused.Error!.Code);
        Assert.Equal(["state"], refused.Error.FieldErrors!.Keys);
        Assert.Empty((await recipes.Host.InScopeAsync(provider => Tags(provider).AuditAsync(recipe.Id, None))).Value!);
    }

    [Fact]
    public async Task Dairy_free_follows_milk_in_effect_and_is_never_overridden_on_its_own()
    {
        await using var recipes = await KitchenAsync();
        var recipe = await recipes.WithLinesAsync("dairy", "1 C rice");
        Assert.Equal(RecipeTagStates.Suitable, StateOf(recipe, "dairy-free"));

        var milk = (await SetAsync(recipes, recipe, "milk", RecipeTagStates.Contains, "Finished with a knob of butter.")).Value!;
        var dairyFree = TagOf(milk, "dairy-free");
        Assert.Equal((RecipeTagStates.NotSuitable, RecipeTagBases.Override), (dairyFree.State, dairyFree.Basis));

        var refused = await SetAsync(recipes, milk, "dairy-free", RecipeTagStates.Suitable, "Use oil instead.");
        Assert.Equal(["tag"], refused.Error!.FieldErrors!.Keys);
    }

    [Fact]
    public async Task A_diet_override_never_contradicts_an_allergen_in_effect()
    {
        await using var recipes = await KitchenAsync();
        var recipe = await recipes.WithLinesAsync("vegan-or-not", "1 C rice", "1 Tbsp lemon juice");

        // Milk said to be in it by a moderator: vegan cannot then be said to suit it.
        var milk = (await SetAsync(recipes, recipe, "milk", RecipeTagStates.Contains, "Served with yogurt.")).Value!;
        Assert.Equal(["state"], (await SetAsync(recipes, milk, "vegan", RecipeTagStates.Suitable, "Plants only.")).Error!.FieldErrors!.Keys);

        // And the other way round: a vegan override set first lapses when milk is later said to be in it.
        var other = await recipes.WithLinesAsync("vegan-first", "1 C rice", "1 Tbsp lemon juice");
        var vegan = (await SetAsync(recipes, other, "vegan", RecipeTagStates.Suitable, "Lemon juice is a plant.")).Value!;
        Assert.Equal(RecipeTagStates.Suitable, StateOf(vegan, "vegan"));

        var after = (await SetAsync(recipes, vegan, "milk", RecipeTagStates.Contains, "Served with yogurt.")).Value!;
        Assert.True(TagOf(after, "vegan").Override!.Lapsed);
        Assert.Equal(RecipeTagStates.NotConfirmed, StateOf(after, "vegan"));
    }

    [Fact]
    public async Task An_override_is_never_recorded_without_a_moderator()
    {
        await using var recipes = await KitchenAsync();
        var recipe = await recipes.WithLinesAsync("nobody", "1 C rice");
        recipes.Caller.Anonymous();

        await Assert.ThrowsAsync<InvalidOperationException>(() => SetAsync(recipes, recipe, "milk", RecipeTagStates.Contains, "Why."));
    }

    [Fact]
    public async Task An_answer_that_cannot_be_kept_is_dropped_and_read_as_not_confirmed_never_the_older_one()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var id = Guid.CreateVersion7();
        await recipes.ApplyIngredientAsync(Reviewed("rice", "rice", id: id));
        var recipe = await recipes.WithLinesAsync("dropped", "1 C rice");
        Assert.Equal(RecipeTagStates.DoesNotContain, StateOf(recipe, "milk"));

        // A newer version whose milk answer is not one this service can keep, and every other answer fine.
        var answers = IngredientFacts.Allergens.ToDictionary(allergen => allergen, _ => IngredientFacts.DoesNotContain);
        answers["milk"] = new string('x', 40);
        Assert.Equal(IngredientApplication.Applied, await recipes.ApplyIngredientAsync(Ingredient("rice", "rice", id: id, version: 2,
            allergens: answers, diets: new Dictionary<string, string>())));

        var read = (await recipes.Editor(facade => facade.GetAsync(recipe.Id, None))).Value!;
        Assert.Equal(RecipeTagStates.NotConfirmed, StateOf(read, "milk"));
        Assert.Equal(RecipeTagStates.DoesNotContain, StateOf(read, "eggs"));
    }

    [Fact]
    public async Task Clearing_an_override_returns_the_computed_state_and_is_recorded_with_its_reason()
    {
        await using var recipes = await KitchenAsync();
        var recipe = await recipes.WithLinesAsync("cleared", "1 C rice");
        var set = (await SetAsync(recipes, recipe, "vegan", RecipeTagStates.NotSuitable, "Served with a fish sauce dip.")).Value!;

        // The record is newest first, by when: the two actions are a minute apart, as two a moderator takes are.
        recipes.Host.Clock.Advance(TimeSpan.FromMinutes(1));
        var cleared = await SetAsync(recipes, set, "vegan", null, "The dip is its own recipe now.");

        Assert.Equal((RecipeTagStates.Suitable, RecipeTagBases.Computed), (TagOf(cleared.Value!, "vegan").State, TagOf(cleared.Value!, "vegan").Basis));
        Assert.Null(TagOf(cleared.Value!, "vegan").Override);

        var audit = (await recipes.Host.InScopeAsync(provider => Tags(provider).AuditAsync(recipe.Id, None))).Value!;
        Assert.Equal([RecipeTagAuditActions.Cleared, RecipeTagAuditActions.Set], audit.Select(entry => entry.Action));
        Assert.Equal((RecipeTagStates.NotSuitable, (string?)null), (audit[0].FromState, audit[0].ToState));

        // Clearing what is not there changes nothing and records nothing.
        var again = await SetAsync(recipes, cleared.Value!, "vegan", null, "Again.");
        Assert.Equal(cleared.Value!.Version, again.Value!.Version);
        Assert.Equal(2, (await recipes.Host.InScopeAsync(provider => Tags(provider).AuditAsync(recipe.Id, None))).Value!.Count);
    }

    [Theory]
    [InlineData("vegan", "contains", "A reason.", "state")]
    [InlineData("milk", "suitable", "A reason.", "state")]
    [InlineData("milk", "free-of", "A reason.", "state")]
    [InlineData("milk", "contains", "", "reason")]
    [InlineData("milk", "contains", null, "reason")]
    public async Task An_override_that_is_not_one_is_refused_and_nothing_is_recorded(string tag, string state, string? reason, string field)
    {
        await using var recipes = await KitchenAsync();
        var recipe = await recipes.WithLinesAsync("refused", "1 C rice");

        var refused = await SetAsync(recipes, recipe, tag, state, reason);

        Assert.Equal(RecipeErrorCodes.RecipeInvalid, refused.Error!.Code);
        Assert.Contains(field, refused.Error.FieldErrors!.Keys);
        Assert.Empty((await recipes.Host.InScopeAsync(provider => Tags(provider).AuditAsync(recipe.Id, None))).Value!);
    }

    [Fact]
    public async Task A_reason_longer_than_the_record_keeps_is_refused()
    {
        await using var recipes = await KitchenAsync();
        var recipe = await recipes.WithLinesAsync("long", "1 C rice");

        var refused = await SetAsync(recipes, recipe, "milk", RecipeTagStates.Contains, new string('r', RecipeTagLimits.Reason + 1));

        Assert.Equal(["reason"], refused.Error!.FieldErrors!.Keys);
    }

    [Fact]
    public async Task An_unknown_tag_a_stale_version_and_a_private_copy_are_refused()
    {
        await using var recipes = await KitchenAsync();
        var recipe = await recipes.WithLinesAsync("guarded", "1 C rice");

        Assert.Equal(RecipeErrorCodes.RecipeNotFound, (await SetAsync(recipes, recipe, "paleo", RecipeTagStates.Suitable, "Why not.")).Error!.Code);
        Assert.Equal(RecipeErrorCodes.Stale, (await SetAsync(recipes, recipe with { Version = recipe.Version - 1 }, "milk", RecipeTagStates.Contains, "Why.")).Error!.Code);

        await recipes.ForceSourceAsync(recipe.Id, RecipeSources.Imported);
        Assert.Equal(RecipeErrorCodes.RecipeNotFound, (await SetAsync(recipes, recipe, "milk", RecipeTagStates.Contains, "Why.")).Error!.Code);
    }

    [Fact]
    public async Task A_moderator_s_deletion_keeps_the_override_and_the_record_and_clears_their_name()
    {
        await using var recipes = await KitchenAsync();
        var recipe = await recipes.WithLinesAsync("erased", "1 C rice");
        var moderator = Guid.CreateVersion7();
        recipes.Caller.SignedIn(moderator, PlatformRoleNames.Moderator);
        await SetAsync(recipes, recipe, "milk", RecipeTagStates.Contains, "Served with butter.");

        await recipes.EraseAsync(moderator);

        var read = (await recipes.Editor(facade => facade.GetAsync(recipe.Id, None))).Value!;
        Assert.Equal((RecipeTagStates.Contains, (Guid?)null), (TagOf(read, "milk").State, TagOf(read, "milk").Override!.ModeratorAccountId));
        Assert.Null(Assert.Single((await recipes.Host.InScopeAsync(provider => Tags(provider).AuditAsync(recipe.Id, None))).Value!).ActorAccountId);
    }

    private static Domain.Facade.IRecipeTagFacade Tags(IServiceProvider provider) =>
        Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<Domain.Facade.IRecipeTagFacade>(provider);

    private static Task<OperationResult<AdminRecipeServiceModel>> SetAsync(
        RecipesHost recipes, AdminRecipeServiceModel recipe, string tag, string? state, string? reason) =>
        recipes.Host.InScopeAsync(provider => Tags(provider).SetAsync(recipe.Id, tag, new SetRecipeTagViewModel(recipe.Version, state, reason), None));

    private static string ParsingStatus(AdminRecipeServiceModel recipe) => recipe.IngredientGroups[0].Lines[0].Parse.Status;
}
