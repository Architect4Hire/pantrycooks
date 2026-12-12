using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Search.Domain.Managers.Querying;
using PantryCooks.Search.Tests.Support;

namespace PantryCooks.Search.Tests.Api;

/// <summary>
/// The search over HTTP (RP.1.13): anyone's, signed in or not, because the index holds published recipes only; and a
/// refusal is a problem with its code, its retry advice and the field it is about.
/// </summary>
public sealed class SearchApiTests(SearchApiFactory api) : IClassFixture<SearchApiFactory>
{
    private const string Route = "/api/v1/search/recipes";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_visitor_and_a_signed_in_person_both_search_with_the_same_answer()
    {
        using var visitor = api.Anonymous();
        using var person = api.AsUser();

        var anonymous = await visitor.GetFromJsonAsync<RecipeSearchServiceModel>($"{Route}?q=chicken&sort=newest&limit=5", Json, Cancel);
        var signedIn = await person.GetFromJsonAsync<RecipeSearchServiceModel>($"{Route}?q=chicken&sort=newest&limit=5", Json, Cancel);

        Assert.Equal(("chicken", SearchSorts.Newest), (anonymous!.Query, anonymous.Sort));
        Assert.Equivalent(anonymous, signedIn);
    }

    [Fact]
    public async Task A_bad_request_is_a_problem_naming_the_field()
    {
        using var visitor = api.Anonymous();

        using var response = await visitor.GetAsync($"{Route}?q=chicken&sort=cheapest", Cancel);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = JsonNode.Parse(await response.Content.ReadAsStringAsync(Cancel))!;
        Assert.Equal(SearchErrorCodes.QueryInvalid, (string?)problem["code"]);
        Assert.Equal("none", (string?)problem["retry"]);
        Assert.NotNull(problem["errors"]!["sort"]);
    }

    [Fact]
    public async Task An_index_that_does_not_answer_is_a_503_to_try_again_later()
    {
        using var visitor = api.Anonymous();
        api.Index.Unavailable = true;
        try
        {
            using var response = await visitor.GetAsync($"{Route}?q=chicken", Cancel);

            Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
            var problem = JsonNode.Parse(await response.Content.ReadAsStringAsync(Cancel))!;
            Assert.Equal(SearchErrorCodes.IndexUnavailable, (string?)problem["code"]);
            Assert.Equal("later", (string?)problem["retry"]);
        }
        finally
        {
            api.Index.Unavailable = false;
        }
    }
}

public sealed class OpenApiContractTests(SearchApiFactory api) : IClassFixture<SearchApiFactory>
{
    [Fact]
    public async Task The_served_document_matches_the_reviewed_snapshot()
    {
        using var client = api.Anonymous();
        var document = await client.GetStringAsync("/openapi/v1.json", TestContext.Current.CancellationToken);

        Assert.Empty(OpenApiContract.Differences(document));
    }
}
