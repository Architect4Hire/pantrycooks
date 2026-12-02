using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using PantryCooks.BuildingBlocks.Auth;

namespace PantryCooks.Platform.Tests;

/// <summary>
/// The gateway's internal token endpoint (<c>.claude/rules/auth.md</c>, "Gateway-to-service trust"; the owner
/// confirmed the gateway as issuer for RP.0.3): a service with its own credential gets a short-lived service token
/// for another service, on the internal endpoint only.
/// </summary>
public sealed class ServiceTokenIssuanceTests
{
    private static HttpRequestMessage Request(string caller, string secret, ServiceTokenRequest body) =>
        new(HttpMethod.Post, ServiceTokenEndpoint.Path)
        {
            Content = JsonContent.Create(body),
            Headers =
            {
                Authorization = new AuthenticationHeaderValue(
                    "Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{caller}:{secret}"))),
            },
        };

    private static async Task<TokenValidationResult> ValidateAsync(string token, string audienceService) =>
        await new JsonWebTokenHandler().ValidateTokenAsync(token, new TokenValidationParameters
        {
            ValidIssuer = GatewayTokenDefaults.Issuer,
            ValidAudience = GatewayTokenDefaults.AudienceFor(audienceService),
            IssuerSigningKey = new ECDsaSecurityKey(GatewayFactory.SigningKey),
            ValidAlgorithms = [GatewayTokenDefaults.Algorithm],
        });

    private static string UserToken(string audienceService, string accountId)
    {
        var now = DateTime.UtcNow;
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = GatewayTokenDefaults.Issuer,
            Audience = GatewayTokenDefaults.AudienceFor(audienceService),
            Subject = new ClaimsIdentity(
            [
                new Claim(JwtRegisteredClaimNames.Sub, accountId),
                new Claim(GatewayTokenDefaults.TokenUseClaim, GatewayTokenDefaults.UserTokenUse),
            ]),
            NotBefore = now,
            Expires = now.AddMinutes(1),
            SigningCredentials = new SigningCredentials(new ECDsaSecurityKey(GatewayFactory.SigningKey), SecurityAlgorithms.EcdsaSha256),
        });
    }

    private static async Task<string?> CodeOf(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))
            .RootElement.GetProperty("code").GetString();

    [Fact]
    public async Task A_service_with_its_credential_gets_a_service_token_for_another_services_audience()
    {
        await using var gateway = GatewayFactory.Create(internalPort: 0);

        using var response = await gateway.CreateClient().SendAsync(
            Request("recipes", GatewayFactory.RecipesSecret, new ServiceTokenRequest("search", null)),
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        var issued = (await response.Content.ReadFromJsonAsync<ServiceTokenResponse>(TestContext.Current.CancellationToken))!;
        var validated = await ValidateAsync(issued.AccessToken, "search");

        Assert.True(validated.IsValid);
        Assert.Equal("service:recipes", validated.ClaimsIdentity.FindFirst(JwtRegisteredClaimNames.Sub)?.Value);
        Assert.Equal(GatewayTokenDefaults.ServiceTokenUse, validated.ClaimsIdentity.FindFirst(GatewayTokenDefaults.TokenUseClaim)?.Value);
        Assert.Null(validated.ClaimsIdentity.FindFirst(GatewayTokenDefaults.OnBehalfOfAccountClaim));
        var token = (JsonWebToken)validated.SecurityToken;
        Assert.True(token.ValidTo - token.ValidFrom <= GatewayTokenDefaults.MaxLifetime);
    }

    [Fact]
    public async Task A_call_on_a_users_behalf_carries_their_account_as_a_signed_claim()
    {
        await using var gateway = GatewayFactory.Create(internalPort: 0);

        using var response = await gateway.CreateClient().SendAsync(
            Request("recipes", GatewayFactory.RecipesSecret, new ServiceTokenRequest("search", UserToken("recipes", "account-a"))),
            TestContext.Current.CancellationToken);

        var issued = (await response.Content.ReadFromJsonAsync<ServiceTokenResponse>(TestContext.Current.CancellationToken))!;
        var validated = await ValidateAsync(issued.AccessToken, "search");
        Assert.Equal("account-a", validated.ClaimsIdentity.FindFirst(GatewayTokenDefaults.OnBehalfOfAccountClaim)?.Value);
    }

    [Theory]
    [InlineData("recipes", "not-the-secret")]
    [InlineData("search", GatewayFactory.RecipesSecret)]
    [InlineData("stranger", GatewayFactory.RecipesSecret)]
    public async Task A_wrong_or_unknown_credential_is_refused(string caller, string secret)
    {
        await using var gateway = GatewayFactory.Create(internalPort: 0);

        using var response = await gateway.CreateClient().SendAsync(
            Request(caller, secret, new ServiceTokenRequest("search", null)), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("tokens.credentials_invalid", await CodeOf(response));
    }

    [Fact]
    public async Task Only_a_pantrycooks_service_is_an_audience()
    {
        await using var gateway = GatewayFactory.Create(internalPort: 0);

        using var response = await gateway.CreateClient().SendAsync(
            Request("recipes", GatewayFactory.RecipesSecret, new ServiceTokenRequest("partner-api", null)),
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("tokens.audience_unknown", await CodeOf(response));
    }

    [Fact]
    public async Task A_service_cannot_act_for_a_user_with_a_token_minted_for_another_service()
    {
        await using var gateway = GatewayFactory.Create(internalPort: 0);

        // Recipes presents a user token that was minted for Search, not for itself.
        using var response = await gateway.CreateClient().SendAsync(
            Request("recipes", GatewayFactory.RecipesSecret, new ServiceTokenRequest("search", UserToken("search", "account-a"))),
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("tokens.on_behalf_of_invalid", await CodeOf(response));
    }

    [Fact]
    public async Task A_service_gets_no_token_for_a_callee_it_is_not_declared_to_call()
    {
        await using var gateway = GatewayFactory.Create(internalPort: 0);

        using var response = await gateway.CreateClient().SendAsync(
            Request("search", GatewayFactory.SearchSecret, new ServiceTokenRequest("recipes", null)),
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("tokens.audience_not_allowed", await CodeOf(response));
    }

    [Fact]
    public async Task A_user_token_the_gateway_did_not_mint_cannot_be_borrowed()
    {
        await using var gateway = GatewayFactory.Create(internalPort: 0);

        using var forged = await gateway.CreateClient().SendAsync(
            Request("recipes", GatewayFactory.RecipesSecret, new ServiceTokenRequest("search", "not.a.token")),
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, forged.StatusCode);
        Assert.Equal("tokens.on_behalf_of_invalid", await CodeOf(forged));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(null)]
    public async Task On_the_public_endpoint_the_token_route_does_not_exist(int? internalPort)
    {
        await using var gateway = GatewayFactory.Create(internalPort);

        using var response = await gateway.CreateClient().SendAsync(
            Request("recipes", GatewayFactory.RecipesSecret, new ServiceTokenRequest("search", null)),
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("not_found", await CodeOf(response));
    }
}
