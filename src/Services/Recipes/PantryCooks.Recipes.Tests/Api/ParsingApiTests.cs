using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.Recipes.Domain.Facade;
using PantryCooks.Recipes.Tests.Support;

namespace PantryCooks.Recipes.Tests.Api;

/// <summary>
/// The parse over HTTP (RP.1.8): the names a page and an editors' screen bind to, the confirmation and the review queue
/// and who may use them, and the measured batch.
/// </summary>
public sealed class ParsingApiTests(RecipesApiFactory api) : IClassFixture<RecipesApiFactory>
{
    private const string Admin = "/api/v1/admin/recipes";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_line_s_parse_and_a_visitor_s_structure_are_under_the_names_a_page_binds_to()
    {
        var slug = Slug();

        // An ingredient of this test's own, so the factory's shared projection cannot surprise it.
        var spice = $"spice{Guid.NewGuid():N}"[..16];
        await using (var scope = api.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<IRecipeIngredientFacade>()
                .ApplyIngredientAsync(TestIngredients.Ingredient(spice, spice), Cancel);
        }

        using var editor = api.AsEditor();
        using var created = await editor.PostAsJsonAsync(Admin, new
        {
            title = "Over HTTP",
            slug,
            ingredientGroups = new[] { new { lines = new[] { new { text = "1 1/2 Tbsp lemon juice" }, new { text = $"{spice}, to taste" } } } },
        }, Cancel);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        var body = JsonNode.Parse(await created.Content.ReadAsStringAsync(Cancel))!;
        var line = body["ingredientGroups"]![0]!["lines"]![0]!;
        var parse = line["parse"]!;

        Assert.Equal("1 1/2 Tbsp lemon juice", line["text"]!.GetValue<string>());
        Assert.Equal("needs-review", parse["status"]!.GetValue<string>());
        Assert.Equal(40, parse["confidence"]!.GetValue<int>());
        Assert.Equal("no-ingredient", parse["reasons"]![0]!.GetValue<string>());
        Assert.Equal("2026.12.1", parse["parserVersion"]!.GetValue<string>());

        var quantity = parse["structure"]!["quantity"]!;
        Assert.Equal("amount", quantity["kind"]!.GetValue<string>());
        Assert.Equal(3, quantity["value"]!["numerator"]!.GetValue<long>());
        Assert.Equal(2, quantity["value"]!["denominator"]!.GetValue<long>());
        Assert.Equal("1 1/2", quantity["display"]!.GetValue<string>());
        Assert.Equal("tbsp", parse["structure"]!["unit"]!.GetValue<string>());
        Assert.Equal("Tbsp", parse["structure"]!["unitText"]!.GetValue<string>());
        Assert.Null(parse["structure"]!["ingredient"]);

        using var published = await editor.PostAsJsonAsync($"{Admin}/{body["id"]}/publish", new { version = body["version"]!.GetValue<int>() }, Cancel);
        Assert.Equal(HttpStatusCode.OK, published.StatusCode);

        using var visitor = api.CreateClient();
        var page = JsonNode.Parse(await visitor.GetStringAsync($"/api/v1/recipes/{slug}", Cancel))!;
        var lines = page["ingredientGroups"]![0]!["lines"]!.AsArray();

        // Waiting for a person: no structure. Trusted: structure, and nothing about the parser.
        Assert.Null(lines[0]!["structure"]);
        Assert.Null(lines[0]!["parse"]);
        Assert.Equal("to-taste", lines[1]!["structure"]!["quantity"]!["kind"]!.GetValue<string>());
        Assert.Equal(spice, lines[1]!["structure"]!["item"]!.GetValue<string>());
        Assert.Equal(spice, lines[1]!["structure"]!["ingredient"]!["key"]!.GetValue<string>());
        Assert.Equal(spice, lines[1]!["structure"]!["ingredient"]!["name"]!.GetValue<string>());
        Assert.False(lines[1]!["structure"]!["optional"]!.GetValue<bool>());
    }

    [Fact]
    public async Task An_editor_confirms_a_line_and_the_test_kitchen_reads_the_queue_and_confirms_nothing()
    {
        var recipe = await CreatedWithLineAsync("1 Tbsp lime juice");
        var lineId = recipe["ingredientGroups"]![0]!["lines"]![0]!["id"]!.GetValue<Guid>();
        var version = recipe["version"]!.GetValue<int>();
        var route = $"{Admin}/{recipe["id"]}/ingredient-lines/{lineId}/parse";
        var confirmation = new
        {
            version,
            quantity = new { kind = "amount", value = new { numerator = 1, denominator = 1 } },
            unit = "tbsp",
            unitText = "Tbsp",
            item = "lime juice",
        };

        using var tester = api.AsUserWithRoles(PlatformRoleNames.TestKitchen);
        using var queue = await tester.GetAsync($"{Admin}/ingredient-lines/needs-review?limit=200", Cancel);
        Assert.Equal(HttpStatusCode.OK, queue.StatusCode);
        Assert.Contains(
            JsonNode.Parse(await queue.Content.ReadAsStringAsync(Cancel))!["items"]!.AsArray(),
            item => item!["lineId"]!.GetValue<Guid>() == lineId);

        using var byTester = await tester.PutAsJsonAsync(route, confirmation, Cancel);
        Assert.Equal(HttpStatusCode.Forbidden, byTester.StatusCode);

        using var moderator = api.AsUserWithRoles(PlatformRoleNames.Moderator);
        using var byModerator = await moderator.PutAsJsonAsync(route, confirmation, Cancel);
        Assert.Equal(HttpStatusCode.Forbidden, byModerator.StatusCode);

        using var visitor = api.CreateClient();
        using var byVisitor = await visitor.PutAsJsonAsync(route, confirmation, Cancel);
        Assert.Equal(HttpStatusCode.Unauthorized, byVisitor.StatusCode);

        using var editor = api.AsEditor();
        using var confirmed = await editor.PutAsJsonAsync(route, confirmation, Cancel);
        Assert.Equal(HttpStatusCode.OK, confirmed.StatusCode);

        var parse = JsonNode.Parse(await confirmed.Content.ReadAsStringAsync(Cancel))!["ingredientGroups"]![0]!["lines"]![0]!["parse"]!;
        Assert.Equal("confirmed", parse["status"]!.GetValue<string>());
        Assert.Equal(100, parse["confidence"]!.GetValue<int>());
        Assert.Null(parse["parserVersion"]);
    }

    [Fact]
    public async Task A_confirmation_whose_figures_are_not_numbers_is_refused_before_the_recipe()
    {
        var recipe = await CreatedWithLineAsync("1 Tbsp lime juice");
        var lineId = recipe["ingredientGroups"]![0]!["lines"]![0]!["id"]!.GetValue<Guid>();

        using var editor = api.AsEditor();
        using var refused = await editor.PutAsJsonAsync(
            $"{Admin}/{recipe["id"]}/ingredient-lines/{lineId}/parse",
            new { version = recipe["version"]!.GetValue<int>(), quantity = new { kind = "amount", value = new { numerator = "one", denominator = 1 } } },
            Cancel);

        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
    }

    [Fact]
    public async Task A_measured_batch_goes_in_and_comes_out_under_its_names()
    {
        using var editor = api.AsEditor();
        using var created = await editor.PostAsJsonAsync(Admin, new
        {
            title = "Loaves",
            slug = Slug(),
            yield = new
            {
                text = "Two loaves",
                servings = 16,
                batch = new { quantity = new { kind = "amount", value = new { numerator = 2, denominator = 1 } }, unitText = "loaves" },
            },
        }, Cancel);

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var batch = JsonNode.Parse(await created.Content.ReadAsStringAsync(Cancel))!["yield"]!["batch"]!;
        Assert.Equal("2", batch["quantity"]!["display"]!.GetValue<string>());
        Assert.Equal("loaves", batch["unitText"]!.GetValue<string>());
        Assert.Null(batch["unit"]);
    }

    private async Task<JsonNode> CreatedWithLineAsync(string text)
    {
        using var editor = api.AsEditor();
        using var created = await editor.PostAsJsonAsync(Admin, new
        {
            title = "Queue",
            slug = Slug(),
            ingredientGroups = new[] { new { lines = new[] { new { text } } } },
        }, Cancel);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        return JsonNode.Parse(await created.Content.ReadAsStringAsync(Cancel))!;
    }

    private static string Slug() => $"parse-{Guid.NewGuid():N}";
}
