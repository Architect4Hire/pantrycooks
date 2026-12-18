using Microsoft.Extensions.DependencyInjection;
using PantryCooks.BuildingBlocks.Audit;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Recipes.Domain.Managers.Parsing;
using PantryCooks.Recipes.Domain.Managers.Recipes;
using PantryCooks.Recipes.Domain.Managers.Tags;
using PantryCooks.Recipes.Tests.Support;

namespace PantryCooks.Recipes.Tests.Recipes;

/// <summary>
/// What the editors, the test kitchen and the moderators do to a recipe, as the admin audit log records it (RP.3.1,
/// AD-09): every action that changes a recipe is written down with it, and a change that does not happen writes
/// nothing.
/// </summary>
public sealed class AuditTests
{
    private static CancellationToken None => TestContext.Current.CancellationToken;

    private static Task<List<AdminAuditRow>> LogAsync(RecipesHost recipes) => recipes.Host.AdminAuditAsync();

    [Fact]
    public async Task Creating_a_recipe_is_recorded_with_the_slug_it_was_created_under()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        var created = await recipes.WithLinesAsync("winter-stew", "1 C rice");

        var row = Assert.Single(await LogAsync(recipes));
        Assert.Equal(
            (AdminAuditActions.RecipeCreated, created.Id, "winter-stew", RecipeStatuses.Draft),
            (row.Action, row.SubjectId, row.SubjectKey, row.ToState));
        Assert.Equal((recipes.EditorAccountId, PlatformRoleNames.Editor), (row.ActorAccountId, row.ActorRole));
    }

    [Fact]
    public async Task Saving_a_recipe_is_recorded_and_a_rename_says_which_slug_it_became()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var created = await recipes.WithLinesAsync("winter-stew", "1 C rice");

        recipes.Host.Clock.Advance(TimeSpan.FromSeconds(1));
        var renamed = await recipes.RenameAsync(created, "autumn-stew");
        Assert.True(renamed.Succeeded, renamed.Error?.Code);

        var row = (await LogAsync(recipes))[^1];
        Assert.Equal(
            (AdminAuditActions.RecipeSaved, "autumn-stew", "winter-stew", "autumn-stew"),
            (row.Action, row.SubjectKey, row.FromState, row.ToState));

        // A save that is not a rename says so by saying nothing about the slug.
        recipes.Host.Clock.Advance(TimeSpan.FromSeconds(1));
        var again = await recipes.SaveLinesAsync(renamed.Value!, (renamed.Value!.IngredientGroups[0].Lines[0].Id, "2 C rice"));
        Assert.True(again.Succeeded, again.Error?.Code);

        var saved = (await LogAsync(recipes))[^1];
        Assert.Equal((AdminAuditActions.RecipeSaved, "autumn-stew", null, null), (saved.Action, saved.SubjectKey, saved.FromState, saved.ToState));
    }

    [Fact]
    public async Task Publishing_a_recipe_is_recorded_with_the_state_it_came_from()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        var published = await recipes.PublishedAsync("Winter stew", "winter-stew");

        var row = Assert.Single(await LogAsync(recipes), entry => entry.Action == AdminAuditActions.RecipePublished);
        Assert.Equal(
            (published.Id, "winter-stew", RecipeStatuses.Draft, RecipeStatuses.Published),
            (row.SubjectId, row.SubjectKey, row.FromState, row.ToState));
    }

    [Fact]
    public async Task The_test_kitchens_mark_and_its_removal_are_both_recorded_as_the_service()
    {
        // The trail PC-139 recorded as missing. Since RP.4.2 the verdict is Editorial's and arrives as a message, so
        // Recipes records what happened to its own recipe as the service — exactly as it records a moderator's
        // decision — and who tested it is named in Editorial's own log (ED-01).
        await using var recipes = await RecipesHost.CreateAsync();
        var published = await recipes.PublishedAsync("Winter stew", "winter-stew");

        // As the consumer host runs it: nobody is asking, so the row names the service.
        recipes.Caller.Service("recipes");

        recipes.Host.Clock.Advance(TimeSpan.FromSeconds(1));
        await recipes.MarkTestedAsync(published.Id, notes: "A hot tray, and room between the pieces.");

        recipes.Host.Clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(TestKitchenApplication.Cleared, await recipes.ApplyTestedAsync(published.Id, 2));

        var marks = (await LogAsync(recipes))
            .Where(row => row.Action.StartsWith("recipes.recipe.test-kitchen", StringComparison.Ordinal))
            .ToList();

        Assert.Equal(
            [AdminAuditActions.RecipeTestKitchenSet, AdminAuditActions.RecipeTestKitchenCleared],
            marks.Select(row => row.Action));
        Assert.Equal([("not-tested", "tested"), ("tested", "not-tested")], marks.Select(row => (row.FromState, row.ToState)));
        Assert.All(marks, row => Assert.Equal(AdminAuditActions.ServiceActor("recipes"), row.ActorRole));

        // The kitchen's words are not in the log: an account's erasure clears an actor, never a sentence (PC-367's
        // rule), and the notes belong to the recipe, where a cook reads them.
        Assert.All(marks, row => Assert.Null(row.Reason));
    }

    [Fact]
    public async Task A_confirmed_parse_is_recorded_against_the_line_and_names_the_recipe_it_is_in()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        await recipes.StarterIngredientsAsync();
        var recipe = await recipes.WithLinesAsync("winter-stew", "1 Tbsp olive or canola oil");
        var line = recipe.IngredientGroups[0].Lines[0];

        var confirmed = await recipes.Editor(editors => editors.ConfirmLineAsync(
            recipe.Id,
            line.Id,
            new ConfirmIngredientLineViewModel(recipe.Version, Ingredient: "olive-oil"),
            None));
        Assert.True(confirmed.Succeeded, confirmed.Error?.Code);

        var row = Assert.Single(await LogAsync(recipes), entry => entry.Action == AdminAuditActions.IngredientLineParseConfirmed);
        Assert.Equal((line.Id, "winter-stew", ParseStatuses.Confirmed), (row.SubjectId, row.SubjectKey, row.ToState));

        // Never the line's own words, which are the author's and not a key.
        Assert.DoesNotContain("olive or canola", row.SubjectKey, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_tag_override_and_its_clearing_are_recorded_with_the_moderators_reason()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.WithLinesAsync("skewered", "8 wooden skewers");
        var moderator = Guid.CreateVersion7();
        recipes.Caller.SignedIn(moderator, PlatformRoleNames.Moderator);

        var set = await recipes.Host.InScopeAsync(provider => provider.GetRequiredService<Domain.Facade.IRecipeTagFacade>()
            .SetAsync(recipe.Id, "peanuts", new SetRecipeTagViewModel(recipe.Version, "does-not-contain", "Wooden skewers are not food."), None));
        Assert.True(set.Succeeded, set.Error?.Code);

        recipes.Host.Clock.Advance(TimeSpan.FromSeconds(1));
        var cleared = await recipes.Host.InScopeAsync(provider => provider.GetRequiredService<Domain.Facade.IRecipeTagFacade>()
            .SetAsync(recipe.Id, "peanuts", new SetRecipeTagViewModel(set.Value!.Version, null, "Read again."), None));
        Assert.True(cleared.Succeeded, cleared.Error?.Code);

        var tags = (await LogAsync(recipes)).Where(row => row.Subject == AdminAuditActions.Subjects.Tag).ToList();

        Assert.Equal(
            [AdminAuditActions.RecipeTagOverrideSet, AdminAuditActions.RecipeTagOverrideCleared],
            tags.Select(row => row.Action));
        Assert.All(tags, row => Assert.Equal(("peanuts", recipe.Id, moderator, PlatformRoleNames.Moderator),
            (row.SubjectKey, row.SubjectId, row.ActorAccountId, row.ActorRole)));
        Assert.Equal(["Wooden skewers are not food.", "Read again."], tags.Select(row => row.Reason));
    }

    [Fact]
    public async Task An_action_the_recipe_refuses_records_nothing()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var created = await recipes.WithLinesAsync("winter-stew", "1 C rice");
        var before = (await LogAsync(recipes)).Count;

        // A stale publish, a stale save, a verdict with no revision to order it by, and a slug another recipe
        // holds: each refuses, and a refused change is not something that happened.
        Assert.False((await recipes.Editor(editors => editors.PublishAsync(created.Id, created.Version + 7, None))).Succeeded);
        Assert.False((await recipes.RenameAsync(created with { Version = created.Version + 7 }, "later-stew")).Succeeded);
        Assert.Equal(TestKitchenApplication.Unusable, await recipes.ApplyTestedAsync(created.Id, revision: 0));

        await recipes.WithLinesAsync("apple-pie", "1 apple");
        Assert.False((await recipes.RenameAsync(created, "apple-pie")).Succeeded);

        // Only the create of apple-pie, which did happen.
        Assert.Equal(before + 1, (await LogAsync(recipes)).Count);
        Assert.DoesNotContain(await LogAsync(recipes), row => row.SubjectKey == "later-stew");
    }

    [Fact]
    public async Task A_deleted_staff_account_leaves_every_action_it_took_and_takes_its_name_off_them()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        await recipes.PublishedAsync("Winter stew", "winter-stew");
        Assert.All(await LogAsync(recipes), row => Assert.Equal(recipes.EditorAccountId, row.ActorAccountId));

        await recipes.EraseAsync(recipes.EditorAccountId);

        var rows = await LogAsync(recipes);
        Assert.Equal(2, rows.Count);
        Assert.All(rows, row => Assert.Null(row.ActorAccountId));

        // The actions are still there and still say what was done, in which role. Compared as a set: two actions
        // recorded inside one tick have no order between them (the record's known gaps).
        Assert.Equal(
            [AdminAuditActions.RecipeCreated, AdminAuditActions.RecipePublished],
            rows.Select(row => row.Action).Order(StringComparer.Ordinal));
        Assert.All(rows, row => Assert.Equal(PlatformRoleNames.Editor, row.ActorRole));
    }
}
