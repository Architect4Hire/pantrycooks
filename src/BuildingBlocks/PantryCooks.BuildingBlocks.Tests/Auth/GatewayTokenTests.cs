using System.Net;
using System.Net.Http.Headers;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.BuildingBlocks.Time;

namespace PantryCooks.BuildingBlocks.Tests.Auth;

/// <summary>
/// A service accepts only the gateway's token for its own audience, of the kind its route takes
/// (<c>.claude/rules/auth.md</c>, "Gateway-to-service trust").
/// </summary>
public sealed class GatewayTokenTests : IAsyncLifetime
{
    private const string Service = "widgets";

    private readonly TestGatewayTokens tokens = new();
    private readonly TestClock clock = new();
    private WebApplication app = null!;
    private HttpClient client = null!;

    public async ValueTask InitializeAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration["GatewayToken:PublicKeyPem"] = tokens.PublicKeyPem;
        builder.Services.AddSingleton<IClock>(clock);
        builder.AddGatewayTokenAuthentication(Service);

        app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();

        var policy = GatewayTokenAuthentication.GatewayTokenPolicy;
        app.MapGet("/api/v1/widgets/mine", (ICurrentCaller caller) => caller.AccountId ?? "-").RequireAuthorization(policy);
        app.MapGet("/api/v1/widgets/public", () => "public").AllowAnonymous();
        app.MapGet("/internal/v1/widgets", (ICurrentCaller caller) => $"{caller.ServiceName}|{caller.AccountId ?? "-"}")
            .RequireAuthorization(policy);
        app.MapGet("/api/v1/internal/sessions", () => "session").RequireAuthorization(policy);

        await app.StartAsync(TestContext.Current.CancellationToken);
        client = app.GetTestClient();
    }

    public async ValueTask DisposeAsync()
    {
        client.Dispose();
        await app.DisposeAsync();
        tokens.Dispose();
    }

    private async Task<(HttpStatusCode Status, string Body)> GetAsync(string path, string? token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        return (response.StatusCode, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_user_token_for_this_service_reaches_a_product_route_as_its_account()
    {
        var (status, body) = await GetAsync("/api/v1/widgets/mine", tokens.User(Service, "account-a", clock.UtcNow));

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("account-a", body);
    }

    [Fact]
    public async Task No_token_is_a_401_and_a_public_read_needs_none()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await GetAsync("/api/v1/widgets/mine", null)).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await GetAsync("/internal/v1/widgets", null)).Status);
        Assert.Equal(HttpStatusCode.OK, (await GetAsync("/api/v1/widgets/public", null)).Status);
    }

    [Fact]
    public async Task A_token_for_another_services_audience_is_refused()
    {
        var (status, _) = await GetAsync("/api/v1/widgets/mine", tokens.User("gadgets", "account-a", clock.UtcNow));

        Assert.Equal(HttpStatusCode.Unauthorized, status);
    }

    [Fact]
    public async Task A_token_signed_by_another_key_or_another_issuer_is_refused()
    {
        using var stranger = new TestGatewayTokens();

        Assert.Equal(HttpStatusCode.Unauthorized,
            (await GetAsync("/api/v1/widgets/mine", stranger.User(Service, "account-a", clock.UtcNow))).Status);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await GetAsync("/api/v1/widgets/mine", tokens.User(Service, "account-a", clock.UtcNow, issuer: "someone-else"))).Status);
    }

    [Fact]
    public async Task An_expired_token_and_one_claiming_more_than_two_minutes_are_refused()
    {
        var expired = tokens.User(Service, "account-a", clock.UtcNow - TimeSpan.FromMinutes(5));
        var tooLong = tokens.User(Service, "account-a", clock.UtcNow, lifetime: TimeSpan.FromMinutes(10));

        Assert.Equal(HttpStatusCode.Unauthorized, (await GetAsync("/api/v1/widgets/mine", expired)).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await GetAsync("/api/v1/widgets/mine", tooLong)).Status);
    }

    [Fact]
    public async Task A_product_route_refuses_a_service_token_and_an_internal_route_a_user_token()
    {
        Assert.Equal(HttpStatusCode.Forbidden,
            (await GetAsync("/api/v1/widgets/mine", tokens.Service(Service, "gadgets", clock.UtcNow))).Status);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await GetAsync("/internal/v1/widgets", tokens.User(Service, "account-a", clock.UtcNow))).Status);
    }

    [Fact]
    public async Task An_internal_route_knows_the_calling_service_and_the_account_it_acts_for()
    {
        var alone = await GetAsync("/internal/v1/widgets", tokens.Service(Service, "gadgets", clock.UtcNow));
        var onBehalf = await GetAsync("/internal/v1/widgets", tokens.Service(Service, "gadgets", clock.UtcNow, "account-b"));

        Assert.Equal("gadgets|-", alone.Body);
        Assert.Equal("gadgets|account-b", onBehalf.Body);
    }

    [Fact]
    public void An_anonymous_or_unprotected_internal_route_is_found_before_the_service_starts()
    {
        var builder = WebApplication.CreateBuilder();
        var probe = builder.Build();
        probe.MapGet("/internal/v1/open", () => "no").AllowAnonymous();
        probe.MapGet("/internal/v1/forgotten", () => "no");
        probe.MapGet("/api/v1/internal/sessions", () => "no");
        probe.MapGet("/internal/v1/guarded", () => "yes").RequireAuthorization(GatewayTokenAuthentication.GatewayTokenPolicy);
        probe.MapGet("/api/v1/open", () => "fine").AllowAnonymous();

        var offenders = InternalRouteGuard.UnprotectedInternalRoutes(
            ((IEndpointRouteBuilder)probe).DataSources.Single()).Order(StringComparer.Ordinal).ToList();

        Assert.Equal(["/api/v1/internal/sessions", "/internal/v1/forgotten", "/internal/v1/open"], offenders);
    }

    [Fact]
    public async Task An_internal_session_route_refuses_a_user_token()
    {
        Assert.Equal(HttpStatusCode.Forbidden,
            (await GetAsync("/api/v1/internal/sessions", tokens.User(Service, "account-a", clock.UtcNow))).Status);
        Assert.Equal(HttpStatusCode.OK,
            (await GetAsync("/api/v1/internal/sessions", tokens.Service(Service, "gateway", clock.UtcNow))).Status);
    }

    [Fact]
    public void A_private_key_is_never_accepted_as_the_public_key()
    {
        Assert.False(EcdsaKeys.TryImportPublicKey(tokens.PrivateKeyPem, out _));
        Assert.True(EcdsaKeys.TryImportPublicKey(tokens.PublicKeyPem, out _));
        Assert.False(EcdsaKeys.TryImportPrivateKey(tokens.PublicKeyPem, out _));
    }
}
