using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Catalog.Domain.Managers.Taxonomy;
using PantryCooks.Catalog.Tests.Support;

namespace PantryCooks.Catalog.Tests.Api;

/// <summary>
/// The taxonomy's two reads over HTTP (RP.1.6): the public read anyone may make, and the internal read only a
/// service may — answered in the shape Catalog's own typed client reads, since that client is what Recipes calls.
/// </summary>
public sealed class TaxonomyApiTests(CatalogApiFactory api) : IClassFixture<CatalogApiFactory>
{
    private const string Internal = "/" + CatalogInternalRoutes.TaxonomyTerms;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_visitor_who_is_not_signed_in_reads_the_terms_a_recipe_may_be_given()
    {
        using var visitor = api.Anonymous();

        var all = await visitor.GetFromJsonAsync<TaxonomyServiceModel>("/api/v1/catalog/taxonomy", Json, Cancel);
        var cuisines = await visitor.GetFromJsonAsync<TaxonomyServiceModel>("/api/v1/catalog/taxonomy?facet=cuisine", Json, Cancel);

        Assert.Equal(TaxonomyFacets.All, all!.Facets.Select(facet => facet.Facet));
        Assert.Equal(StarterTaxonomy.Terms.Count, all.Facets.Sum(facet => facet.Terms.Count));
        Assert.Contains(new TaxonomyTermServiceModel("italian", "Italian"), Assert.Single(cuisines!.Facets).Terms);
    }

    [Fact]
    public async Task A_facet_there_is_not_is_a_problem_on_its_field()
    {
        using var visitor = api.Anonymous();

        using var response = await visitor.GetAsync("/api/v1/catalog/taxonomy?facet=flavour", Cancel);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancel)).RootElement;
        Assert.Equal("catalog.lookup.invalid", body.GetProperty("code").GetString());
        Assert.True(body.GetProperty("errors").TryGetProperty("facet", out _));
    }

    [Fact]
    public async Task A_service_reads_every_term_through_catalogs_own_typed_client()
    {
        using var recipes = api.AsService("recipes");
        var client = new CatalogInternalClient(recipes);

        var terms = await client.GetTaxonomyTermsAsync(Cancel);

        Assert.Equal(StarterTaxonomy.Terms.Count, terms.Terms.Count);
        var italian = terms.Terms.Single(term => term is { Facet: TaxonomyFacets.Cuisine, Key: "italian" });
        Assert.NotEqual(Guid.Empty, italian.TermId);
        Assert.Equal(TaxonomyTermStates.Active, italian.State);

        // Created, and then given its hub's words (RP.4.5), which the read carries for a service filling its copy.
        Assert.Equal(2, italian.Version);
        Assert.Equal(new TaxonomyTermNameV1(TaxonomyLocales.Default, "Italian"), Assert.Single(italian.Names));
        Assert.Null(italian.MergedIntoId);
        var landing = Assert.Single(italian.Landing!);
        Assert.Equal(TaxonomyLocales.Default, landing.Locale);
        Assert.NotEmpty(landing.Lede);
        Assert.NotEmpty(landing.Paragraphs);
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

        // A user token is never a service's, whatever role it carries: the internal route takes service tokens only.
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, asUser.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, asEditor.StatusCode);
    }
}
