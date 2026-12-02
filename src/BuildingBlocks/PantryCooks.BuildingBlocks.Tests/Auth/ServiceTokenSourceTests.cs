using System.Net;
using System.Net.Http.Json;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.BuildingBlocks.Time;

namespace PantryCooks.BuildingBlocks.Tests.Auth;

/// <summary>
/// A service asks the gateway for a token with its own credential, once per audience while it lasts, and on a
/// user's behalf only inside that user's request.
/// </summary>
public sealed class ServiceTokenSourceTests
{
    private sealed class FakeGateway(TestClock clock) : HttpMessageHandler
    {
        public List<(string? Authorization, ServiceTokenRequest Body, Uri Uri)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = (await request.Content!.ReadFromJsonAsync<ServiceTokenRequest>(cancellationToken))!;
            Requests.Add((request.Headers.Authorization?.ToString(), body, request.RequestUri!));

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new ServiceTokenResponse(
                    $"token-{Requests.Count}", clock.UtcNow + GatewayTokenDefaults.DefaultLifetime)),
            };
        }
    }

    private static (ServiceProvider Provider, FakeGateway Gateway, TestClock Clock) Create()
    {
        var clock = new TestClock();
        var gateway = new FakeGateway(clock);
        var builder = Host.CreateApplicationBuilder();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ServiceIdentity:Secret"] = "a-secret-of-sufficient-length",
        });
        builder.Services.AddSingleton<IClock>(clock);
        builder.AddServiceIdentity("Widgets");
        builder.Services.AddHttpClient("pantrycooks-service-tokens").ConfigurePrimaryHttpMessageHandler(() => gateway);

        return (builder.Services.BuildServiceProvider(), gateway, clock);
    }

    [Fact]
    public async Task A_token_is_requested_with_the_services_credential_and_reused_while_it_lasts()
    {
        var (provider, gateway, clock) = Create();
        await using var _ = provider;
        var source = provider.GetRequiredService<IServiceTokenSource>();

        var first = await source.GetAsync("gadgets", null, CancellationToken.None);
        var again = await source.GetAsync("gadgets", null, CancellationToken.None);

        Assert.Equal(first, again);
        var request = Assert.Single(gateway.Requests);
        Assert.Equal("Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("widgets:a-secret-of-sufficient-length")), request.Authorization);
        Assert.Equal("gadgets", request.Body.Audience);
        Assert.Null(request.Body.OnBehalfOf);
        Assert.Equal(ServiceTokenEndpoint.Path, request.Uri.AbsolutePath);

        // Close to expiry it is replaced rather than presented as it lapses.
        clock.Advance(GatewayTokenDefaults.DefaultLifetime - TimeSpan.FromSeconds(10));
        Assert.NotEqual(first, await source.GetAsync("gadgets", null, CancellationToken.None));
        Assert.Equal(2, gateway.Requests.Count);
    }

    [Fact]
    public async Task Each_audience_and_each_user_gets_its_own_token()
    {
        var (provider, gateway, _) = Create();
        await using var __ = provider;
        var source = provider.GetRequiredService<IServiceTokenSource>();

        await source.GetAsync("gadgets", null, CancellationToken.None);
        await source.GetAsync("sprockets", null, CancellationToken.None);
        await source.GetAsync("gadgets", "user-token-a", CancellationToken.None);
        await source.GetAsync("gadgets", "user-token-b", CancellationToken.None);
        await source.GetAsync("gadgets", "user-token-a", CancellationToken.None);

        Assert.Equal(4, gateway.Requests.Count);
        Assert.Equal("user-token-b", gateway.Requests[3].Body.OnBehalfOf);
    }

    [Fact]
    public async Task An_internal_client_sends_the_callers_user_token_on_its_behalf_only_inside_a_user_request()
    {
        var (provider, gateway, _) = Create();
        await using var _ = provider;
        var accessor = provider.GetRequiredService<IHttpContextAccessor>();
        var handler = new ServiceTokenHandler("gadgets", provider.GetRequiredService<IServiceTokenSource>(), accessor)
        {
            InnerHandler = new StubHandler(),
        };
        using var invoker = new HttpMessageInvoker(handler);

        // No request: the service acts as itself.
        await invoker.SendAsync(new HttpRequestMessage(HttpMethod.Get, "http://gadgets/internal/v1/x"), CancellationToken.None);
        Assert.Null(gateway.Requests[^1].Body.OnBehalfOf);

        // Inside a user's request: their token travels, for the gateway to turn into a signed claim.
        var context = new DefaultHttpContext();
        context.Request.Headers.Authorization = "Bearer the-users-token";
        context.User = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity(
            [new System.Security.Claims.Claim(GatewayTokenDefaults.TokenUseClaim, GatewayTokenDefaults.UserTokenUse)], "test"));
        accessor.HttpContext = context;

        await invoker.SendAsync(new HttpRequestMessage(HttpMethod.Get, "http://gadgets/internal/v1/x"), CancellationToken.None);
        Assert.Equal("the-users-token", gateway.Requests[^1].Body.OnBehalfOf);
    }

    private sealed class StubHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Equal("Bearer", request.Headers.Authorization?.Scheme);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }
}
