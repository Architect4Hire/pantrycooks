using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using PantryCooks.Recipes.Domain.Facade;
using PantryCooks.Recipes.Tests.Support;

namespace PantryCooks.Recipes.Tests.Api;

/// <summary>
/// The scaled read over HTTP (RP.2.1): <c>?servings=</c> on the public read, the names a page binds to, and a count
/// the route refuses.
/// </summary>
public sealed class ScalingApiTests(RecipesApiFactory api) : IClassFixture<RecipesApiFactory>
{
    private const string Admin = "/api/v1/admin/recipes";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private async Task<string> PublishedAsync()
    {
        var slug = $"scaled-{Guid.NewGuid():N}"[..20];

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
            title = "Scaled Over HTTP",
            slug,
            yield = new { servings = 4 },
            ingredientGroups = new[] { new { lines = new[] { new { text = $"2 tsp {spice}" }, new { text = "A pinch of salt" } } } },
        }, Cancel);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        var body = JsonNode.Parse(await created.Content.ReadAsStringAsync(Cancel))!;
        using var published = await editor.PostAsJsonAsync(
            $"{Admin}/{body["id"]}/publish", new { version = body["version"]!.GetValue<int>() }, Cancel);
        Assert.Equal(HttpStatusCode.OK, published.StatusCode);
        return slug;
    }

    [Fact]
    public async Task A_visitor_reads_a_recipe_scaled_under_the_names_a_page_binds_to()
    {
        var slug = await PublishedAsync();
        using var visitor = api.Anonymous();

        var page = JsonNode.Parse(await visitor.GetStringAsync($"/api/v1/recipes/{slug}?servings=12", Cancel))!;

        var scaling = page["scaling"]!;
        Assert.Equal(12, scaling["servings"]!.GetValue<int>());
        Assert.Equal(4, scaling["recipeServings"]!.GetValue<int>());
        Assert.Equal(3, scaling["factor"]!["numerator"]!.GetValue<long>());
        Assert.Equal(1, scaling["factor"]!["denominator"]!.GetValue<long>());
        Assert.Equal("kitchen-v1", scaling["rounding"]!.GetValue<string>());

        var lines = page["ingredientGroups"]![0]!["lines"]!.AsArray();
        var scaled = lines[0]!["scaled"]!;
        Assert.Equal("scaled", scaled["state"]!.GetValue<string>());
        Assert.Equal("2 tbsp", scaled["amount"]!.GetValue<string>());
        Assert.Equal("tbsp", scaled["unit"]!.GetValue<string>());
        Assert.Equal("2", scaled["quantity"]!["display"]!.GetValue<string>());
        Assert.Empty(scaled["notes"]!.AsArray());
        Assert.StartsWith("2 tsp ", lines[0]!["text"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Equal("not-scaled", lines[1]!["scaled"]!["state"]!.GetValue<string>());

        // Read as written, nothing is scaled and nothing says it was.
        var asWritten = JsonNode.Parse(await visitor.GetStringAsync($"/api/v1/recipes/{slug}", Cancel))!;
        Assert.Null(asWritten["scaling"]);
        Assert.Null(asWritten["ingredientGroups"]![0]!["lines"]![0]!["scaled"]);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("101")]
    [InlineData("-1")]
    public async Task A_count_outside_one_to_a_hundred_is_a_400_under_servings(string servings)
    {
        var slug = await PublishedAsync();
        using var visitor = api.Anonymous();

        using var response = await visitor.GetAsync($"/api/v1/recipes/{slug}?servings={servings}", Cancel);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = JsonNode.Parse(await response.Content.ReadAsStringAsync(Cancel))!;
        Assert.Equal("recipes.recipe.invalid", problem["code"]!.GetValue<string>());
        Assert.NotNull(problem["errors"]!["servings"]);
    }

    [Theory]
    [InlineData("six")]
    [InlineData("2.5")]
    [InlineData("99999999999")]
    public async Task A_count_that_is_not_a_whole_number_is_a_400_and_never_a_500(string servings)
    {
        var slug = await PublishedAsync();
        using var visitor = api.Anonymous();

        using var response = await visitor.GetAsync($"/api/v1/recipes/{slug}?servings={servings}", Cancel);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
