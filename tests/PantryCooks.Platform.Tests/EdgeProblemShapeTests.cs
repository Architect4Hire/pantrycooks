extern alias Gateway;

using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.ServiceDefaults;

namespace PantryCooks.Platform.Tests;

/// <summary>
/// What the gateway answers when it cannot reach the host a route points at
/// (<c>.claude/rules/api-contract.md</c>, "Shapes").
/// </summary>
/// <remarks>
/// <para>
/// This exists because of what the edge did without it: YARP sets a status on a proxy failure and writes no
/// body, so a public page whose SSR host was down came back as a bare 504 — no content type, no error code, no
/// retry advice. A browser could not tell "wait and try again" from "stop asking", and nothing in the response
/// said which request it was.
/// </para>
/// <para>
/// No destination resolves in this host: the route table's addresses are service-discovery names the AppHost
/// supplies, and nothing supplies them here. That is the same failure as a host that is down, which is what
/// makes it testable without one.
/// </para>
/// </remarks>
public sealed class EdgeProblemShapeTests : IDisposable
{
    private readonly WebApplicationFactory<Gateway::Program> factory = GatewayFactory.Create();

    public void Dispose() => factory.Dispose();

    [Theory]
    [InlineData("/")]
    [InlineData("/app/")]
    public async Task An_unreachable_host_is_a_problem_document_that_says_to_retry(string path)
    {
        var response = await factory.CreateClient().GetAsync(path, TestContext.Current.CancellationToken);

        Assert.True(
            response.StatusCode is HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable
                or HttpStatusCode.GatewayTimeout,
            $"Answered {(int)response.StatusCode}.");
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        var problem = JsonDocument.Parse(
            await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).RootElement;

        Assert.Equal(
            EdgeHardening.CodeForStatus((int)response.StatusCode),
            problem.GetProperty("code").GetString());

        // A dependency that is temporarily unavailable: wait, then send the same request again.
        Assert.Equal(ProblemRetry.Later, problem.GetProperty(ProblemRetry.Extension).GetString());
        Assert.False(problem.TryGetProperty("exception", out _));
    }

    [Fact]
    public async Task Every_response_carries_the_correlation_identifier_it_was_given()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/");
        request.Headers.Add(CorrelationIdHeader, "abc-123");

        var response = await factory.CreateClient().SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal("abc-123", response.Headers.GetValues(CorrelationIdHeader).Single());
    }

    [Fact]
    public async Task A_correlation_identifier_a_caller_invents_is_not_echoed_unless_it_is_one()
    {
        // Whatever ends up in a log line is an identifier, not a sentence a caller wrote.
        using var request = new HttpRequestMessage(HttpMethod.Get, "/");
        request.Headers.TryAddWithoutValidation(CorrelationIdHeader, "not an id: \"quoted\" <tagged>");

        var response = await factory.CreateClient().SendAsync(request, TestContext.Current.CancellationToken);

        var echoed = response.Headers.GetValues(CorrelationIdHeader).Single();
        Assert.DoesNotContain(' ', echoed);
        Assert.Matches("^[A-Za-z0-9_-]+$", echoed);
    }

    [Theory]
    // A path no service will ever own, rather than one a later prompt routes: this is about what the edge answers
    // for an unknown path, and naming a real future route made the test fail the moment that service arrived.
    [InlineData("/api/v1/nothing-owns-this")]
    [InlineData("/internal/v1/anything")]
    public async Task A_path_no_service_owns_is_a_problem_document_that_says_not_to_retry(string path)
    {
        var response = await factory.CreateClient().GetAsync(path, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        var problem = JsonDocument.Parse(
            await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).RootElement;

        Assert.Equal("not_found", problem.GetProperty("code").GetString());
        Assert.Equal(ProblemRetry.None, problem.GetProperty(ProblemRetry.Extension).GetString());
    }

    [Fact]
    public async Task The_probes_answer_without_a_problem()
    {
        var alive = await factory.CreateClient().GetAsync("/alive", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, alive.StatusCode);
    }

    private const string CorrelationIdHeader = "X-Correlation-Id";
}
