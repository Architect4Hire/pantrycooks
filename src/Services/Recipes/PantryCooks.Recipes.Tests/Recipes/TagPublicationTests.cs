using PantryCooks.BuildingBlocks.Auth;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using PantryCooks.BuildingBlocks.Messages;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Recipes.Contracts;
using PantryCooks.Recipes.Domain.Facade;
using PantryCooks.Recipes.Domain.Managers.Ingredients;
using PantryCooks.Recipes.Domain.Managers.Parsing;
using PantryCooks.Recipes.Domain.Managers.Recipes;
using PantryCooks.Recipes.Domain.Managers.Tags;
using PantryCooks.Recipes.Tests.Support;
using static PantryCooks.Recipes.Tests.Support.TestIngredients;

namespace PantryCooks.Recipes.Tests.Recipes;

/// <summary>
/// A recipe's diet tags and allergen flags on <c>Recipes.RecipeVersionPublished.v1</c> (RP.1.16, PC-196, PC-197): the
/// states in effect, computed by the same code as the public page's, and published again whenever what they rest on
/// moves — a moderator's override, or a Catalog answer that changes.
/// </summary>
/// <remarks>
/// The tags are computed on every read and stored nowhere (PC-149), so without these paths a consumer's copy would go
/// on saying a recipe is free of milk after Catalog has said it is not. That staleness is what
/// <c>.claude/rules/recipes.md</c> does not allow, and what each of these tests holds the service to.
/// </remarks>
public class TagPublicationTests
{
    private const string EventType = "Recipes.RecipeVersionPublished.v1";

    private static CancellationToken None => CancellationToken.None;

    private static async Task<List<RecipeVersionPublishedV1>> EventsAsync(RecipesHost recipes, Guid recipeId) =>
        [.. (await recipes.Host.OutboxAsync())
            .Where(row => row.EventType == EventType)
            .Select(row => JsonSerializer.Deserialize<RecipeVersionPublishedV1>(row.Body, MessageEnvelope.JsonOptions)!)
            .Where(message => message.RecipeId == recipeId)
            .OrderBy(message => message.Revision)];

    private static string StateOf(RecipeVersionPublishedV1 message, string tag) =>
        (message.DietTags ?? []).Concat(message.AllergenTags ?? []).Single(each => each.Key == tag).State;

    private static IRecipeTagFacade Tags(IServiceProvider provider) => provider.GetRequiredService<IRecipeTagFacade>();

    private static Task<OperationResult<AdminRecipeServiceModel>> SetAsync(
        RecipesHost recipes, AdminRecipeServiceModel recipe, string tag, string? state, string? reason) =>
        recipes.Host.InScopeAsync(provider =>
            Tags(provider).SetAsync(recipe.Id, tag, new SetRecipeTagViewModel(recipe.Version, state, reason), None));

    private static Task<int> SweepAsync(RecipesHost recipes) =>
        recipes.Host.InScopeAsync(provider => Tags(provider).SweepTagRefreshesAsync(None));

    private static async Task<RecipesHost> KitchenAsync()
    {
        var recipes = await RecipesHost.CreateAsync();
        foreach (var ingredient in new[]
        {
            Reviewed("rice", "rice"),
            Reviewed("butter", "butter", contains: ["milk"], unsuitable: ["vegan"]),
            Reviewed("flour", "flour", contains: ["wheat"], unsuitable: ["gluten-free"]),
        })
        {
            Assert.Equal(IngredientApplication.Applied, await recipes.ApplyIngredientAsync(ingredient));
        }

        recipes.Caller.SignedIn(
            Guid.CreateVersion7(), PlatformRoleNames.Editor, PlatformRoleNames.TestKitchen, PlatformRoleNames.Moderator);
        return recipes;
    }

    [Fact]
    public async Task The_event_carries_every_tag_in_the_state_the_public_page_shows()
    {
        await using var recipes = await KitchenAsync();
        var recipe = await recipes.WithLinesAsync("rice-and-butter", "1 C rice", "1 Tbsp butter");
        await recipes.Editor(facade => facade.PublishAsync(recipe.Id, recipe.Version, None));

        var message = Assert.Single(await EventsAsync(recipes, recipe.Id));

        // Every diet and all nine allergens, always, in RP.1.9's order: a consumer reads a state for each rather than
        // having to tell "absent" from "not confirmed".
        Assert.Equal(
            ["vegetarian", "vegan", "gluten-free", "dairy-free", "low-carb", "high-protein"],
            (message.DietTags ?? []).Select(tag => tag.Key));
        Assert.Equal(IngredientFacts.Allergens, (message.AllergenTags ?? []).Select(tag => tag.Key));

        Assert.Equal(RecipeTagStates.Contains, StateOf(message, "milk"));
        Assert.Equal(RecipeTagStates.DoesNotContain, StateOf(message, "peanuts"));
        Assert.Equal(RecipeTagStates.NotSuitable, StateOf(message, "vegan"));
        Assert.Equal(RecipeTagStates.NotSuitable, StateOf(message, "dairy-free"));
        Assert.Equal(RecipeTagStates.Suitable, StateOf(message, "vegetarian"));

        // Low-carb and high-protein wait on nutrition per serving (PC-150), so they are never "suitable" yet.
        Assert.Equal(RecipeTagStates.NotConfirmed, StateOf(message, "low-carb"));

        // The same words the page says, from the same record: the event can never say more than the page does.
        var page = await recipes.Public(facade => facade.GetBySlugAsync("rice-and-butter", None));
        foreach (var tag in page.Value!.Tags.Diets.Concat(page.Value.Tags.Allergens))
        {
            Assert.Equal(tag.State, StateOf(message, tag.Key));
        }
    }

    [Fact]
    public async Task An_unknown_line_is_published_as_not_confirmed_and_never_as_free_of()
    {
        await using var recipes = await KitchenAsync();
        var recipe = await recipes.WithLinesAsync("mystery", "1 C rice", "a splash of something nobody knows");
        await recipes.Editor(facade => facade.PublishAsync(recipe.Id, recipe.Version, None));

        var message = Assert.Single(await EventsAsync(recipes, recipe.Id));
        Assert.Equal(RecipeTagStates.NotConfirmed, StateOf(message, "peanuts"));
        Assert.Equal(RecipeTagStates.NotConfirmed, StateOf(message, "vegetarian"));
    }

    [Fact]
    public async Task A_moderators_override_publishes_the_recipe_again_and_clearing_it_publishes_it_back()
    {
        await using var recipes = await KitchenAsync();
        var recipe = await recipes.WithLinesAsync("skewered", "1 C rice", "8 wooden skewers");
        var published = (await recipes.Editor(facade => facade.PublishAsync(recipe.Id, recipe.Version, None))).Value!;
        Assert.Equal(RecipeTagStates.NotConfirmed, StateOf(Assert.Single(await EventsAsync(recipes, recipe.Id)), "peanuts"));

        var set = await SetAsync(recipes, published, "peanuts", RecipeTagStates.DoesNotContain, "The unknown line is wooden skewers.");
        Assert.True(set.Succeeded, set.Error?.Code);

        var afterSet = await EventsAsync(recipes, recipe.Id);
        Assert.Equal(2, afterSet.Count);
        Assert.Equal(RecipeTagStates.DoesNotContain, StateOf(afterSet[^1], "peanuts"));

        // Clearing it puts the computed state back, and that too is a change the public is shown.
        var cleared = await SetAsync(recipes, set.Value!, "peanuts", null, "Looking again, the line is a food.");
        Assert.True(cleared.Succeeded, cleared.Error?.Code);

        var afterClear = await EventsAsync(recipes, recipe.Id);
        Assert.Equal(3, afterClear.Count);
        Assert.Equal(RecipeTagStates.NotConfirmed, StateOf(afterClear[^1], "peanuts"));
    }

    [Fact]
    public async Task An_override_on_a_draft_publishes_nothing()
    {
        await using var recipes = await KitchenAsync();
        var draft = await recipes.WithLinesAsync("draft-skewers", "1 C rice", "8 wooden skewers");

        var set = await SetAsync(recipes, draft, "peanuts", RecipeTagStates.DoesNotContain, "Skewers.");
        Assert.True(set.Succeeded, set.Error?.Code);
        Assert.Empty(await EventsAsync(recipes, draft.Id));
    }

    [Fact]
    public async Task A_changed_Catalog_answer_publishes_every_recipe_whose_trusted_line_names_it()
    {
        await using var recipes = await KitchenAsync();
        var butterId = Guid.CreateVersion7();
        Assert.Equal(IngredientApplication.Applied, await recipes.ApplyIngredientAsync(
            Reviewed("ghee", "ghee", id: butterId, contains: ["milk"])));

        var usesIt = await recipes.WithLinesAsync("ghee-rice", "1 C rice", "1 Tbsp ghee");
        await recipes.Editor(facade => facade.PublishAsync(usesIt.Id, usesIt.Version, None));
        var doesNot = await recipes.WithLinesAsync("plain-rice", "1 C rice");
        await recipes.Editor(facade => facade.PublishAsync(doesNot.Id, doesNot.Version, None));

        Assert.Equal(RecipeTagStates.Contains, StateOf(Assert.Single(await EventsAsync(recipes, usesIt.Id)), "milk"));

        // Catalog corrects itself: ghee is clarified as free of milk. Nothing in either recipe has changed.
        Assert.Equal(IngredientApplication.Applied, await recipes.ApplyIngredientAsync(
            Reviewed("ghee", "ghee", id: butterId, version: 2)));

        Assert.Equal(1, await SweepAsync(recipes));

        var again = await EventsAsync(recipes, usesIt.Id);
        Assert.Equal(2, again.Count);
        Assert.Equal(RecipeTagStates.DoesNotContain, StateOf(again[^1], "milk"));

        // The recipe that never named it is left alone: a correction is not a reason to re-index the library.
        Assert.Single(await EventsAsync(recipes, doesNot.Id));
    }

    [Fact]
    public async Task A_rename_or_a_new_word_queues_nothing()
    {
        await using var recipes = await KitchenAsync();
        var id = Guid.CreateVersion7();
        Assert.Equal(IngredientApplication.Applied, await recipes.ApplyIngredientAsync(
            Reviewed("ghee", "ghee", id: id, contains: ["milk"])));

        var recipe = await recipes.WithLinesAsync("ghee-rice", "1 C rice", "1 Tbsp ghee");
        await recipes.Editor(facade => facade.PublishAsync(recipe.Id, recipe.Version, None));

        // The same answers, a new word beside them: nothing a tag rests on has moved.
        Assert.Equal(IngredientApplication.Applied, await recipes.ApplyIngredientAsync(
            Ingredient(
                "ghee",
                "ghee",
                synonyms: ["clarified butter"],
                id: id,
                version: 2,
                allergens: IngredientFacts.Allergens.ToDictionary(
                    allergen => allergen,
                    allergen => allergen == "milk" ? IngredientFacts.Contains : IngredientFacts.DoesNotContain),
                diets: IngredientFacts.Diets.ToDictionary(diet => diet, _ => IngredientFacts.Suitable))));

        Assert.Equal(0, await SweepAsync(recipes));
        Assert.Single(await EventsAsync(recipes, recipe.Id));
    }

    [Fact]
    public async Task A_merge_publishes_the_duplicates_recipes_again_because_its_lines_are_judged_by_the_survivor()
    {
        await using var recipes = await KitchenAsync();
        var survivor = Guid.CreateVersion7();
        var duplicate = Guid.CreateVersion7();
        Assert.Equal(IngredientApplication.Applied, await recipes.ApplyIngredientAsync(
            Reviewed("ghee", "ghee", id: survivor, contains: ["milk"])));
        Assert.Equal(IngredientApplication.Applied, await recipes.ApplyIngredientAsync(
            Reviewed("clarified-butter", "clarified butter", id: duplicate, contains: ["milk"])));

        var recipe = await recipes.WithLinesAsync("clarified-rice", "1 C rice", "1 Tbsp clarified butter");
        await recipes.Editor(facade => facade.PublishAsync(recipe.Id, recipe.Version, None));
        Assert.Single(await EventsAsync(recipes, recipe.Id));

        // The duplicate is merged: its own answers do not move, but whose answers its lines are judged by does.
        Assert.Equal(IngredientApplication.Applied, await recipes.ApplyIngredientAsync(
            Ingredient(
                "clarified-butter",
                "clarified butter",
                id: duplicate,
                version: 2,
                state: IngredientStates.Merged,
                mergedInto: survivor,
                allergens: IngredientFacts.Allergens.ToDictionary(
                    allergen => allergen,
                    allergen => allergen == "milk" ? IngredientFacts.Contains : IngredientFacts.DoesNotContain),
                diets: IngredientFacts.Diets.ToDictionary(diet => diet, _ => IngredientFacts.Suitable))));

        Assert.Equal(1, await SweepAsync(recipes));
        Assert.Equal(2, (await EventsAsync(recipes, recipe.Id)).Count);
    }

    [Fact]
    public async Task A_second_change_while_a_pass_is_queued_sends_it_back_to_the_start_and_a_finished_pass_is_not_run_again()
    {
        await using var recipes = await KitchenAsync();
        var id = Guid.CreateVersion7();
        Assert.Equal(IngredientApplication.Applied, await recipes.ApplyIngredientAsync(
            Reviewed("ghee", "ghee", id: id, contains: ["milk"])));

        var recipe = await recipes.WithLinesAsync("ghee-rice", "1 C rice", "1 Tbsp ghee");
        await recipes.Editor(facade => facade.PublishAsync(recipe.Id, recipe.Version, None));

        Assert.Equal(IngredientApplication.Applied, await recipes.ApplyIngredientAsync(
            Reviewed("ghee", "ghee", id: id, version: 2)));
        Assert.Equal(1, await SweepAsync(recipes));

        // The queue is empty now: a pass that finished is never run again, so nothing is re-published for nothing.
        Assert.Equal(0, await SweepAsync(recipes));
        Assert.Equal(2, (await EventsAsync(recipes, recipe.Id)).Count);

        // Another correction queues it afresh.
        Assert.Equal(IngredientApplication.Applied, await recipes.ApplyIngredientAsync(
            Reviewed("ghee", "ghee", id: id, version: 3, contains: ["milk"])));
        Assert.Equal(1, await SweepAsync(recipes));
        Assert.Equal(3, (await EventsAsync(recipes, recipe.Id)).Count);
    }

    [Fact]
    public async Task A_line_waiting_for_a_person_is_not_a_recipe_the_change_touches()
    {
        await using var recipes = await KitchenAsync();
        var id = Guid.CreateVersion7();
        Assert.Equal(IngredientApplication.Applied, await recipes.ApplyIngredientAsync(
            Reviewed("ghee", "ghee", id: id, contains: ["milk"])));

        var recipe = await recipes.WithLinesAsync("ghee-rice", "1 C rice", "1 Tbsp ghee");
        await recipes.Editor(facade => facade.PublishAsync(recipe.Id, recipe.Version, None));
        var line = recipe.IngredientGroups[0].Lines[1];
        await recipes.ForceLineAsync(line.Id, row => row.ParseStatus = ParseStatuses.NeedsReview);

        Assert.Equal(IngredientApplication.Applied, await recipes.ApplyIngredientAsync(
            Reviewed("ghee", "ghee", id: id, version: 2)));

        // Only a trusted parse reaches a tag, so a line waiting for a person has nothing to say again.
        Assert.Equal(0, await SweepAsync(recipes));
        Assert.Single(await EventsAsync(recipes, recipe.Id));
    }
}
