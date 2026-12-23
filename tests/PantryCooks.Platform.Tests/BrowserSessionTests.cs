extern alias Gateway;

using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Gateway::PantryCooks.Gateway.Sessions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Problems;
using Yarp.ReverseProxy.Forwarder;

namespace PantryCooks.Platform.Tests;

/// <summary>
/// The browser session the gateway owns (RP.0.5, <c>.claude/rules/auth.md</c>, "Browser session" and
/// "Gateway-to-service trust"): signing in against Identity, the cookie it sets, antiforgery, signing out, a session
/// ended when its account's stamp changes, and the user token an API request is given in place of the cookie.
/// </summary>
public sealed class BrowserSessionTests
{
    private const string Email = "sam@example.com";
    private const string Password = "correct horse battery";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static HttpClient Browser(WebApplicationFactory<Gateway::Program> gateway) =>
        gateway.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

    private static async Task<string> AntiforgeryTokenAsync(HttpClient browser) =>
        (await browser.GetFromJsonAsync<AntiforgeryResponse>("/bff/antiforgery", Json, Cancel))!.RequestToken;

    private static async Task<HttpResponseMessage> SignInAsync(HttpClient browser, string email = Email, string password = Password)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/bff/sign-in")
        {
            Content = JsonContent.Create(new SignInRequest(email, password)),
        };
        request.Headers.Add(SessionOptions.AntiforgeryHeaderName, await AntiforgeryTokenAsync(browser));
        return await browser.SendAsync(request, Cancel);
    }

    private static async Task<SessionResponse> SessionAsync(HttpClient browser) =>
        (await browser.GetFromJsonAsync<SessionResponse>("/bff/session", Json, Cancel))!;

    [Fact]
    public async Task A_visitor_without_a_session_is_told_so_and_the_answer_is_never_cached()
    {
        await using var gateway = GatewayFactory.Create();
        using var browser = Browser(gateway);

        using var response = await browser.GetAsync("/bff/session", Cancel);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.False((await response.Content.ReadFromJsonAsync<SessionResponse>(Json, Cancel))!.Authenticated);
    }

    [Fact]
    public async Task Signing_in_sets_an_http_only_secure_strict_session_cookie_and_hands_the_browser_no_token()
    {
        var identity = new StubIdentity();
        identity.Add(Email, Password, "Sam");
        await using var gateway = GatewayFactory.Create(identity: identity);
        using var browser = Browser(gateway);

        using var signedIn = await SignInAsync(browser);

        Assert.Equal(HttpStatusCode.OK, signedIn.StatusCode);
        var cookie = Assert.Single(signedIn.Headers.GetValues("Set-Cookie"),
            header => header.StartsWith(SessionOptions.CookieName + "=", StringComparison.Ordinal));
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("path=/", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("domain=", cookie, StringComparison.OrdinalIgnoreCase);

        var body = await signedIn.Content.ReadAsStringAsync(Cancel);
        var response = JsonSerializer.Deserialize<SignInResponse>(body, Json)!;
        Assert.Equal("Sam", response.DisplayName);
        Assert.False(string.IsNullOrEmpty(response.RequestToken));
        Assert.DoesNotContain("eyJ", body, StringComparison.Ordinal); // no JWT of any kind
        Assert.DoesNotContain("stamp", body, StringComparison.OrdinalIgnoreCase);

        Assert.Equal(new SessionResponse(true, "Sam"), await SessionAsync(browser));
    }

    [Fact]
    public async Task The_gateway_asks_identity_with_its_own_service_token_for_identitys_audience()
    {
        var identity = new StubIdentity();
        identity.Add(Email, Password, "Sam");
        await using var gateway = GatewayFactory.Create(identity: identity);
        using var browser = Browser(gateway);

        await SignInAsync(browser);

        var (path, authorization) = Assert.Single(identity.Calls);
        Assert.Equal(PantryCooks.Identity.Contracts.IdentitySessionRoutes.VerifyCredentials, path);
        var token = await ValidateAsync(authorization!["Bearer ".Length..], "identity");
        Assert.Equal(GatewayTokenDefaults.ServiceTokenUse, token.Claims[GatewayTokenDefaults.TokenUseClaim]);
        Assert.Equal("service:gateway", token.Claims[JwtRegisteredClaimNames.Sub]);
        Assert.False(token.Claims.ContainsKey(GatewayTokenDefaults.OnBehalfOfAccountClaim));
    }

    [Fact]
    public async Task A_wrong_password_is_identitys_refusal_and_sets_no_session()
    {
        var identity = new StubIdentity();
        identity.Add(Email, Password, "Sam");
        await using var gateway = GatewayFactory.Create(identity: identity);
        using var browser = Browser(gateway);

        using var refused = await SignInAsync(browser, password: "not the password at all");

        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Equal("application/problem+json", refused.Content.Headers.ContentType?.MediaType);
        var problem = await refused.Content.ReadFromJsonAsync<JsonElement>(Json, Cancel);
        Assert.Equal("account.signin.failed", problem.GetProperty("code").GetString());
        Assert.Equal(ProblemRetry.None, problem.GetProperty(ProblemRetry.Extension).GetString());
        Assert.DoesNotContain(refused.Headers.TryGetValues("Set-Cookie", out var cookies) ? cookies : [],
            header => header.StartsWith(SessionOptions.CookieName + "=", StringComparison.Ordinal));
        Assert.False((await SessionAsync(browser)).Authenticated);
    }

    [Fact]
    public async Task Identity_being_down_is_a_problem_that_says_to_try_later()
    {
        var identity = new StubIdentity { Down = true };
        await using var gateway = GatewayFactory.Create(identity: identity);
        using var browser = Browser(gateway);

        using var refused = await SignInAsync(browser);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, refused.StatusCode);
        var problem = await refused.Content.ReadFromJsonAsync<JsonElement>(Json, Cancel);
        Assert.Equal(SessionEndpoints.SignInUnavailableCode, problem.GetProperty("code").GetString());
        Assert.Equal(ProblemRetry.Later, problem.GetProperty(ProblemRetry.Extension).GetString());
    }

    [Theory]
    [InlineData("/bff/sign-in")]
    [InlineData("/bff/sign-out")]
    [InlineData("/api/v1/account/registrations")]
    public async Task An_unsafe_request_without_the_antiforgery_token_is_refused_before_it_goes_anywhere(string path)
    {
        var identity = new StubIdentity();
        identity.Add(Email, Password, "Sam");
        await using var gateway = GatewayFactory.Create(identity: identity);
        using var browser = Browser(gateway);

        using var refused = await browser.PostAsJsonAsync(path, new { email = Email, password = Password }, Cancel);

        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        var problem = await refused.Content.ReadFromJsonAsync<JsonElement>(Json, Cancel);
        Assert.Equal(BrowserSession.AntiforgeryInvalidCode, problem.GetProperty("code").GetString());
        Assert.Equal(ProblemRetry.Reread, problem.GetProperty(ProblemRetry.Extension).GetString());
        Assert.Empty(identity.Calls);
    }

    [Fact]
    public async Task Signing_out_ends_the_session_on_the_server_so_the_old_cookie_is_worth_nothing()
    {
        var identity = new StubIdentity();
        identity.Add(Email, Password, "Sam");
        await using var gateway = GatewayFactory.Create(identity: identity);
        using var browser = Browser(gateway);

        using var signedIn = await SignInAsync(browser);
        var requestToken = (await signedIn.Content.ReadFromJsonAsync<SignInResponse>(Json, Cancel))!.RequestToken;
        var sessionCookie = signedIn.Headers.GetValues("Set-Cookie").Single(header => header.StartsWith(SessionOptions.CookieName + "=", StringComparison.Ordinal));
        var replayed = sessionCookie[..sessionCookie.IndexOf(';', StringComparison.Ordinal)];

        using var signOut = new HttpRequestMessage(HttpMethod.Post, "/bff/sign-out");
        signOut.Headers.Add(SessionOptions.AntiforgeryHeaderName, requestToken);
        using var signedOut = await browser.SendAsync(signOut, Cancel);
        Assert.Equal(HttpStatusCode.NoContent, signedOut.StatusCode);
        Assert.False((await SessionAsync(browser)).Authenticated);

        // The cookie the browser held before, presented again: its ticket is gone.
        using var stranger = gateway.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = false });
        using var replay = new HttpRequestMessage(HttpMethod.Get, "/bff/session");
        replay.Headers.Add("Cookie", replayed);
        using var answer = await stranger.SendAsync(replay, Cancel);
        Assert.False((await answer.Content.ReadFromJsonAsync<SessionResponse>(Json, Cancel))!.Authenticated);
    }

    [Fact]
    public async Task A_password_changed_elsewhere_ends_the_session_at_its_next_check()
    {
        var identity = new StubIdentity();
        identity.Add(Email, Password, "Sam");
        await using var gateway = GatewayFactory.Create(identity: identity, settings: new Dictionary<string, string>
        {
            // Checked on every request, so the test does not wait out the five minutes.
            ["Session:RevalidationInterval"] = "00:00:00",
        });
        using var browser = Browser(gateway);

        await SignInAsync(browser);
        Assert.True((await SessionAsync(browser)).Authenticated);

        identity.RotateStamp(Email);

        Assert.False((await SessionAsync(browser)).Authenticated);
        Assert.Contains(identity.Calls, call => call.Path == PantryCooks.Identity.Contracts.IdentitySessionRoutes.ValidateSession);
    }

    [Fact]
    public async Task A_session_identity_cannot_check_is_kept_only_until_the_staleness_bound()
    {
        var identity = new StubIdentity();
        identity.Add(Email, Password, "Sam");
        var clock = new SettableClock();
        await using var gateway = GatewayFactory.Create(identity: identity, clock: clock, settings: new Dictionary<string, string>
        {
            ["Session:RevalidationInterval"] = "00:00:00",
            ["Session:MaxValidationStaleness"] = "00:15:00",
        });
        using var browser = Browser(gateway);
        await SignInAsync(browser);

        identity.Down = true;
        clock.Advance(TimeSpan.FromMinutes(10));
        Assert.True((await SessionAsync(browser)).Authenticated);

        clock.Advance(TimeSpan.FromMinutes(6));
        Assert.False((await SessionAsync(browser)).Authenticated);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.NotFound)]
    public async Task Identity_refusing_the_check_ends_the_session_at_once(HttpStatusCode refusal)
    {
        var identity = new StubIdentity();
        identity.Add(Email, Password, "Sam");
        await using var gateway = GatewayFactory.Create(identity: identity, settings: new Dictionary<string, string>
        {
            ["Session:RevalidationInterval"] = "00:00:00",
        });
        using var browser = Browser(gateway);
        await SignInAsync(browser);

        identity.RefuseChecksWith = refusal;

        Assert.False((await SessionAsync(browser)).Authenticated);
    }

    [Fact]
    public async Task Signing_in_again_starts_a_new_session_and_the_old_one_is_worth_nothing()
    {
        var identity = new StubIdentity();
        identity.Add(Email, Password, "Sam");
        await using var gateway = GatewayFactory.Create(identity: identity);
        using var browser = Browser(gateway);

        static string SessionCookie(HttpResponseMessage response)
        {
            var header = response.Headers.GetValues("Set-Cookie").Last(value => value.StartsWith(SessionOptions.CookieName + "=", StringComparison.Ordinal));
            return header[..header.IndexOf(';', StringComparison.Ordinal)];
        }

        using var first = await SignInAsync(browser);
        using var second = await SignInAsync(browser);
        var before = SessionCookie(first);
        Assert.NotEqual(before, SessionCookie(second));

        using var stranger = gateway.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = false });
        using var replay = new HttpRequestMessage(HttpMethod.Get, "/bff/session");
        replay.Headers.Add("Cookie", before);
        using var answer = await stranger.SendAsync(replay, Cancel);
        Assert.False((await answer.Content.ReadFromJsonAsync<SessionResponse>(Json, Cancel))!.Authenticated);
        Assert.True((await SessionAsync(browser)).Authenticated);
    }

    [Fact]
    public async Task Sign_in_attempts_are_limited_per_address()
    {
        var identity = new StubIdentity();
        await using var gateway = GatewayFactory.Create(identity: identity, settings: new Dictionary<string, string>
        {
            ["Edge:SignInPermitsPerMinute"] = "2",
        });
        using var browser = Browser(gateway);

        Assert.Equal(HttpStatusCode.BadRequest, (await SignInAsync(browser, password: "guess one")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SignInAsync(browser, password: "guess two")).StatusCode);
        using var limited = await SignInAsync(browser, password: "guess three");

        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.Equal(2, identity.Calls.Count);
    }

    [Fact]
    public async Task An_api_request_reaches_its_service_with_a_user_token_for_that_service_and_never_the_cookie()
    {
        var identity = new StubIdentity();
        var account = identity.Add(Email, Password, "Sam", "Moderator");
        var forwarded = new RecordingForwarder();
        await using var gateway = GatewayFactory.Create(identity: identity).WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton<IForwarderHttpClientFactory>(forwarded)));
        using var browser = Browser(gateway);
        await SignInAsync(browser);

        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/account");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "forged-by-the-browser");
        using var response = await browser.SendAsync(request, Cancel);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var sent = Assert.Single(forwarded.Requests);
        Assert.Equal("/api/v1/account", sent.Path);
        Assert.Null(sent.Cookie);
        var token = await ValidateAsync(sent.Bearer!, "identity");
        Assert.Equal(GatewayTokenDefaults.UserTokenUse, token.Claims[GatewayTokenDefaults.TokenUseClaim]);
        Assert.Equal(account.AccountId.ToString(), token.Claims[JwtRegisteredClaimNames.Sub]);
        Assert.Equal("Moderator", token.Claims[GatewayTokenDefaults.RoleClaim]);
    }

    [Fact]
    public async Task An_anonymous_api_request_reaches_its_service_with_no_token_at_all()
    {
        var forwarded = new RecordingForwarder();
        await using var gateway = GatewayFactory.Create().WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton<IForwarderHttpClientFactory>(forwarded)));
        using var browser = Browser(gateway);

        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/account");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "forged-by-the-browser");
        await browser.SendAsync(request, Cancel);

        Assert.Null(Assert.Single(forwarded.Requests).Bearer);
    }

    [Fact]
    public async Task A_hub_connection_reaches_its_service_with_a_user_token_and_never_the_cookie()
    {
        // A household's live lists (SL-06, RP.5.7). The upgrade is one request like any other: the session is read on
        // `/hubs`, so the route's transform has somebody to mint a token for, and the browser's own cookie and any
        // Authorization it forged are gone before anything is forwarded.
        var identity = new StubIdentity();
        var account = identity.Add(Email, Password, "Sam");
        var forwarded = new RecordingForwarder();
        await using var gateway = GatewayFactory.Create(identity: identity).WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton<IForwarderHttpClientFactory>(forwarded)));
        using var browser = Browser(gateway);
        await SignInAsync(browser);

        using var request = new HttpRequestMessage(HttpMethod.Get, "/hubs/household/bcdfghjkmnpq");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "forged-by-the-browser");
        using var response = await browser.SendAsync(request, Cancel);

        var sent = Assert.Single(forwarded.Requests);
        Assert.Equal("/hubs/household/bcdfghjkmnpq", sent.Path);
        Assert.Null(sent.Cookie);
        var token = await ValidateAsync(sent.Bearer!, "household");
        Assert.Equal(account.AccountId.ToString(), token.Claims[JwtRegisteredClaimNames.Sub]);
    }

    [Theory]
    [InlineData("https://evil.example", false)]
    [InlineData("https://localhost", true)]
    [InlineData(null, true)]
    public async Task A_hub_connection_is_opened_only_by_a_page_this_gateway_served(string? origin, bool allowed)
    {
        // A hub's upgrade is a GET, so no antiforgery token is asked of it; its lock is the page's own origin. A caller
        // that sends none is not a browser, and is left to the token it carries.
        var identity = new StubIdentity();
        identity.Add(Email, Password, "Sam");
        var forwarded = new RecordingForwarder();
        await using var gateway = GatewayFactory.Create(identity: identity).WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton<IForwarderHttpClientFactory>(forwarded)));
        using var browser = Browser(gateway);
        await SignInAsync(browser);

        using var request = new HttpRequestMessage(HttpMethod.Get, "/hubs/household/bcdfghjkmnpq");
        if (origin is not null)
        {
            request.Headers.Add("Origin", origin);
        }

        using var response = await browser.SendAsync(request, Cancel);

        Assert.Equal(allowed, forwarded.Requests.Count == 1);
        if (!allowed)
        {
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.Equal(
                BrowserSession.ForeignOriginCode,
                JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancel)).RootElement.GetProperty("code").GetString());
        }
    }

    private static async Task<TokenValidationResult> ValidateAsync(string token, string audienceService)
    {
        var result = await new JsonWebTokenHandler().ValidateTokenAsync(token, new TokenValidationParameters
        {
            ValidIssuer = GatewayTokenDefaults.Issuer,
            ValidAudience = GatewayTokenDefaults.AudienceFor(audienceService),
            IssuerSigningKey = new ECDsaSecurityKey(GatewayFactory.SigningKey),
            ValidAlgorithms = [GatewayTokenDefaults.Algorithm],
        });
        Assert.True(result.IsValid, result.Exception?.Message);
        return result;
    }

    /// <summary>Stands in for the services behind the proxy: records what the gateway forwards and answers 200.</summary>
    private sealed class RecordingForwarder : IForwarderHttpClientFactory
    {
        public ConcurrentQueue<(string Path, string? Bearer, string? Cookie)> Requests { get; } = new();

        public HttpMessageInvoker CreateClient(ForwarderHttpClientContext context) => new(new Handler(this));

        private sealed class Handler(RecordingForwarder owner) : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                owner.Requests.Enqueue((
                    request.RequestUri!.AbsolutePath,
                    request.Headers.Authorization?.Scheme == "Bearer" ? request.Headers.Authorization.Parameter : null,
                    request.Headers.TryGetValues("Cookie", out var cookies) ? string.Join(";", cookies) : null));
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}") });
            }
        }
    }
}
