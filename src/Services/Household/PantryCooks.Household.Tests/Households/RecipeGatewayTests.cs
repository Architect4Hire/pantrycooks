using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using PantryCooks.Household.Domain.Gateways.Recipes;
using PantryCooks.Recipes.Contracts;

namespace PantryCooks.Household.Tests.Households;

/// <summary>
/// The one hop to Recipes, through its own typed client (SL-01, RP.5.2): the address it asks, and what each of Recipes'
/// answers becomes. A Recipes that is down, slow or speaks nonsense costs the add and never fails the request with a 500.
/// </summary>
public sealed class RecipeGatewayTests
{
    private static readonly Guid RecipeId = Guid.Parse("0193a6c0-0000-7000-8000-00000000aaaa");

    private static async Task<(RecipeRead Read, Uri? Asked)> ReadAsync(
        Func<HttpResponseMessage> answer, int? servings = null, string? units = null, CancellationToken? cancel = null)
    {
        var handler = new Stub(answer);
        using var http = new HttpClient(handler) { BaseAddress = new Uri("http://recipes.test/") };
        var gateway = new RecipeShoppingGateway(new RecipesInternalClient(http), NullLogger<RecipeShoppingGateway>.Instance);
        return (await gateway.ReadAsync(RecipeId, servings, units, cancel ?? TestContext.Current.CancellationToken), handler.Asked);
    }

    private static HttpResponseMessage Json(string body, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    [Fact]
    public async Task It_asks_for_the_pages_count_and_system_and_maps_the_answer_into_households_own_shape()
    {
        var (read, asked) = await ReadAsync(() => Json($$"""
            {"recipeId":"{{RecipeId}}","slug":"pancakes","title":"Pancakes","servings":8,"lines":[
              {"lineId":"0193a6c0-0000-7000-8000-0000000000a1","shown":"960 ml milk","amount":"960 ml",
               "quantity":{"kind":"range","numerator":2,"denominator":1,"highNumerator":3,"highDenominator":1},
               "unit":"ml","ingredientKey":"milk","ingredientName":"Milk","item":null,"optional":true}]}
            """), servings: 8, units: "metric");

        Assert.Equal($"/internal/v1/recipes/shopping/{RecipeId}?servings=8&units=metric", asked!.PathAndQuery);
        Assert.Equal(RecipeReadStatus.Found, read.Status);
        var line = Assert.Single(read.Recipe!.Lines);
        Assert.Equal(("Milk", "960 ml", "range", 2L, 3L, true), (line.IngredientName, line.Amount, line.QuantityKind, line.Numerator!.Value, line.HighNumerator!.Value, line.Optional));
    }

    [Fact]
    public async Task Without_a_count_or_a_system_it_asks_for_the_recipe_as_written()
    {
        var (_, asked) = await ReadAsync(() => new HttpResponseMessage(HttpStatusCode.NotFound));

        Assert.Equal($"/internal/v1/recipes/shopping/{RecipeId}", asked!.PathAndQuery);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, "NotFound")]
    [InlineData(HttpStatusCode.BadRequest, "Refused")]
    [InlineData(HttpStatusCode.InternalServerError, "Unavailable")]
    [InlineData(HttpStatusCode.ServiceUnavailable, "Unavailable")]
    public async Task Each_answer_becomes_what_household_can_say(HttpStatusCode status, string expected) =>
        Assert.Equal(expected, (await ReadAsync(() => new HttpResponseMessage(status))).Read.Status.ToString());

    [Fact]
    public async Task An_answer_that_is_not_the_contract_and_one_that_never_comes_are_unavailable()
    {
        Assert.Equal(RecipeReadStatus.Unavailable, (await ReadAsync(() => Json("{\"recipeId\": 12"))).Read.Status);
        Assert.Equal(RecipeReadStatus.Unavailable, (await ReadAsync(() => throw new TaskCanceledException("timed out"))).Read.Status);
        Assert.Equal(RecipeReadStatus.Unavailable, (await ReadAsync(() => throw new HttpRequestException("refused"))).Read.Status);
    }

    [Fact]
    public async Task A_caller_that_gives_up_is_not_told_recipes_is_down()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            ReadAsync(() => throw new TaskCanceledException("cancelled"), cancel: cancelled.Token));
    }

    private sealed class Stub(Func<HttpResponseMessage> answer) : HttpMessageHandler
    {
        public Uri? Asked { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Asked = request.RequestUri;
            return Task.FromResult(answer());
        }
    }
}
