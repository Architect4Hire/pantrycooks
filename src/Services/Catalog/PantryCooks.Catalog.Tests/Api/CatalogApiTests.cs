using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Catalog.Domain.Managers.Ingredients;
using PantryCooks.Catalog.Tests.Support;
using static PantryCooks.Catalog.Tests.Support.Ingredients;

namespace PantryCooks.Catalog.Tests.Api;

/// <summary>
/// The catalogue's routes over HTTP: the public reads are anyone's, the editors' routes are the <c>Editor</c> role's
/// alone, and a refusal is a problem with its code, its retry advice and the field it is about.
/// </summary>
public sealed class CatalogApiTests(CatalogApiFactory api) : IClassFixture<CatalogApiFactory>
{
    private const string Admin = "/api/v1/admin/catalog/ingredients";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_visitor_who_is_not_signed_in_looks_an_ingredient_up()
    {
        using var visitor = api.Anonymous();

        var lookup = await visitor.GetFromJsonAsync<IngredientLookupServiceModel>("/api/v1/catalog/ingredients/lookup?q=Courgettes", Json, Cancel);
        var suggestions = await visitor.GetFromJsonAsync<IngredientSuggestionsServiceModel>("/api/v1/catalog/ingredients/suggestions?q=zucc", Json, Cancel);
        var zucchini = await visitor.GetFromJsonAsync<IngredientServiceModel>("/api/v1/catalog/ingredients/zucchini", Json, Cancel);
        var reference = await visitor.GetFromJsonAsync<CatalogReferenceServiceModel>("/api/v1/catalog/reference", Json, Cancel);

        Assert.Equal("zucchini", lookup!.Match?.Key);
        Assert.Equal(LookupKinds.SynonymPlural, lookup.Match?.MatchedBy);
        Assert.Equal("zucchini", Assert.Single(suggestions!.Items).Key);
        Assert.Equal(9, zucchini!.Allergens.Count);
        Assert.Equal(["en-US"], reference!.Locales);
        Assert.Equal(9, reference.Allergens.Count);
        Assert.Contains(reference.Units, unit => unit is { Key: "cup", Dimension: "volume", System: "us" });
    }

    [Fact]
    public async Task An_unknown_word_is_answered_200_with_no_match()
    {
        using var visitor = api.Anonymous();

        using var response = await visitor.GetAsync("/api/v1/catalog/ingredients/lookup?q=dragonfruit%20jam", Cancel);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancel)).RootElement;
        Assert.Equal(JsonValueKind.Null, body.GetProperty("match").ValueKind);
    }

    [Fact]
    public async Task A_lookup_with_nothing_to_look_up_is_a_problem_on_its_field()
    {
        using var visitor = api.Anonymous();

        using var response = await visitor.GetAsync("/api/v1/catalog/ingredients/lookup?q=%20", Cancel);
        var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancel)).RootElement;

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(CatalogErrorCodes.LookupInvalid, problem.GetProperty("code").GetString());
        Assert.Equal("none", problem.GetProperty("retry").GetString());
        Assert.True(problem.GetProperty("errors").TryGetProperty("q", out _));
    }

    [Fact]
    public async Task The_editors_routes_refuse_a_visitor_a_person_without_the_role_and_a_service()
    {
        using var visitor = api.Anonymous();
        using var cook = api.AsUser();
        using var moderator = api.AsUserWithRoles(PlatformRoleNames.Moderator, PlatformRoleNames.PlatformAdmin);
        using var service = api.AsService("recipes");

        Assert.Equal(HttpStatusCode.Unauthorized, (await visitor.GetAsync(Admin, Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await cook.GetAsync(Admin, Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await moderator.GetAsync(Admin, Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await service.GetAsync(Admin, Cancel)).StatusCode);

        using var refusedCreate = await cook.PostAsJsonAsync(Admin, New("dragonfruit", "dragonfruit"), Cancel);
        Assert.Equal(HttpStatusCode.Forbidden, refusedCreate.StatusCode);
        using var visitorClient = api.Anonymous();
        Assert.Null((await visitorClient.GetFromJsonAsync<IngredientLookupServiceModel>("/api/v1/catalog/ingredients/lookup?q=dragonfruit", Json, Cancel))!.Match);
    }

    [Fact]
    public async Task An_editor_creates_an_ingredient_and_is_told_where_it_is()
    {
        using var editor = api.AsEditor();

        using var created = await editor.PostAsJsonAsync(Admin,
            New("yuzu", "yuzu", "yuzus", aisle: "produce", allergens: [DoesNotContain("tree-nuts")]), Cancel);

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var body = (await created.Content.ReadFromJsonAsync<AdminIngredientServiceModel>(Json, Cancel))!;
        Assert.EndsWith($"{Admin}/{body.Id}", created.Headers.Location!.ToString(), StringComparison.OrdinalIgnoreCase);

        var read = await editor.GetFromJsonAsync<AdminIngredientServiceModel>($"{Admin}/{body.Id}", Json, Cancel);
        Assert.Equal("yuzu", read!.Key);
        Assert.Equal(1, read.Version);
    }

    [Fact]
    public async Task A_stale_save_is_a_409_the_editor_cures_by_reading_again()
    {
        using var editor = api.AsEditor();
        using var created = await editor.PostAsJsonAsync(Admin, New("kumquat", "kumquat", "kumquats"), Cancel);
        var ingredient = (await created.Content.ReadFromJsonAsync<AdminIngredientServiceModel>(Json, Cancel))!;
        using var first = await editor.PutAsJsonAsync($"{Admin}/{ingredient.Id}", Save(ingredient, save => save with { Aisle = "other" }), Cancel);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        using var stale = await editor.PutAsJsonAsync($"{Admin}/{ingredient.Id}", Save(ingredient), Cancel);
        var problem = JsonDocument.Parse(await stale.Content.ReadAsStringAsync(Cancel)).RootElement;

        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Equal(CatalogErrorCodes.Stale, problem.GetProperty("code").GetString());
        Assert.Equal("reread", problem.GetProperty("retry").GetString());
    }

    [Fact]
    public async Task A_word_another_ingredient_has_is_a_409_on_the_field_that_holds_it()
    {
        using var editor = api.AsEditor();

        using var refused = await editor.PostAsJsonAsync(Admin, New("baby-marrow", "baby marrow", synonyms: [Term("courgette")]), Cancel);
        var problem = JsonDocument.Parse(await refused.Content.ReadAsStringAsync(Cancel)).RootElement;

        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Equal(CatalogErrorCodes.TermTaken, problem.GetProperty("code").GetString());
        Assert.Equal("none", problem.GetProperty("retry").GetString());
        Assert.Contains("zucchini", problem.GetProperty("errors").GetProperty("synonyms[0].singular")[0].GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task There_is_no_delete_route()
    {
        using var editor = api.AsEditor();
        var zucchini = (await editor.GetFromJsonAsync<AdminIngredientPageServiceModel>($"{Admin}?q=zucchini", Json, Cancel))!.Items.Single(item => item.Key == "zucchini");

        using var deleted = await editor.DeleteAsync($"{Admin}/{zucchini.Id}", Cancel);

        Assert.Equal(HttpStatusCode.MethodNotAllowed, deleted.StatusCode);
    }

    [Fact]
    public async Task An_editor_merges_one_ingredient_into_another_over_http()
    {
        using var editor = api.AsEditor();
        using var a = await editor.PostAsJsonAsync(Admin, New("calamansi", "calamansi"), Cancel);
        using var b = await editor.PostAsJsonAsync(Admin, New("calamondin", "calamondin"), Cancel);
        var source = (await a.Content.ReadFromJsonAsync<AdminIngredientServiceModel>(Json, Cancel))!;
        var target = (await b.Content.ReadFromJsonAsync<AdminIngredientServiceModel>(Json, Cancel))!;

        using var merged = await editor.PostAsJsonAsync($"{Admin}/{source.Id}/merge",
            new MergeIngredientViewModel(source.Version, target.Id, target.Version), Cancel);

        Assert.Equal(HttpStatusCode.OK, merged.StatusCode);
        using var visitor = api.Anonymous();
        var read = await visitor.GetFromJsonAsync<IngredientServiceModel>("/api/v1/catalog/ingredients/calamansi", Json, Cancel);
        Assert.Equal("calamondin", read!.Key);
        Assert.Equal("calamansi", read.RedirectedFromKey);
    }
}

/// <summary>The served document matches the reviewed <c>Api/Snapshots/openapi-v1.json</c> (<c>.claude/rules/api-contract.md</c>).</summary>
public sealed class OpenApiContractTests(CatalogApiFactory api) : IClassFixture<CatalogApiFactory>
{
    [Fact]
    public async Task The_served_document_matches_the_reviewed_snapshot()
    {
        using var client = api.Anonymous();
        var document = await client.GetStringAsync("/openapi/v1.json", TestContext.Current.CancellationToken);

        Assert.Empty(OpenApiContract.Differences(document));
    }
}
