using PantryCooks.Recipes.Domain.Managers.Recipes;
using PantryCooks.Recipes.Tests.Support;

namespace PantryCooks.Recipes.Tests.Recipes;

/// <summary>
/// The groups a recipe's ingredients and its method are divided into (RC-03): that a recipe always has one, that
/// the order is the editor's and stays theirs, and that a group's identity survives everything but its deletion —
/// which is what RP.1.4's steps and RP.1.8's ingredient lines will hang from.
/// </summary>
public class GroupTests
{
    [Fact]
    public async Task A_recipe_created_without_groups_has_one_unnamed_group_of_each_kind()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        var created = await recipes.Editor(facade => facade.CreateAsync(
            new CreateRecipeViewModel("Weeknight Chicken Traybake"), CancellationToken.None));

        Assert.True(created.Succeeded, created.Error?.Code);
        var recipe = created.Value!;

        // Not an empty list: from here on every recipe has somewhere for a line and a step to belong.
        Assert.Null(Assert.Single(recipe.IngredientGroups).Name);
        Assert.Null(Assert.Single(recipe.StepGroups).Name);

        Assert.Equal([(recipe.IngredientGroups[0].Id, null, 1)], await recipes.IngredientGroupRowsAsync(recipe.Id));
        Assert.Equal([(recipe.StepGroups[0].Id, null, 1)], await recipes.StepGroupRowsAsync(recipe.Id));
    }

    [Fact]
    public async Task Groups_are_written_in_the_order_they_were_given_and_read_back_in_it()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        var created = await recipes.Editor(facade => facade.CreateAsync(
            new CreateRecipeViewModel(
                "Lasagne",
                IngredientGroups:
                [
                    new RecipeIngredientGroupViewModel(Name: "For the ragù"),
                    new RecipeIngredientGroupViewModel(Name: "For the béchamel"),
                    new RecipeIngredientGroupViewModel(Name: "To assemble"),
                ],
                StepGroups: [new RecipeStepGroupViewModel(Name: "Make the sauces"), new RecipeStepGroupViewModel(Name: "Build it")]),
            CancellationToken.None));

        Assert.True(created.Succeeded, created.Error?.Code);
        var recipe = created.Value!;

        Assert.Equal(
            ["For the ragù", "For the béchamel", "To assemble"],
            recipe.IngredientGroups.Select(group => group.Name));

        Assert.Equal(["Make the sauces", "Build it"], recipe.StepGroups.Select(group => group.Name));

        // Contiguous from 1, in the order given: the position is where the editor put it, not when it was written.
        Assert.Equal([1, 2, 3], (await recipes.IngredientGroupRowsAsync(recipe.Id)).Select(row => row.Position));
        Assert.Equal([1, 2], (await recipes.StepGroupRowsAsync(recipe.Id)).Select(row => row.Position));

        // And again from the editors' read, which is a different query from the one the create answered with.
        var read = await recipes.Editor(facade => facade.GetAsync(recipe.Id, CancellationToken.None));
        Assert.True(read.Succeeded, read.Error?.Code);
        Assert.Equal(
            recipe.IngredientGroups.Select(group => group.Id),
            read.Value!.IngredientGroups.Select(group => group.Id));
    }

    [Fact]
    public async Task A_reorder_keeps_every_group_and_its_id_and_rewrites_the_positions()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync(
            "Lasagne",
            ingredientGroups: ["For the ragù", "For the béchamel", "To assemble"]);

        var before = recipe.IngredientGroups;

        var reordered = await recipes.SaveGroupsAsync(
            recipe,
            ingredientGroups:
            [
                new RecipeIngredientGroupViewModel(before[2].Id, before[2].Name),
                new RecipeIngredientGroupViewModel(before[0].Id, before[0].Name),
                new RecipeIngredientGroupViewModel(before[1].Id, before[1].Name),
            ]);

        Assert.True(reordered.Succeeded, reordered.Error?.Code);

        // The same three groups, the same three ids, in the new order: a step or a line in any of them is still in
        // the group its editor put it in.
        Assert.Equal(
            [before[2].Id, before[0].Id, before[1].Id],
            reordered.Value!.IngredientGroups.Select(group => group.Id));

        Assert.Equal(
            ["To assemble", "For the ragù", "For the béchamel"],
            reordered.Value.IngredientGroups.Select(group => group.Name));

        var rows = await recipes.IngredientGroupRowsAsync(recipe.Id);
        Assert.Equal([1, 2, 3], rows.Select(row => row.Position));
        Assert.Equal(3, await recipes.GroupCountAsync<RecipeIngredientGroup>());
    }

    [Fact]
    public async Task Renaming_a_group_keeps_its_id_and_leaves_the_others_alone()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("Lasagne", ingredientGroups: ["For the sauce", "To assemble"]);

        var renamed = await recipes.SaveGroupsAsync(
            recipe,
            ingredientGroups:
            [
                new RecipeIngredientGroupViewModel(recipe.IngredientGroups[0].Id, "For the ragù"),
                new RecipeIngredientGroupViewModel(recipe.IngredientGroups[1].Id, recipe.IngredientGroups[1].Name),
            ]);

        Assert.True(renamed.Succeeded, renamed.Error?.Code);
        Assert.Equal(
            recipe.IngredientGroups.Select(group => group.Id),
            renamed.Value!.IngredientGroups.Select(group => group.Id));

        Assert.Equal(["For the ragù", "To assemble"], renamed.Value.IngredientGroups.Select(group => group.Name));
    }

    [Fact]
    public async Task A_group_the_save_does_not_name_is_deleted_and_the_rest_close_up()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("Lasagne", ingredientGroups: ["Ragù", "Béchamel", "To assemble"]);

        var saved = await recipes.SaveGroupsAsync(
            recipe,
            ingredientGroups:
            [
                new RecipeIngredientGroupViewModel(recipe.IngredientGroups[0].Id, "Ragù"),
                new RecipeIngredientGroupViewModel(recipe.IngredientGroups[2].Id, "To assemble"),
            ]);

        Assert.True(saved.Succeeded, saved.Error?.Code);
        Assert.Equal(["Ragù", "To assemble"], saved.Value!.IngredientGroups.Select(group => group.Name));

        // The middle one went, and the positions are contiguous again rather than 1 and 3.
        var rows = await recipes.IngredientGroupRowsAsync(recipe.Id);
        Assert.Equal([1, 2], rows.Select(row => row.Position));
        Assert.Equal([recipe.IngredientGroups[0].Id, recipe.IngredientGroups[2].Id], rows.Select(row => row.Id));
    }

    [Fact]
    public async Task A_save_that_names_no_groups_leaves_the_one_the_recipe_already_had()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("Weeknight Chicken Traybake");
        var group = Assert.Single(recipe.IngredientGroups);

        // What an older client, or a screen that never shows grouping, sends: the recipe without the field at all.
        var saved = await recipes.Editor(facade => facade.SaveAsync(
            recipe.Id,
            new SaveRecipeViewModel(recipe.Version, recipe.Title, Summary: recipe.Summary),
            CancellationToken.None));

        Assert.True(saved.Succeeded, saved.Error?.Code);

        // The same group, not a new one: whatever is in it — its lines, its steps — is still in it.
        Assert.Equal(group.Id, Assert.Single(saved.Value!.IngredientGroups).Id);
        Assert.Null(saved.Value.IngredientGroups[0].Name);
        Assert.Equal(1, await recipes.GroupCountAsync<RecipeIngredientGroup>());
    }

    [Fact]
    public async Task An_empty_list_clears_the_grouping_and_keeps_the_first_group()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("Lasagne", ingredientGroups: ["Ragù", "Béchamel"]);

        var saved = await recipes.SaveGroupsAsync(recipe, ingredientGroups: []);

        Assert.True(saved.Succeeded, saved.Error?.Code);

        // An explicit empty list is the one way to say "no grouping", which is one unnamed group — the first of the
        // ones it had, by id. The second really is gone, as a list that does not name it says.
        var left = Assert.Single(saved.Value!.IngredientGroups);
        Assert.Equal(recipe.IngredientGroups[0].Id, left.Id);
        Assert.Null(left.Name);
        Assert.Equal(1, await recipes.GroupCountAsync<RecipeIngredientGroup>());
    }

    [Fact]
    public async Task A_blank_name_is_an_unnamed_group_and_a_name_is_trimmed()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        var created = await recipes.Editor(facade => facade.CreateAsync(
            new CreateRecipeViewModel(
                "Lasagne",
                IngredientGroups: [new RecipeIngredientGroupViewModel(Name: "   "), new RecipeIngredientGroupViewModel(Name: "  For the ragù  ")]),
            CancellationToken.None));

        Assert.True(created.Succeeded, created.Error?.Code);
        Assert.Equal([null, "For the ragù"], created.Value!.IngredientGroups.Select(group => group.Name));
    }

    [Theory]
    [InlineData("ingredientGroups")]
    [InlineData("stepGroups")]
    public async Task Two_groups_may_not_share_a_name_whatever_its_case(string field)
    {
        await using var recipes = await RecipesHost.CreateAsync();

        // Two kinds, one rule, so each kind is asserted against the same pair of names under its own field.
        var created = await recipes.Editor(facade => facade.CreateAsync(
            new CreateRecipeViewModel(
                "Lasagne",
                IngredientGroups: field == "ingredientGroups"
                    ?
                    [
                        new RecipeIngredientGroupViewModel(Name: "For the sauce"),
                        new RecipeIngredientGroupViewModel(Name: "FOR THE SAUCE"),
                    ]
                    : null,
                StepGroups: field == "stepGroups"
                    ?
                    [
                        new RecipeStepGroupViewModel(Name: "For the sauce"),
                        new RecipeStepGroupViewModel(Name: "FOR THE SAUCE"),
                    ]
                    : null),
            CancellationToken.None));

        Assert.False(created.Succeeded);
        Assert.Equal(RecipeErrorCodes.RecipeInvalid, created.Error!.Code);
        Assert.Contains(field, created.Error.FieldErrors.Keys, StringComparer.Ordinal);
        Assert.Equal(0, await recipes.RecipeCountAsync());
    }

    [Fact]
    public async Task Only_one_group_may_be_left_unnamed()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        var created = await recipes.Editor(facade => facade.CreateAsync(
            new CreateRecipeViewModel(
                "Lasagne",
                IngredientGroups: [new RecipeIngredientGroupViewModel(), new RecipeIngredientGroupViewModel(Name: null)]),
            CancellationToken.None));

        Assert.False(created.Succeeded);
        Assert.Equal(RecipeErrorCodes.RecipeInvalid, created.Error!.Code);
        Assert.Contains("ingredientGroups", created.Error.FieldErrors.Keys, StringComparer.Ordinal);
    }

    [Fact]
    public async Task One_unnamed_group_beside_named_ones_is_allowed()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        // The common shape: the main list, then a sauce. The main list has no heading of its own.
        var created = await recipes.Editor(facade => facade.CreateAsync(
            new CreateRecipeViewModel(
                "Lasagne",
                IngredientGroups: [new RecipeIngredientGroupViewModel(), new RecipeIngredientGroupViewModel(Name: "For the sauce")]),
            CancellationToken.None));

        Assert.True(created.Succeeded, created.Error?.Code);
        Assert.Equal([null, "For the sauce"], created.Value!.IngredientGroups.Select(group => group.Name));
    }

    [Fact]
    public async Task A_name_longer_than_the_column_that_holds_it_is_refused_under_its_own_path()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        var created = await recipes.Editor(facade => facade.CreateAsync(
            new CreateRecipeViewModel(
                "Lasagne",
                IngredientGroups:
                [
                    new RecipeIngredientGroupViewModel(Name: "For the ragù"),
                    new RecipeIngredientGroupViewModel(Name: new string('a', RecipeLengths.GroupName + 1)),
                ]),
            CancellationToken.None));

        Assert.False(created.Succeeded);
        Assert.Equal(RecipeErrorCodes.RecipeInvalid, created.Error!.Code);

        // Which group, and which of its fields: an editor fixes the one they typed wrong.
        Assert.Contains("ingredientGroups[1].name", created.Error.FieldErrors.Keys, StringComparer.Ordinal);
    }

    [Fact]
    public async Task More_groups_than_a_recipe_may_have_are_refused()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        var created = await recipes.Editor(facade => facade.CreateAsync(
            new CreateRecipeViewModel(
                "Lasagne",
                IngredientGroups: [.. Enumerable.Range(1, RecipeGroupRules.MaxGroups + 1)
                    .Select(number => new RecipeIngredientGroupViewModel(Name: $"Part {number}"))]),
            CancellationToken.None));

        Assert.False(created.Succeeded);
        Assert.Equal(RecipeErrorCodes.RecipeInvalid, created.Error!.Code);
        Assert.Contains("ingredientGroups", created.Error.FieldErrors.Keys, StringComparer.Ordinal);
    }

    [Fact]
    public async Task An_id_on_a_create_is_refused_because_there_is_nothing_to_identify()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        var created = await recipes.Editor(facade => facade.CreateAsync(
            new CreateRecipeViewModel(
                "Lasagne", IngredientGroups: [new RecipeIngredientGroupViewModel(Guid.CreateVersion7(), "For the ragù")]),
            CancellationToken.None));

        Assert.False(created.Succeeded);
        Assert.Equal(RecipeErrorCodes.RecipeInvalid, created.Error!.Code);
        Assert.Contains("ingredientGroups[0].id", created.Error.FieldErrors.Keys, StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_group_of_another_recipe_cannot_be_moved_onto_this_one()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var mine = await recipes.PublishedAsync("Lasagne", ingredientGroups: ["Ragù"]);
        var theirs = await recipes.PublishedAsync("Moussaka", "moussaka", ingredientGroups: ["Lamb"]);

        var saved = await recipes.SaveGroupsAsync(
            mine, ingredientGroups: [new RecipeIngredientGroupViewModel(theirs.IngredientGroups[0].Id, "Ragù")]);

        Assert.False(saved.Succeeded);
        Assert.Equal(RecipeErrorCodes.RecipeInvalid, saved.Error!.Code);
        Assert.Contains("ingredientGroups[0].id", saved.Error.FieldErrors.Keys, StringComparer.Ordinal);

        // Nothing moved, and neither recipe lost a group.
        Assert.Equal(mine.IngredientGroups[0].Id, Assert.Single(await recipes.IngredientGroupRowsAsync(mine.Id)).Id);
        Assert.Equal(theirs.IngredientGroups[0].Id, Assert.Single(await recipes.IngredientGroupRowsAsync(theirs.Id)).Id);
    }

    [Fact]
    public async Task One_group_named_twice_is_refused()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("Lasagne", ingredientGroups: ["Ragù"]);
        var group = recipe.IngredientGroups[0].Id;

        var saved = await recipes.SaveGroupsAsync(
            recipe,
            ingredientGroups: [new RecipeIngredientGroupViewModel(group, "Ragù"), new RecipeIngredientGroupViewModel(group, "Béchamel")]);

        Assert.False(saved.Succeeded);
        Assert.Equal(RecipeErrorCodes.RecipeInvalid, saved.Error!.Code);
        Assert.Contains("ingredientGroups[1].id", saved.Error.FieldErrors.Keys, StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_save_from_an_older_version_writes_no_group()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("Lasagne", ingredientGroups: ["Ragù"]);

        var first = await recipes.SaveGroupsAsync(
            recipe,
            ingredientGroups:
            [
                new RecipeIngredientGroupViewModel(recipe.IngredientGroups[0].Id, "Ragù"),
                new RecipeIngredientGroupViewModel(Name: "Béchamel"),
            ]);
        Assert.True(first.Succeeded, first.Error?.Code);

        var second = await recipes.SaveGroupsAsync(
            recipe, ingredientGroups: [new RecipeIngredientGroupViewModel(Name: "To assemble")], version: recipe.Version);

        Assert.False(second.Succeeded);
        Assert.Equal(RecipeErrorCodes.Stale, second.Error!.Code);

        // The first editor's two groups are what the recipe has; the second editor's change wrote nothing at all.
        Assert.Equal(["Ragù", "Béchamel"], (await recipes.IngredientGroupRowsAsync(recipe.Id)).Select(row => row.Name));
    }

    [Fact]
    public async Task Problems_with_both_kinds_of_group_are_answered_together()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        var created = await recipes.Editor(facade => facade.CreateAsync(
            new CreateRecipeViewModel(
                "Lasagne",
                IngredientGroups: [new RecipeIngredientGroupViewModel(Name: "Sauce"), new RecipeIngredientGroupViewModel(Name: "sauce")],
                StepGroups: [new RecipeStepGroupViewModel(), new RecipeStepGroupViewModel()]),
            CancellationToken.None));

        Assert.False(created.Succeeded);
        Assert.Equal(
            ["ingredientGroups", "stepGroups"],
            created.Error!.FieldErrors.Keys.OrderBy(key => key, StringComparer.Ordinal));
    }

    [Fact]
    public async Task A_recipe_with_one_group_draws_no_heading_even_when_it_has_a_name()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("Lasagne", "lasagne", ingredientGroups: ["For the ragù"]);

        var read = await recipes.Public(facade => facade.GetBySlugAsync("lasagne", CancellationToken.None));
        Assert.True(read.Succeeded, read.Error?.Code);

        // A heading separates, and there is nothing to separate from. The name is not lost — the editors' answer
        // still carries it — and the page simply has nothing to draw above the one list.
        var group = Assert.Single(read.Value!.IngredientGroups);
        Assert.Equal(recipe.IngredientGroups[0].Id, group.Id);
        Assert.Null(group.Heading);
        Assert.Equal("For the ragù", recipe.IngredientGroups[0].Name);

        Assert.Null(Assert.Single(read.Value.StepGroups).Heading);
    }

    [Fact]
    public async Task A_second_group_brings_the_first_ones_heading_back_without_it_being_typed_again()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("Lasagne", "lasagne", ingredientGroups: ["For the ragù"]);

        var before = await recipes.Public(facade => facade.GetBySlugAsync("lasagne", CancellationToken.None));
        Assert.Null(Assert.Single(before.Value!.IngredientGroups).Heading);

        var saved = await recipes.SaveGroupsAsync(
            recipe,
            ingredientGroups:
            [
                new RecipeIngredientGroupViewModel(recipe.IngredientGroups[0].Id, recipe.IngredientGroups[0].Name),
                new RecipeIngredientGroupViewModel(Name: "For the béchamel"),
            ]);
        Assert.True(saved.Succeeded, saved.Error?.Code);

        var after = await recipes.Public(facade => facade.GetBySlugAsync("lasagne", CancellationToken.None));
        Assert.Equal(["For the ragù", "For the béchamel"], after.Value!.IngredientGroups.Select(group => group.Heading));
    }

    [Fact]
    public async Task An_unnamed_group_beside_a_named_one_draws_no_heading_of_its_own()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        // The main list and a sauce: the sauce is labelled, the main list is not, and both are still groups.
        var created = await recipes.Editor(facade => facade.CreateAsync(
            new CreateRecipeViewModel(
                "Lasagne",
                "lasagne",
                IngredientGroups: [new RecipeIngredientGroupViewModel(), new RecipeIngredientGroupViewModel(Name: "For the sauce")]),
            CancellationToken.None));
        Assert.True(created.Succeeded, created.Error?.Code);

        var published = await recipes.Editor(facade =>
            facade.PublishAsync(created.Value!.Id, created.Value.Version, CancellationToken.None));
        Assert.True(published.Succeeded, published.Error?.Code);

        var read = await recipes.Public(facade => facade.GetBySlugAsync("lasagne", CancellationToken.None));
        Assert.Equal([null, "For the sauce"], read.Value!.IngredientGroups.Select(group => group.Heading));
    }

    [Fact]
    public async Task A_save_that_omits_the_field_leaves_every_group_and_its_heading_alone()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync(
            "Lasagne", "lasagne", ingredientGroups: ["For the ragù", "For the béchamel"]);

        // PC-116, which replaced RP.1.3's rule before anything went inside a group: a client that knows nothing of
        // groups — or a screen renaming a recipe — sends a save without them, and that changes none of them. Under
        // the old rule this request kept the first group and deleted the rest, which would now take the recipe's
        // ingredients and method with it.
        var saved = await recipes.Editor(facade => facade.SaveAsync(
            recipe.Id,
            new SaveRecipeViewModel(recipe.Version, recipe.Title, Summary: recipe.Summary),
            CancellationToken.None));

        Assert.True(saved.Succeeded, saved.Error?.Code);

        Assert.Equal(
            recipe.IngredientGroups.Select(group => (group.Id, group.Name)),
            saved.Value!.IngredientGroups.Select(group => (group.Id, group.Name)));

        Assert.Equal(
            recipe.StepGroups.Select(group => group.Id), saved.Value.StepGroups.Select(group => group.Id));

        Assert.Equal(2, await recipes.GroupCountAsync<RecipeIngredientGroup>());
    }

    [Fact]
    public async Task One_save_may_keep_a_group_insert_one_in_the_middle_and_delete_another()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("Lasagne", ingredientGroups: ["Ragù", "Béchamel", "To assemble"]);

        var saved = await recipes.SaveGroupsAsync(
            recipe,
            ingredientGroups:
            [
                new RecipeIngredientGroupViewModel(recipe.IngredientGroups[0].Id, "Ragù"),
                new RecipeIngredientGroupViewModel(Name: "For the pasta"),
                new RecipeIngredientGroupViewModel(recipe.IngredientGroups[2].Id, "To assemble"),
            ]);

        Assert.True(saved.Succeeded, saved.Error?.Code);

        // All three things at once: one kept where it was, one inserted between, one deleted — and the positions
        // come out exactly 1..n in the order given, which is the whole of what the non-unique index gives up.
        var rows = await recipes.IngredientGroupRowsAsync(recipe.Id);
        Assert.Equal([1, 2, 3], rows.Select(row => row.Position));
        Assert.Equal(["Ragù", "For the pasta", "To assemble"], rows.Select(row => row.Name));
        Assert.Equal(recipe.IngredientGroups[0].Id, rows[0].Id);
        Assert.Equal(recipe.IngredientGroups[2].Id, rows[2].Id);
        Assert.DoesNotContain(recipe.IngredientGroups[1].Id, rows.Select(row => row.Id));
        Assert.Equal(3, await recipes.GroupCountAsync<RecipeIngredientGroup>());
    }

    [Fact]
    public async Task A_null_in_the_list_is_refused_rather_than_taken_for_an_unnamed_group()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("Lasagne", ingredientGroups: [null, "For the sauce"]);

        // The one thing a null cannot mean is "the group that is already here", so reading it as a new unnamed
        // group would insert one and delete the recipe's own unnamed group with everything in it.
        var saved = await recipes.SaveGroupsAsync(
            recipe,
            ingredientGroups:
            [
                null,
                new RecipeIngredientGroupViewModel(recipe.IngredientGroups[1].Id, "For the sauce"),
            ]);

        Assert.False(saved.Succeeded);
        Assert.Equal(RecipeErrorCodes.RecipeInvalid, saved.Error!.Code);
        Assert.Contains("ingredientGroups[0]", saved.Error.FieldErrors.Keys, StringComparer.Ordinal);

        // And both of the recipe's own groups are exactly as they were.
        var rows = await recipes.IngredientGroupRowsAsync(recipe.Id);
        Assert.Equal(recipe.IngredientGroups.Select(group => group.Id), rows.Select(row => row.Id));
        Assert.Equal([null, "For the sauce"], rows.Select(row => row.Name));
    }

    [Fact]
    public async Task A_refused_group_change_writes_nothing_at_all()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync("Lasagne", ingredientGroups: ["Ragù", "Béchamel"]);

        var refused = await recipes.SaveGroupsAsync(
            recipe,
            ingredientGroups:
            [
                new RecipeIngredientGroupViewModel(recipe.IngredientGroups[0].Id, "Ragù"),
                new RecipeIngredientGroupViewModel(Name: "RAGÙ"),
                new RecipeIngredientGroupViewModel(Name: "To assemble"),
            ]);

        Assert.False(refused.Succeeded);

        // Not the third group, not the version, not a position: a refusal is not a partial save.
        var read = await recipes.Editor(facade => facade.GetAsync(recipe.Id, CancellationToken.None));
        Assert.Equal(recipe.Version, read.Value!.Version);
        Assert.Equal(
            recipe.IngredientGroups.Select(group => (group.Id, group.Name)),
            read.Value.IngredientGroups.Select(group => (group.Id, group.Name)));

        Assert.Equal(2, await recipes.GroupCountAsync<RecipeIngredientGroup>());
    }

    [Fact]
    public async Task A_create_refused_for_its_slug_leaves_no_group_behind()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        await recipes.PublishedAsync("Lasagne", "lasagne");

        var created = await recipes.Editor(facade => facade.CreateAsync(
            new CreateRecipeViewModel(
                "Lasagne Again", "lasagne", IngredientGroups: [new RecipeIngredientGroupViewModel(Name: "Ragù")]),
            CancellationToken.None));

        Assert.False(created.Succeeded);
        Assert.Equal(RecipeErrorCodes.SlugTaken, created.Error!.Code);

        // One recipe, and one group: the refused create's group did not outlive the transaction it was in.
        Assert.Equal(1, await recipes.RecipeCountAsync());
        Assert.Equal(1, await recipes.GroupCountAsync<RecipeIngredientGroup>());
    }

    [Fact]
    public async Task A_read_through_a_retired_slug_carries_the_headings_too()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var recipe = await recipes.PublishedAsync(
            "Lasagne", "lasagne", ingredientGroups: ["For the ragù", "For the béchamel"]);

        var renamed = await recipes.RenameAsync(recipe, "classic-lasagne");
        Assert.True(renamed.Succeeded, renamed.Error?.Code);

        var read = await recipes.Public(facade => facade.GetBySlugAsync("lasagne", CancellationToken.None));

        Assert.Equal("lasagne", read.Value!.RedirectedFromSlug);
        Assert.Equal(
            ["For the ragù", "For the béchamel"],
            read.Value.IngredientGroups.Select(group => group.Heading));
    }

    [Theory]
    [InlineData(50)]
    [InlineData(100)]
    public async Task The_bounds_themselves_are_allowed(int bound)
    {
        await using var recipes = await RecipesHost.CreateAsync();

        // 51 groups and 101 characters are refused; 50 and 100 are the bound, not past it.
        var groups = bound == 50
            ? Enumerable.Range(1, RecipeGroupRules.MaxGroups).Select(number => new RecipeIngredientGroupViewModel(Name: $"Part {number}"))
            : [new RecipeIngredientGroupViewModel(Name: $"  {new string('a', RecipeLengths.GroupName)}  ")];

        var created = await recipes.Editor(facade => facade.CreateAsync(
            new CreateRecipeViewModel("Lasagne", IngredientGroups: [.. groups]), CancellationToken.None));

        Assert.True(created.Succeeded, created.Error?.Code);
        Assert.Equal(bound == 50 ? 50 : 1, created.Value!.IngredientGroups.Count);

        // A name is measured after it is trimmed, so the spaces around it are not what makes it too long.
        if (bound == 100)
        {
            Assert.Equal(RecipeLengths.GroupName, created.Value.IngredientGroups[0].Name!.Length);
        }
    }

    [Fact]
    public async Task The_two_kinds_of_group_do_not_share_a_namespace()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        // "For the sauce" can name an ingredient group and a step group of the same recipe: they are read in
        // different places and a reader is never shown the two side by side.
        var created = await recipes.Editor(facade => facade.CreateAsync(
            new CreateRecipeViewModel(
                "Lasagne",
                IngredientGroups: [new RecipeIngredientGroupViewModel(Name: "For the sauce"), new RecipeIngredientGroupViewModel(Name: "To assemble")],
                StepGroups:
                [
                    new RecipeStepGroupViewModel(Name: "For the sauce"),
                    new RecipeStepGroupViewModel(Name: "To assemble"),
                ]),
            CancellationToken.None));

        Assert.True(created.Succeeded, created.Error?.Code);
        Assert.Equal("For the sauce", created.Value!.IngredientGroups[0].Name);
        Assert.Equal("For the sauce", created.Value.StepGroups[0].Name);
        Assert.NotEqual(created.Value.IngredientGroups[0].Id, created.Value.StepGroups[0].Id);
    }
}
