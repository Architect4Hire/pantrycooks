extern alias Gateway;

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Gateway::PantryCooks.Gateway.Sessions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using PantryCooks.BuildingBlocks.Auth;

namespace PantryCooks.Platform.Tests;

/// <summary>
/// How a service learns whether it may record a funnel event under the account (RP.0.11, PC-73): Identity reports
/// the answer with the session, the gateway keeps it in its own ticket and stamps it on the user token it mints for
/// each service, and a consent write has the session read again before its response is written, so a withdrawal is
/// honoured on the very next request instead of up to five minutes later.
/// </summary>
public sealed class AnalyticsConsentTests
{
    private const string Email = "sam@example.com";
    private const string Password = "correct horse battery";
    private const string ConsentPath = "/api/v1/me/consent";
    private const string PreferencesPath = "/api/v1/me/preferences";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static HttpClient Browser(WebApplicationFactory<Gateway::Program> gateway) =>
        gateway.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

    private static async Task<string> AntiforgeryTokenAsync(HttpClient browser) =>
        (await browser.GetFromJsonAsync<AntiforgeryResponse>("/bff/antiforgery", Json, Cancel))!.RequestToken;

    private static async Task SignInAsync(HttpClient browser)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/bff/sign-in")
        {
            Content = JsonContent.Create(new SignInRequest(Email, Password)),
        };
        request.Headers.Add(SessionOptions.AntiforgeryHeaderName, await AntiforgeryTokenAsync(browser));
        using var response = await browser.SendAsync(request, Cancel);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static async Task<HttpResponseMessage> PutAsync(HttpClient browser, string path)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, path) { Content = JsonContent.Create(new { }) };
        request.Headers.Add(SessionOptions.AntiforgeryHeaderName, await AntiforgeryTokenAsync(browser));
        return await browser.SendAsync(request, Cancel);
    }

    /// <summary>Whether the token the gateway attached to the forwarded request says the account consented.</summary>
    private static async Task<bool> ConsentOnForwardedTokenAsync(StubDestination destination)
    {
        var authorization = destination.Last.Authorization;
        Assert.StartsWith("Bearer ", authorization, StringComparison.Ordinal);

        var validated = await new JsonWebTokenHandler().ValidateTokenAsync(authorization!["Bearer ".Length..], new TokenValidationParameters
        {
            ValidIssuer = GatewayTokenDefaults.Issuer,
            ValidAudience = GatewayTokenDefaults.AudienceFor("identity"),
            IssuerSigningKey = new ECDsaSecurityKey(GatewayFactory.SigningKey),
            ValidAlgorithms = [GatewayTokenDefaults.Algorithm],
        });

        Assert.True(validated.IsValid);
        return validated.ClaimsIdentity.HasClaim(GatewayTokenDefaults.AnalyticsConsentClaim, GatewayTokenDefaults.Granted);
    }

    [Fact]
    public async Task An_account_that_consented_has_it_stamped_on_the_token_of_every_service_it_reaches()
    {
        var identity = new StubIdentity();
        identity.Add(Email, Password, "Sam");
        identity.SetAnalyticsConsent(Email, true);
        var destination = new StubDestination();
        await using var gateway = GatewayFactory.Create(identity: identity, destination: destination);
        using var browser = Browser(gateway);

        await SignInAsync(browser);
        using var read = await browser.GetAsync(PreferencesPath, Cancel);

        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        Assert.True(await ConsentOnForwardedTokenAsync(destination));
    }

    /// <summary>
    /// Unset and denied are the same thing here: the token says nothing, and a service recording an event records
    /// an anonymous count.
    /// </summary>
    [Fact]
    public async Task An_account_that_did_not_consent_has_nothing_stamped_on_its_token()
    {
        var identity = new StubIdentity();
        identity.Add(Email, Password, "Sam");
        var destination = new StubDestination();
        await using var gateway = GatewayFactory.Create(identity: identity, destination: destination);
        using var browser = Browser(gateway);

        await SignInAsync(browser);
        using var read = await browser.GetAsync(PreferencesPath, Cancel);

        Assert.False(await ConsentOnForwardedTokenAsync(destination));
    }

    [Fact]
    public async Task A_visitor_who_is_not_signed_in_reaches_a_service_with_no_token_at_all()
    {
        var destination = new StubDestination();
        await using var gateway = GatewayFactory.Create(destination: destination);
        using var browser = Browser(gateway);

        using var read = await browser.GetAsync("/api/v1/account/consent-policy", Cancel);

        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        Assert.Null(destination.Last.Authorization);
    }

    /// <summary>
    /// The window a five-minute session check would leave open: a withdrawal is honoured on the next request, not
    /// up to five minutes later.
    /// </summary>
    [Fact]
    public async Task Withdrawing_consent_stops_the_claim_on_the_very_next_request()
    {
        var identity = new StubIdentity();
        identity.Add(Email, Password, "Sam");
        identity.SetAnalyticsConsent(Email, true);
        var destination = new StubDestination();
        await using var gateway = GatewayFactory.Create(identity: identity, destination: destination);
        using var browser = Browser(gateway);

        await SignInAsync(browser);
        using var before = await browser.GetAsync(PreferencesPath, Cancel);
        Assert.True(await ConsentOnForwardedTokenAsync(destination));

        // The person says no on the privacy page: Identity records it, and answers the write.
        identity.SetAnalyticsConsent(Email, false);
        using var withdrawn = await PutAsync(browser, ConsentPath);
        Assert.Equal(HttpStatusCode.OK, withdrawn.StatusCode);

        using var after = await browser.GetAsync(PreferencesPath, Cancel);
        Assert.False(await ConsentOnForwardedTokenAsync(destination));
    }

    [Fact]
    public async Task Granting_consent_reaches_the_claim_on_the_very_next_request()
    {
        var identity = new StubIdentity();
        identity.Add(Email, Password, "Sam");
        var destination = new StubDestination();
        await using var gateway = GatewayFactory.Create(identity: identity, destination: destination);
        using var browser = Browser(gateway);

        await SignInAsync(browser);
        identity.SetAnalyticsConsent(Email, true);
        using var granted = await PutAsync(browser, ConsentPath);
        Assert.Equal(HttpStatusCode.OK, granted.StatusCode);

        using var after = await browser.GetAsync(PreferencesPath, Cancel);
        Assert.True(await ConsentOnForwardedTokenAsync(destination));
    }

    /// <summary>A write Identity refused changes nothing, so the session is left as it was.</summary>
    [Fact]
    public async Task A_refused_consent_write_leaves_the_session_alone()
    {
        var identity = new StubIdentity();
        identity.Add(Email, Password, "Sam");
        identity.SetAnalyticsConsent(Email, true);
        var destination = new StubDestination();
        await using var gateway = GatewayFactory.Create(identity: identity, destination: destination);
        using var browser = Browser(gateway);

        await SignInAsync(browser);

        // Identity refuses the decision — it named older wording — and nothing was recorded.
        identity.SetAnalyticsConsent(Email, false);
        destination.Answer = HttpStatusCode.Conflict;
        using var refused = await PutAsync(browser, ConsentPath);
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);

        destination.Answer = HttpStatusCode.OK;
        using var after = await browser.GetAsync(PreferencesPath, Cancel);
        Assert.True(await ConsentOnForwardedTokenAsync(destination));
    }

    /// <summary>
    /// Only a route that asks for it is refreshed: every other write goes through untouched, so no ordinary request
    /// pays for an extra call to Identity.
    /// </summary>
    [Fact]
    public async Task A_route_that_does_not_ask_for_a_refresh_does_not_get_one()
    {
        var identity = new StubIdentity();
        identity.Add(Email, Password, "Sam");
        var destination = new StubDestination();
        await using var gateway = GatewayFactory.Create(identity: identity, destination: destination);
        using var browser = Browser(gateway);

        await SignInAsync(browser);
        identity.SetAnalyticsConsent(Email, true);
        identity.Calls.Clear();

        using var saved = await PutAsync(browser, PreferencesPath);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);

        Assert.Empty(identity.Calls);
        using var after = await browser.GetAsync(PreferencesPath, Cancel);
        Assert.False(await ConsentOnForwardedTokenAsync(destination));
    }

    /// <summary>
    /// Identity being unreachable at that moment loses the refresh, not the session: the ordinary session check
    /// picks the change up within its interval.
    /// </summary>
    [Fact]
    public async Task Identity_being_down_during_the_refresh_leaves_the_session_signed_in()
    {
        var identity = new StubIdentity();
        identity.Add(Email, Password, "Sam");
        var destination = new StubDestination();
        await using var gateway = GatewayFactory.Create(identity: identity, destination: destination);
        using var browser = Browser(gateway);

        await SignInAsync(browser);
        identity.Down = true;
        using var written = await PutAsync(browser, ConsentPath);
        Assert.Equal(HttpStatusCode.OK, written.StatusCode);

        identity.Down = false;
        Assert.True((await browser.GetFromJsonAsync<SessionResponse>("/bff/session", Json, Cancel))!.Authenticated);
    }
}
