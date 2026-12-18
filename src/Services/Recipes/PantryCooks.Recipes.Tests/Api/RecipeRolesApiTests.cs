using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.Recipes.Domain.Managers.Recipes;
using PantryCooks.Recipes.Tests.Support;

namespace PantryCooks.Recipes.Tests.Api;

/// <summary>
/// Who may do what to a recipe over HTTP (RP.1.7, RC-10): the editors write recipes, the test kitchen reads them and
/// writes none, no platform role implies another, and nothing in a request names the author, the source or the mark
/// (PC-134, PC-135). <b>No route of this service marks a recipe tested</b>: RP.4.2 retired the interim one and the
/// verdict is recorded on the editorial desk (ED-01, PC-138).
/// </summary>
public sealed class RecipeRolesApiTests(RecipesApiFactory api) : IClassFixture<RecipesApiFactory>
{
    private const string Admin = "/api/v1/admin/recipes";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_route_that_marked_a_recipe_tested_is_gone_and_the_test_kitchen_still_reads()
    {
        // RP.4.2 retired it (PC-138): a verdict is recorded on the editorial desk and reaches this service as
        // Editorial.RecipeTested. The route answers nobody — not an editor, and not the test kitchen itself.
        var recipe = await CreatedAsync();

        using var editor = api.AsEditor();
        using var byEditor = await editor.PutAsJsonAsync($"{Admin}/{recipe.Id}/test-kitchen", new { version = recipe.Version, tested = true }, Cancel);
        Assert.Equal(HttpStatusCode.NotFound, byEditor.StatusCode);

        using var tester = api.AsUserWithRoles(PlatformRoleNames.TestKitchen);
        using var byTester = await tester.PutAsJsonAsync($"{Admin}/{recipe.Id}/test-kitchen", new { version = recipe.Version, tested = true }, Cancel);
        Assert.Equal(HttpStatusCode.NotFound, byTester.StatusCode);

        // Reading is still the test kitchen's: the recipe they are about to cook is read here.
        var read = await tester.GetFromJsonAsync<AdminRecipeServiceModel>($"{Admin}/{recipe.Id}", Json, Cancel);
        Assert.False(read!.TestKitchen.Tested);
        Assert.Null(read.TestKitchen.Notes);
    }

    [Fact]
    public async Task The_test_kitchen_reads_recipes_and_writes_none()
    {
        var recipe = await CreatedAsync();
        using var tester = api.AsUserWithRoles(PlatformRoleNames.TestKitchen);

        using var list = await tester.GetAsync(Admin, Cancel);
        using var create = await tester.PostAsJsonAsync(Admin, new { title = "Not mine to write", slug = Slug() }, Cancel);
        using var save = await tester.PutAsJsonAsync($"{Admin}/{recipe.Id}", new { version = recipe.Version, title = "Retitled" }, Cancel);
        using var publish = await tester.PostAsJsonAsync($"{Admin}/{recipe.Id}/publish", new { version = recipe.Version }, Cancel);

        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, create.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, save.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, publish.StatusCode);
    }

    [Fact]
    public async Task A_moderator_reads_the_editors_routes_to_override_a_tag_and_writes_nothing_else()
    {
        // RP.1.9: a moderator overrides a recipe's tags from the version they read, so reading is theirs too.
        var recipe = await CreatedAsync();
        using var moderator = api.AsUserWithRoles(PlatformRoleNames.Moderator);

        using var read = await moderator.GetAsync($"{Admin}/{recipe.Id}", Cancel);
        using var create = await moderator.PostAsJsonAsync(Admin, new { title = "Not mine to write", slug = Slug() }, Cancel);
        using var save = await moderator.PutAsJsonAsync($"{Admin}/{recipe.Id}", new { version = recipe.Version, title = "Retitled" }, Cancel);
        using var publish = await moderator.PostAsJsonAsync($"{Admin}/{recipe.Id}/publish", new { version = recipe.Version }, Cancel);
        using var confirm = await moderator.PutAsJsonAsync(
            $"{Admin}/{recipe.Id}/ingredient-lines/{Guid.NewGuid()}/parse", new { version = recipe.Version }, Cancel);
        using var queue = await moderator.GetAsync($"{Admin}/ingredient-lines/needs-review", Cancel);

        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        Assert.Equal(HttpStatusCode.OK, queue.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, confirm.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, create.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, save.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, publish.StatusCode);
    }

    [Theory]
    [InlineData(PlatformRoleNames.PlatformAdmin)]
    public async Task No_other_role_reads_the_editors_routes(string role)
    {
        var recipe = await CreatedAsync();
        using var other = api.AsUserWithRoles(role);

        using var read = await other.GetAsync($"{Admin}/{recipe.Id}", Cancel);

        Assert.Equal(HttpStatusCode.Forbidden, read.StatusCode);
    }

    [Fact]
    public async Task A_person_with_no_role_is_forbidden_and_a_visitor_is_unauthorized()
    {
        var recipe = await CreatedAsync();
        using var person = api.AsUser();
        using var visitor = api.Anonymous();

        using var byPerson = await person.GetAsync($"{Admin}/{recipe.Id}", Cancel);
        using var byVisitor = await visitor.GetAsync($"{Admin}/{recipe.Id}", Cancel);

        Assert.Equal(HttpStatusCode.Forbidden, byPerson.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, byVisitor.StatusCode);
    }

    [Fact]
    public async Task A_request_that_names_an_author_a_source_or_a_mark_is_written_by_the_caller_from_the_editorial_desk_untested()
    {
        var editorAccount = Guid.CreateVersion7();
        var somebodyElse = Guid.CreateVersion7();
        using var editor = api.AsAccountWithRoles(editorAccount, PlatformRoleNames.Editor);

        using var created = await editor.PostAsJsonAsync(
            Admin,
            new
            {
                title = "Claimed",
                slug = Slug(),
                authorAccountId = somebodyElse,
                source = "community",
                testKitchen = new { tested = true, testedAt = DateTimeOffset.UtcNow },
                testedAt = DateTimeOffset.UtcNow,
            },
            Cancel);

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var recipe = (await created.Content.ReadFromJsonAsync<AdminRecipeServiceModel>(Json, Cancel))!;
        Assert.Equal(editorAccount, recipe.AuthorAccountId);
        Assert.Equal(RecipeSources.Editorial, recipe.Source);
        Assert.False(recipe.TestKitchen.Tested);

        // The same on a save: an editor cannot hand the recipe to someone else or mark it tested by editing it.
        using var saved = await editor.PutAsJsonAsync(
            $"{Admin}/{recipe.Id}",
            new { version = recipe.Version, title = "Claimed again", authorAccountId = somebodyElse, source = "pantrypress", testedAt = DateTimeOffset.UtcNow },
            Cancel);

        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        var after = (await saved.Content.ReadFromJsonAsync<AdminRecipeServiceModel>(Json, Cancel))!;
        Assert.Equal(editorAccount, after.AuthorAccountId);
        Assert.Equal(RecipeSources.Editorial, after.Source);
        Assert.False(after.TestKitchen.Tested);
    }

    [Fact]
    public async Task A_visitor_reads_the_source_and_the_mark_under_the_names_a_page_binds_to_and_no_author()
    {
        var recipe = await CreatedAsync();
        await MarkTestedAsync(recipe.Id, "Give it the full hour.");

        using var editor = api.AsEditor();
        var marked = await editor.GetFromJsonAsync<AdminRecipeServiceModel>($"{Admin}/{recipe.Id}", Json, Cancel);
        using var published = await editor.PostAsJsonAsync($"{Admin}/{recipe.Id}/publish", new { version = marked!.Version }, Cancel);
        Assert.Equal(HttpStatusCode.OK, published.StatusCode);

        using var visitor = api.Anonymous();
        var read = JsonNode.Parse(await visitor.GetStringAsync($"/api/v1/recipes/{recipe.Slug}", Cancel))!.AsObject();

        Assert.Equal("editorial", read["source"]!.GetValue<string>());
        Assert.True(read["testKitchen"]!["tested"]!.GetValue<bool>());
        Assert.NotNull(read["testKitchen"]!["testedAt"]);
        Assert.Equal("Give it the full hour.", read["testKitchen"]!["notes"]!.GetValue<string>());
        Assert.DoesNotContain(read, property => property.Key.Contains("author", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(recipe.AuthorAccountId!.Value.ToString(), read.ToJsonString(), StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(RecipeSources.Imported)]
    [InlineData(RecipeSources.AiAdapted)]
    public async Task Staff_never_read_an_accounts_private_copy(string source)
    {
        var recipe = await CreatedAsync();
        await ForceSourceAsync(recipe.Id, source);

        foreach (var roles in new[] { new[] { PlatformRoleNames.Editor }, new[] { PlatformRoleNames.TestKitchen } })
        {
            using var staff = api.AsUserWithRoles(roles);

            using var read = await staff.GetAsync($"{Admin}/{recipe.Id}", Cancel);
            var page = await staff.GetFromJsonAsync<AdminRecipePageServiceModel>($"{Admin}?q={recipe.Slug}", Json, Cancel);

            Assert.Equal(HttpStatusCode.NotFound, read.StatusCode);
            Assert.Empty(page!.Items);
        }
    }

    [Fact]
    public async Task The_internal_read_the_test_kitchens_desk_makes_is_never_reachable_with_a_persons_token()
    {
        var recipe = await CreatedAsync();

        foreach (var route in new[]
        {
            $"/internal/v1/recipes/test-kitchen/{recipe.Id}",
            $"/internal/v1/recipes/test-kitchen/slugs/{recipe.Slug}",
        })
        {
            using var tester = api.AsUserWithRoles(PlatformRoleNames.TestKitchen);
            using var asUser = await tester.GetAsync(route, Cancel);

            using var anonymous = api.Anonymous();
            using var withNothing = await anonymous.GetAsync(route, Cancel);

            // An internal route takes a service token only (`.claude/rules/auth.md`), so even the role the read was
            // built for authenticates and the route still refuses it.
            Assert.Equal(HttpStatusCode.Forbidden, asUser.StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, withNothing.StatusCode);

            using var service = api.AsService("editorial");
            using var asService = await service.GetAsync(route, Cancel);
            Assert.Equal(HttpStatusCode.OK, asService.StatusCode);
        }
    }

    [Theory]
    [InlineData(RecipeSources.Imported)]
    [InlineData(RecipeSources.AiAdapted)]
    public async Task The_internal_read_answers_nothing_for_an_accounts_private_copy(string source)
    {
        var recipe = await CreatedAsync();
        await ForceSourceAsync(recipe.Id, source);

        using var service = api.AsService("editorial");
        using var byId = await service.GetAsync($"/internal/v1/recipes/test-kitchen/{recipe.Id}", Cancel);
        using var bySlug = await service.GetAsync($"/internal/v1/recipes/test-kitchen/slugs/{recipe.Slug}", Cancel);

        // One account's own, and a recipe nobody has, answer alike (PC-136).
        Assert.Equal(HttpStatusCode.NotFound, byId.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, bySlug.StatusCode);
    }

    /// <summary>
    /// Marks a recipe tested the one way anything does now (ED-01, RP.4.2): the verdict Editorial publishes, applied
    /// through the facade its consumer calls.
    /// </summary>
    private async Task MarkTestedAsync(Guid recipeId, string notes)
    {
        using var scope = api.Services.CreateScope();
        var applied = await scope.ServiceProvider.GetRequiredService<Domain.Facade.IRecipeTestKitchenFacade>()
            .ApplyAsync(
                new Editorial.Contracts.RecipeTestedV1(recipeId, 1, DateTimeOffset.UtcNow, notes), Cancel);

        Assert.Equal(TestKitchenApplication.Marked, applied);
    }

    private async Task ForceSourceAsync(Guid recipeId, string source)
    {
        using var scope = api.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<Domain.RecipesDbContext>();
        var row = context.Recipes.Single(candidate => candidate.Id == recipeId);
        row.Source = source;
        await context.SaveChangesAsync(Cancel);
    }

    private async Task<AdminRecipeServiceModel> CreatedAsync()
    {
        using var editor = api.AsEditor();
        using var created = await editor.PostAsJsonAsync(Admin, new { title = "Roles", slug = Slug() }, Cancel);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        return (await created.Content.ReadFromJsonAsync<AdminRecipeServiceModel>(Json, Cancel))!;
    }

    private static string Slug() => $"roles-{Guid.NewGuid():N}";
}
