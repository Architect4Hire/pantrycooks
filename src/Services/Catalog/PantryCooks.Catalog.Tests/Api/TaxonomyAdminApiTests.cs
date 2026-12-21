using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.Catalog.Domain.Managers.Ingredients;
using PantryCooks.Catalog.Domain.Managers.Taxonomy;
using PantryCooks.Catalog.Tests.Support;

namespace PantryCooks.Catalog.Tests.Api;

/// <summary>
/// The taxonomy editors' routes over HTTP (AD-04, RP.4.5): the <c>Editor</c> role's alone, and every refusal a problem
/// with its code, its retry advice and the field it is about.
/// </summary>
public sealed class TaxonomyAdminApiTests(CatalogApiFactory api) : IClassFixture<CatalogApiFactory>
{
    private const string Admin = "/api/v1/admin/catalog/taxonomy";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static object New(string key, string name) =>
        new { facet = "occasion", key, names = new[] { new { locale = "en-US", name } } };

    private static async Task<AdminTaxonomyTermServiceModel> CreatedAsync(HttpClient editor, string key, string name)
    {
        using var created = await editor.PostAsJsonAsync(Admin, New(key, name), Cancel);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        return (await created.Content.ReadFromJsonAsync<AdminTaxonomyTermServiceModel>(Json, Cancel))!;
    }

    private static async Task<JsonElement> ProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code, string retry)
    {
        Assert.Equal(status, response.StatusCode);
        var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancel)).RootElement;
        Assert.Equal(code, problem.GetProperty("code").GetString());
        Assert.Equal(retry, problem.GetProperty("retry").GetString());
        return problem;
    }

    [Fact]
    public async Task Every_route_refuses_a_visitor_a_person_without_the_role_and_a_service()
    {
        using var editor = api.AsEditor();
        var term = await CreatedAsync(editor, "roles", "Roles");

        (string Name, HttpClient Client, HttpStatusCode Expected)[] callers =
        [
            ("visitor", api.Anonymous(), HttpStatusCode.Unauthorized),
            ("cook", api.AsUser(), HttpStatusCode.Forbidden),
            ("everyone else on the staff", api.AsUserWithRoles(
                PlatformRoleNames.Moderator, PlatformRoleNames.PlatformAdmin, PlatformRoleNames.TestKitchen,
                PlatformRoleNames.Writer, PlatformRoleNames.Publisher), HttpStatusCode.Forbidden),
            ("service", api.AsService("recipes"), HttpStatusCode.Forbidden),
        ];

        foreach (var (name, client, expected) in callers)
        {
            using (client)
            {
                HttpResponseMessage[] answers =
                [
                    await client.GetAsync(Admin, Cancel),
                    await client.GetAsync($"{Admin}/{term.Id}", Cancel),
                    await client.PostAsJsonAsync(Admin, New("nobodys", "Nobody's"), Cancel),
                    await client.PutAsJsonAsync($"{Admin}/{term.Id}", new { version = 1 }, Cancel),
                    await client.PostAsJsonAsync($"{Admin}/{term.Id}/retire", new { version = 1 }, Cancel),
                    await client.PostAsJsonAsync($"{Admin}/{term.Id}/reinstate", new { version = 1 }, Cancel),
                    await client.PostAsJsonAsync($"{Admin}/{term.Id}/merge", new { version = 1 }, Cancel),
                ];

                Assert.All(answers, answer =>
                {
                    Assert.True(answer.StatusCode == expected, $"{name}: {answer.RequestMessage?.RequestUri} answered {answer.StatusCode}");
                    answer.Dispose();
                });
            }
        }
    }

    [Fact]
    public async Task An_editor_creates_renames_retires_reinstates_and_merges_a_term()
    {
        using var editor = api.AsEditor();

        using var response = await editor.PostAsJsonAsync(Admin, New("bbq-day", "BBQ day"), Cancel);
        var created = (await response.Content.ReadFromJsonAsync<AdminTaxonomyTermServiceModel>(Json, Cancel))!;
        Assert.EndsWith($"{Admin}/{created.Id}", response.Headers.Location!.ToString(), StringComparison.OrdinalIgnoreCase);

        async Task<AdminTaxonomyTermServiceModel> Change(Task<HttpResponseMessage> sending)
        {
            using var answer = await sending;
            Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
            return (await answer.Content.ReadFromJsonAsync<AdminTaxonomyTermServiceModel>(Json, Cancel))!;
        }

        var saved = await Change(editor.PutAsJsonAsync($"{Admin}/{created.Id}", new
        {
            version = created.Version,
            names = new[] { new { locale = "en-US", name = "Cookout" } },
            landing = new[] { new { locale = "en-US", lede = "Food for outside.", body = "Light the grill first." } },
        }, Cancel));
        Assert.Equal("Cookout", saved.Names[0].Name);

        var retired = await Change(editor.PostAsJsonAsync($"{Admin}/{created.Id}/retire", new { version = saved.Version }, Cancel));
        var back = await Change(editor.PostAsJsonAsync($"{Admin}/{created.Id}/reinstate", new { version = retired.Version }, Cancel));

        var target = (await editor.GetFromJsonAsync<AdminTaxonomyTermPageServiceModel>($"{Admin}?facet=occasion&q=entertaining", Json, Cancel))!.Items.Single();
        var left = await Change(editor.PostAsJsonAsync(
            $"{Admin}/{created.Id}/merge", new { version = back.Version, intoTermId = target.Id, intoVersion = target.Version }, Cancel));
        Assert.Equal("entertaining", left.Key);

        var gone = await editor.GetFromJsonAsync<AdminTaxonomyTermServiceModel>($"{Admin}/{created.Id}", Json, Cancel);
        Assert.Equal("entertaining", gone!.MergedInto!.Key);
    }

    [Fact]
    public async Task Refusals_carry_the_retry_advice_a_screen_acts_on()
    {
        using var editor = api.AsEditor();
        var term = await CreatedAsync(editor, "refusals", "Refusals");
        using var saved = await editor.PutAsJsonAsync($"{Admin}/{term.Id}", new { version = 1, names = new[] { new { locale = "en-US", name = "Refused" } } }, Cancel);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);

        using var stale = await editor.PostAsJsonAsync($"{Admin}/{term.Id}/retire", new { version = 1 }, Cancel);
        await ProblemAsync(stale, HttpStatusCode.Conflict, CatalogErrorCodes.TermStale, "reread");

        using var keyTaken = await editor.PostAsJsonAsync(Admin, New("refusals", "Another"), Cancel);
        var key = await ProblemAsync(keyTaken, HttpStatusCode.Conflict, CatalogErrorCodes.TermKeyTaken, "none");
        Assert.True(key.GetProperty("errors").TryGetProperty("key", out _));

        using var invalid = await editor.PostAsJsonAsync(Admin, new { }, Cancel);
        var fields = await ProblemAsync(invalid, HttpStatusCode.BadRequest, CatalogErrorCodes.TermInvalid, "none");
        Assert.Equal(["facet", "key", "names"], fields.GetProperty("errors").EnumerateObject().Select(field => field.Name).Order(StringComparer.Ordinal));

        using var mergeInvalid = await editor.PostAsJsonAsync($"{Admin}/{term.Id}/merge", new { version = 2, intoTermId = term.Id, intoVersion = 2 }, Cancel);
        await ProblemAsync(mergeInvalid, HttpStatusCode.BadRequest, CatalogErrorCodes.TermMergeInvalid, "none");

        using var missing = await editor.GetAsync($"{Admin}/{Guid.NewGuid()}", Cancel);
        await ProblemAsync(missing, HttpStatusCode.NotFound, CatalogErrorCodes.TermNotFound, "none");
    }

    [Fact]
    public async Task There_is_no_delete_route()
    {
        using var editor = api.AsEditor();
        var term = await CreatedAsync(editor, "undeletable", "Undeletable");

        using var deleted = await editor.DeleteAsync($"{Admin}/{term.Id}", Cancel);

        Assert.Equal(HttpStatusCode.MethodNotAllowed, deleted.StatusCode);
    }
}
