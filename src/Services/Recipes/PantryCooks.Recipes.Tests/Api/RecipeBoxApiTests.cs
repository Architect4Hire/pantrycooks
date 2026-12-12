using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using PantryCooks.Recipes.Domain.Managers.RecipeBox;
using PantryCooks.Recipes.Domain.Managers.Recipes;
using PantryCooks.Recipes.Tests.Support;

namespace PantryCooks.Recipes.Tests.Api;

/// <summary>
/// The recipe box over HTTP (<c>/api/v1/me/recipe-box</c>, RP.1.19): which token each route takes, the statuses a
/// save answers with, and that one signed-in account's box is never another's.
/// </summary>
public sealed class RecipeBoxApiTests(RecipesApiFactory api) : IClassFixture<RecipesApiFactory>
{
    private const string Admin = "/api/v1/admin/recipes";
    private const string Box = "/api/v1/me/recipe-box";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Every_box_route_needs_a_signed_in_person()
    {
        using var anonymous = api.Anonymous();
        var recipeId = Guid.CreateVersion7();

        using var list = await anonymous.GetAsync(Box, Cancel);
        using var folders = await anonymous.GetAsync($"{Box}/folders", Cancel);
        using var states = await anonymous.GetAsync($"{Box}/saves?recipes={recipeId}", Cancel);
        using var save = await anonymous.PostAsJsonAsync($"{Box}/saves", new { recipeId }, Cancel);
        using var note = await anonymous.GetAsync($"{Box}/saves/{recipeId}/note", Cancel);

        foreach (var response in new[] { list, folders, states, save, note })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }
    }

    [Fact]
    public async Task A_service_token_has_no_box_of_its_own()
    {
        // Internal callers act as themselves (`.claude/rules/auth.md`): a product route takes a user token only, so
        // the token authenticates and the route still refuses it.
        using var service = api.AsService("search");

        using var list = await service.GetAsync(Box, Cancel);
        using var save = await service.PostAsJsonAsync($"{Box}/saves", new { recipeId = Guid.CreateVersion7() }, Cancel);

        Assert.Equal(HttpStatusCode.Forbidden, list.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, save.StatusCode);
    }

    [Fact]
    public async Task Saving_answers_created_once_and_then_ok_and_the_entry_is_in_the_box()
    {
        var recipe = await PublishedAsync();
        using var cook = api.AsUser();

        using var first = await cook.PostAsJsonAsync($"{Box}/saves", new { recipeId = recipe.Id }, Cancel);
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);

        var entry = await first.Content.ReadFromJsonAsync<RecipeBoxEntryServiceModel>(Json, Cancel);
        Assert.Equal(recipe.Id, entry!.RecipeId);
        Assert.True(entry.Available);

        using var again = await cook.PostAsJsonAsync($"{Box}/saves", new { recipeId = recipe.Id }, Cancel);
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);

        var page = await cook.GetFromJsonAsync<RecipeBoxPageServiceModel>(Box, Json, Cancel);
        Assert.Contains(page!.Items, saved => saved.RecipeId == recipe.Id);

        using var removed = await cook.DeleteAsync($"{Box}/saves/{recipe.Id}", Cancel);
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);

        using var gone = await cook.DeleteAsync($"{Box}/saves/{recipe.Id}", Cancel);
        Assert.Equal(HttpStatusCode.NotFound, gone.StatusCode);
    }

    [Fact]
    public async Task A_draft_cannot_be_saved_and_says_only_that_there_is_no_such_recipe()
    {
        using var editor = api.AsEditor();
        using var created = await editor.PostAsJsonAsync(Admin, new { title = "Box draft", slug = Slug() }, Cancel);
        var draft = (await created.Content.ReadFromJsonAsync<AdminRecipeServiceModel>(Json, Cancel))!;

        using var cook = api.AsUser();
        using var refused = await cook.PostAsJsonAsync($"{Box}/saves", new { recipeId = draft.Id }, Cancel);

        Assert.Equal(HttpStatusCode.NotFound, refused.StatusCode);
        var problem = await refused.Content.ReadFromJsonAsync<JsonDocument>(Cancel);
        Assert.Equal(RecipeErrorCodes.RecipeNotFound, problem!.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task One_signed_in_accounts_box_is_not_another_signed_in_accounts()
    {
        var recipe = await PublishedAsync();
        var mine = Guid.CreateVersion7();
        var theirs = Guid.CreateVersion7();

        using var me = api.AsUser(mine);
        using var them = api.AsUser(theirs);

        using var saved = await me.PostAsJsonAsync($"{Box}/saves", new { recipeId = recipe.Id }, Cancel);
        Assert.Equal(HttpStatusCode.Created, saved.StatusCode);

        var entry = (await saved.Content.ReadFromJsonAsync<RecipeBoxEntryServiceModel>(Json, Cancel))!;
        using var noted = await me.PutAsJsonAsync(
            $"{Box}/saves/{recipe.Id}/note", new { version = entry.Version, text = "Mine alone." }, Cancel);
        Assert.Equal(HttpStatusCode.OK, noted.StatusCode);

        // Nothing of mine reaches them: not the entry, not the note, not the state a card draws.
        var theirPage = await them.GetFromJsonAsync<RecipeBoxPageServiceModel>(Box, Json, Cancel);
        Assert.DoesNotContain(theirPage!.Items, saved => saved.RecipeId == recipe.Id);

        using var theirNote = await them.GetAsync($"{Box}/saves/{recipe.Id}/note", Cancel);
        Assert.Equal(HttpStatusCode.NotFound, theirNote.StatusCode);

        using var theirRemoval = await them.DeleteAsync($"{Box}/saves/{recipe.Id}", Cancel);
        Assert.Equal(HttpStatusCode.NotFound, theirRemoval.StatusCode);

        var theirStates = await them.GetFromJsonAsync<RecipeBoxSaveStatesServiceModel>(
            $"{Box}/saves?recipes={recipe.Id}", Json, Cancel);
        Assert.Empty(theirStates!.Items);

        // And mine is as I left it.
        var myNote = await me.GetFromJsonAsync<RecipeBoxNoteServiceModel>($"{Box}/saves/{recipe.Id}/note", Json, Cancel);
        Assert.Equal("Mine alone.", myNote!.Text);
    }

    [Fact]
    public async Task A_folder_is_made_filled_and_deleted_over_HTTP_and_its_recipes_stay()
    {
        var recipe = await PublishedAsync();
        using var cook = api.AsUser();

        using var created = await cook.PostAsJsonAsync($"{Box}/folders", new { name = $"Shelf {Guid.NewGuid():N}" }, Cancel);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var folder = (await created.Content.ReadFromJsonAsync<RecipeBoxFolderServiceModel>(Json, Cancel))!;

        using var saved = await cook.PostAsJsonAsync(
            $"{Box}/saves", new { recipeId = recipe.Id, folderId = folder.Id }, Cancel);
        Assert.Equal(HttpStatusCode.Created, saved.StatusCode);

        var folders = await cook.GetFromJsonAsync<RecipeBoxFoldersServiceModel>($"{Box}/folders", Json, Cancel);
        Assert.Equal(1, folders!.Folders.Single(shelf => shelf.Id == folder.Id).Count);

        using var deleted = await cook.DeleteAsync($"{Box}/folders/{folder.Id}", Cancel);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);

        var page = await cook.GetFromJsonAsync<RecipeBoxPageServiceModel>($"{Box}?folder=unsorted", Json, Cancel);
        Assert.Contains(page!.Items, entry => entry.RecipeId == recipe.Id && entry.FolderId is null);
    }

    private async Task<AdminRecipeServiceModel> PublishedAsync()
    {
        using var editor = api.AsEditor();

        using var created = await editor.PostAsJsonAsync(Admin, new { title = "Box recipe", slug = Slug() }, Cancel);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var recipe = (await created.Content.ReadFromJsonAsync<AdminRecipeServiceModel>(Json, Cancel))!;

        using var published = await editor.PostAsJsonAsync(
            $"{Admin}/{recipe.Id}/publish", new { version = recipe.Version }, Cancel);
        Assert.Equal(HttpStatusCode.OK, published.StatusCode);

        return (await published.Content.ReadFromJsonAsync<AdminRecipeServiceModel>(Json, Cancel))!;
    }

    private static string Slug() => $"box-{Guid.NewGuid():N}";
}
