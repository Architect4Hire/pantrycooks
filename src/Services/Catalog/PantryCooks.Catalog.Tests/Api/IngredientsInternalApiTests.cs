using System.Net;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Catalog.Tests.Support;

namespace PantryCooks.Catalog.Tests.Api;

/// <summary>
/// The internal ingredient read over HTTP (RP.1.8, PC-141): only a service may make it, and it answers in the shape
/// Catalog's own typed client reads, since that client is what Recipes' backfill calls.
/// </summary>
public sealed class IngredientsInternalApiTests(CatalogApiFactory api) : IClassFixture<CatalogApiFactory>
{
    private const string Internal = "/" + CatalogInternalRoutes.Ingredients;

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_service_reads_every_ingredient_through_catalog_s_own_typed_client_and_follows_the_key()
    {
        using var recipes = api.AsService("recipes");
        var client = new CatalogInternalClient(recipes);

        var first = await client.GetIngredientsAsync(null, Cancel);

        var onion = Assert.Single(first.Ingredients, ingredient => ingredient.Key == "onion");
        Assert.Equal(IngredientStates.Active, onion.State);
        Assert.Contains(new IngredientWordV1("en-US", "yellow onion", IngredientWordKinds.Synonym), onion.Words);
        Assert.Equal(new IngredientNameV1("en-US", "onion", "onions"), Assert.Single(onion.Names));

        // The page after a key starts after it.
        var after = await client.GetIngredientsAsync("onion", Cancel);
        Assert.All(after.Ingredients, ingredient => Assert.True(string.CompareOrdinal(ingredient.Key, "onion") > 0, ingredient.Key));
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
}
