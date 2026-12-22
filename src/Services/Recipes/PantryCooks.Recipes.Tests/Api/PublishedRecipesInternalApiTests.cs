using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using PantryCooks.Recipes.Contracts;
using PantryCooks.Recipes.Domain.Managers.Recipes;
using PantryCooks.Recipes.Tests.Support;

namespace PantryCooks.Recipes.Tests.Api;

/// <summary>
/// The internal read of every published recipe over HTTP (RP.1.13, PC-179): only a service may make it, and it answers
/// in the shape Recipes' own typed client reads, since that client is what Search's backfill calls.
/// </summary>
public sealed class PublishedRecipesInternalApiTests(RecipesApiFactory api) : IClassFixture<RecipesApiFactory>
{
    private const string Admin = "/api/v1/admin/recipes";

    private const string Internal = "/" + RecipesInternalRoutes.PublishedRecipes;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_service_reads_published_recipes_through_recipes_own_typed_client_and_never_a_draft()
    {
        using var editor = api.AsEditor();
        using var draft = await editor.PostAsJsonAsync(Admin, new { title = "Internal Draft Only" }, Cancel);
        var unpublished = await draft.Content.ReadFromJsonAsync<AdminRecipeServiceModel>(Json, Cancel);
        using var created = await editor.PostAsJsonAsync(Admin, new { title = "Internal Published Recipe" }, Cancel);
        var recipe = await created.Content.ReadFromJsonAsync<AdminRecipeServiceModel>(Json, Cancel);
        using var published = await editor.PostAsJsonAsync(
            $"{Admin}/{recipe!.Id}/publish", new { version = recipe.Version }, Cancel);
        Assert.Equal(HttpStatusCode.OK, published.StatusCode);

        using var search = api.AsService("search");
        var client = new RecipesInternalClient(search);

        var read = new List<RecipeVersionPublishedV1>();
        Guid? after = null;
        do
        {
            var page = await client.GetPublishedRecipesAsync(after, Cancel);
            read.AddRange(page.Recipes);
            after = page.NextAfter;
        }
        while (after is not null);

        var listed = Assert.Single(read, message => message.RecipeId == recipe.Id);
        Assert.Equal("Internal Published Recipe", listed.Title);
        Assert.True(listed.Revision >= 1);
        Assert.DoesNotContain(read, message => message.RecipeId == unpublished!.Id);
    }

    [Fact]
    public async Task The_internal_read_refuses_a_visitor_and_a_signed_in_person()
    {
        using var visitor = api.Anonymous();
        using var person = api.AsUser();
        using var editor = api.AsEditor();

        using var anonymous = await visitor.GetAsync(Internal, Cancel);
        using var asUser = await person.GetAsync(Internal, Cancel);
        using var asEditor = await editor.GetAsync(Internal, Cancel);

        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, asUser.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, asEditor.StatusCode);
    }

    [Fact]
    public async Task A_service_reads_a_recipes_lines_for_a_list_through_the_typed_client_and_never_a_draft()
    {
        using var editor = api.AsEditor();
        using var created = await editor.PostAsJsonAsync(
            Admin,
            new
            {
                title = "Shopping Read Recipe",
                yield = new { text = "Serves 4", servings = 4 },
                ingredientGroups = new[] { new { lines = new[] { new { text = "2 tbsp olive oil" } } } },
            },
            Cancel);
        var recipe = await created.Content.ReadFromJsonAsync<AdminRecipeServiceModel>(Json, Cancel);
        using var draft = await editor.PostAsJsonAsync(Admin, new { title = "Shopping Read Draft" }, Cancel);
        var unpublished = await draft.Content.ReadFromJsonAsync<AdminRecipeServiceModel>(Json, Cancel);
        using (var published = await editor.PostAsJsonAsync($"{Admin}/{recipe!.Id}/publish", new { version = recipe.Version }, Cancel))
        {
            Assert.Equal(HttpStatusCode.OK, published.StatusCode);
        }

        using var household = api.AsService("household");
        var client = new RecipesInternalClient(household);

        var read = await client.GetShoppingAsync(recipe.Id, 8, "us", Cancel);
        Assert.Equal((8, "Shopping Read Recipe"), (read!.Servings, read.Title));
        Assert.Single(read.Lines);
        Assert.Null(await client.GetShoppingAsync(unpublished!.Id, null, null, Cancel));
        await Assert.ThrowsAsync<HttpRequestException>(() => client.GetShoppingAsync(recipe.Id, 0, null, Cancel));

        using var person = api.AsUser();
        using var asUser = await person.GetAsync($"/{RecipeShoppingRoutes.For(recipe.Id, null, null)}", Cancel);
        Assert.Equal(HttpStatusCode.Forbidden, asUser.StatusCode);
    }
}
