using PantryCooks.Recipes.Domain.Managers.Recipes;
using PantryCooks.Recipes.Tests.Support;

namespace PantryCooks.Recipes.Tests.Recipes;

/// <summary>
/// What a visitor who is not signed in may be shown. A published recipe, and nothing else: every public read has a
/// test that a draft is not returned (<c>.claude/rules/tenancy.md</c>, "Required tests").
/// </summary>
public class PublicReadTests
{
    [Fact]
    public async Task A_draft_answers_exactly_as_a_recipe_that_does_not_exist()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        var draft = await recipes.Editor(facade => facade.CreateAsync(
            new CreateRecipeViewModel("Being Written", "being-written", "Not finished.", null, null),
            CancellationToken.None));
        Assert.True(draft.Succeeded, draft.Error?.Code);

        var asked = await recipes.Public(facade => facade.GetBySlugAsync("being-written", CancellationToken.None));
        var missing = await recipes.Public(facade => facade.GetBySlugAsync("no-such-recipe", CancellationToken.None));

        Assert.False(asked.Succeeded);
        Assert.Equal(missing.Error!.Code, asked.Error!.Code);
        Assert.Equal(missing.Error.Message, asked.Error.Message);
        Assert.Equal(RecipeErrorCodes.RecipeNotFound, asked.Error.Code);
    }

    [Fact]
    public async Task A_retired_slug_of_a_draft_is_not_a_way_in_either()
    {
        await using var recipes = await RecipesHost.CreateAsync();

        var draft = await recipes.Editor(facade => facade.CreateAsync(
            new CreateRecipeViewModel("Being Written", "being-written", null, null, null), CancellationToken.None));
        Assert.True(draft.Succeeded, draft.Error?.Code);

        var renamed = await recipes.RenameAsync(draft.Value!, "still-being-written");
        Assert.True(renamed.Succeeded, renamed.Error?.Code);

        // The redirect is held to the same publication condition as the slug read, so it cannot reach a recipe the
        // slug read could not.
        foreach (var slug in new[] { "being-written", "still-being-written" })
        {
            var answered = await recipes.Public(facade => facade.GetBySlugAsync(slug, CancellationToken.None));
            Assert.False(answered.Succeeded);
            Assert.Equal(RecipeErrorCodes.RecipeNotFound, answered.Error!.Code);
        }
    }

    [Fact]
    public async Task A_public_answer_carries_nothing_but_what_a_page_shows()
    {
        await using var recipes = await RecipesHost.CreateAsync();
        var hero = await recipes.ReadyPictureAsync();
        var recipe = await recipes.PublishedAsync("Weeknight Chicken Traybake", heroPictureAssetId: hero);

        var read = await recipes.Public(facade => facade.GetBySlugAsync(recipe.Slug, CancellationToken.None));
        Assert.True(read.Succeeded, read.Error?.Code);

        // No state for a visitor to interpret, no concurrency token, no editorial bookkeeping: a published recipe is
        // the only thing this read answers, so there is nothing to say about which state it is in.
        var fields = read.Value!.GetType().GetProperties().Select(property => property.Name).ToList();
        Assert.DoesNotContain("Status", fields, StringComparer.Ordinal);
        Assert.DoesNotContain("Version", fields, StringComparer.Ordinal);
        Assert.DoesNotContain("RetiredSlugs", fields, StringComparer.Ordinal);

        // And nothing that names an account: the author arrives in RP.1.7 with the rules about showing them.
        Assert.DoesNotContain(fields, field => field.Contains("Account", StringComparison.OrdinalIgnoreCase));
    }
}
