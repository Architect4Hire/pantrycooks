using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Aspire.Hosting;
using Aspire.Hosting.Testing;

namespace PantryCooks.EndToEnd;

/// <summary>
/// Sign-up and sign-in (RP.0.5, AC-01) across the real stack: a browser's requests through the gateway, Identity on
/// SQL Server 2025, the account email read out of Mailpit as a person would read it, and the gateway's session in
/// Redis.
/// </summary>
[Collection(AppHostCollection.Name)]
public sealed partial class IdentityJourneyTests(AppHostFixture app)
{
    private const string Password = "correct horse battery";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private sealed record Antiforgery(string RequestToken);

    private sealed record Session(bool Authenticated, string? DisplayName);

    private sealed record Account(string Email, string DisplayName, string[] Roles);

    private sealed record Preferences(
        string[] Diets,
        string[] Allergens,
        string[] Dislikes,
        string Units,
        string Skill,
        int? HouseholdSize,
        string? DefaultStoreName,
        string Version,
        DateTimeOffset? UpdatedAt);

    [Fact]
    public async Task A_visitor_signs_up_confirms_from_the_email_signs_in_and_reads_their_account()
    {
        using var browser = new Browser(app);
        var email = $"{Guid.NewGuid():N}@example.com";

        using var registered = await browser.PostAsync("/api/v1/account/registrations",
            new { email, password = Password, displayName = "Sam" });
        Assert.Equal(HttpStatusCode.Accepted, registered.StatusCode);

        // Not yet: the address is unconfirmed, and says so only because the password is right.
        using var tooSoon = await browser.PostAsync("/bff/sign-in", new { email, password = Password });
        Assert.Equal("account.signin.email_unconfirmed", await CodeOf(tooSoon));

        var (linkEmail, token) = await LinkFromEmailAsync(email, "confirm-email");
        Assert.Equal(email, linkEmail);
        using var confirmed = await browser.PostAsync("/api/v1/account/email-confirmations", new { email, token });
        Assert.Equal(HttpStatusCode.OK, confirmed.StatusCode);

        using var signedIn = await browser.PostAsync("/bff/sign-in", new { email, password = Password });
        Assert.Equal(HttpStatusCode.OK, signedIn.StatusCode);
        Assert.Equal(new Session(true, "Sam"), await browser.GetAsync<Session>("/bff/session"));

        var account = await browser.GetAsync<Account>("/api/v1/account");
        Assert.Equal(email, account.Email);
        Assert.Empty(account.Roles);

        using var signedOut = await browser.PostAsync("/bff/sign-out", new { });
        Assert.Equal(HttpStatusCode.NoContent, signedOut.StatusCode);
        using var afterwards = await browser.Client.GetAsync("/api/v1/account", Cancel);
        Assert.Equal(HttpStatusCode.Unauthorized, afterwards.StatusCode);
    }

    [Fact]
    public async Task A_forgotten_password_is_reset_from_the_email_and_the_session_signed_in_before_it_ends()
    {
        var email = $"{Guid.NewGuid():N}@example.com";
        using (var setup = new Browser(app))
        {
            await setup.PostAsync("/api/v1/account/registrations", new { email, password = Password, displayName = "Sam" });
            var (_, confirmation) = await LinkFromEmailAsync(email, "confirm-email");
            await setup.PostAsync("/api/v1/account/email-confirmations", new { email, token = confirmation });
        }

        using var elsewhere = new Browser(app);
        Assert.Equal(HttpStatusCode.OK, (await elsewhere.PostAsync("/bff/sign-in", new { email, password = Password })).StatusCode);

        using var browser = new Browser(app);
        using var asked = await browser.PostAsync("/api/v1/account/password-reset-requests", new { email });
        Assert.Equal(HttpStatusCode.Accepted, asked.StatusCode);
        var (_, token) = await LinkFromEmailAsync(email, "reset-password");

        const string NewPassword = "a brand new passphrase";
        using var reset = await browser.PostAsync("/api/v1/account/password-resets", new { email, token, newPassword = NewPassword });
        Assert.Equal(HttpStatusCode.OK, reset.StatusCode);

        Assert.Equal("account.signin.failed", await CodeOf(await browser.PostAsync("/bff/sign-in", new { email, password = Password })));
        Assert.Equal(HttpStatusCode.OK, (await browser.PostAsync("/bff/sign-in", new { email, password = NewPassword })).StatusCode);

        // The other browser was signed in under the old password. The gateway checks its session with Identity (on
        // every request here, the fixture's setting; every five minutes otherwise) and the stamp no longer holds.
        Assert.False((await elsewhere.GetAsync<Session>("/bff/session")).Authenticated);
        Assert.True((await browser.GetAsync<Session>("/bff/session")).Authenticated);
    }

    /// <summary>
    /// The preferences record (RP.0.7, AC-03) through the whole stack: the gateway's new <c>/api/v1/me/preferences</c>
    /// route, the antiforgery token on the save, Identity's own migration on SQL Server 2025, and one account's
    /// record never reaching another's.
    /// </summary>
    [Fact]
    public async Task An_account_saves_its_preferences_and_another_account_never_sees_them()
    {
        using var browser = new Browser(app);
        await SignedInAsync(browser);

        var defaults = await browser.GetAsync<Preferences>("/api/v1/me/preferences");
        Assert.Empty(defaults.Diets);
        Assert.Equal(string.Empty, defaults.Version);
        Assert.Null(defaults.UpdatedAt);

        using var saved = await browser.PutAsync("/api/v1/me/preferences", new
        {
            diets = new[] { "pescatarian" },
            allergens = new[] { "crustaceans" },
            dislikes = new[] { "fennel" },
            units = "metric",
            skill = "confident",
            householdSize = 3,
            defaultStoreName = "The corner shop",
            version = defaults.Version,
        });
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        Assert.Contains("no-store", saved.Headers.CacheControl?.ToString() ?? string.Empty, StringComparison.Ordinal);

        var read = await browser.GetAsync<Preferences>("/api/v1/me/preferences");
        Assert.Equal(["pescatarian"], read.Diets);
        Assert.Equal(["crustaceans"], read.Allergens);
        Assert.Equal(["fennel"], read.Dislikes);
        Assert.Equal("metric", read.Units);
        Assert.Equal(3, read.HouseholdSize);
        Assert.NotEqual(string.Empty, read.Version);
        Assert.NotNull(read.UpdatedAt);

        // The version it first read is no longer the stored one.
        using var stale = await browser.PutAsync("/api/v1/me/preferences", new
        {
            diets = Array.Empty<string>(),
            allergens = Array.Empty<string>(),
            dislikes = Array.Empty<string>(),
            units = "us",
            skill = "beginner",
            version = defaults.Version,
        });
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);

        // A save that leaves a list out is refused rather than read as "none", so a thin client cannot clear an
        // account's allergens by omission.
        using var incomplete = await browser.PutAsync("/api/v1/me/preferences", new
        {
            diets = Array.Empty<string>(),
            units = "us",
            skill = "beginner",
            version = read.Version,
        });
        Assert.Equal(HttpStatusCode.BadRequest, incomplete.StatusCode);
        Assert.Equal(["crustaceans"], (await browser.GetAsync<Preferences>("/api/v1/me/preferences")).Allergens);

        // Another account, another browser: the defaults, and nothing of the first account's.
        using var other = new Browser(app);
        await SignedInAsync(other);
        var theirs = await other.GetAsync<Preferences>("/api/v1/me/preferences");
        Assert.Empty(theirs.Diets);
        Assert.Empty(theirs.Allergens);
        Assert.Null(theirs.DefaultStoreName);
        Assert.Equal(string.Empty, theirs.Version);

        // And a visitor with no session reaches neither.
        using var visitor = new Browser(app);
        using var anonymous = await visitor.Client.GetAsync("/api/v1/me/preferences", Cancel);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
    }

    [Fact]
    public async Task Identitys_internal_session_routes_cannot_be_reached_from_a_browser_or_without_a_service_token()
    {
        using var browser = new Browser(app);
        using var throughGateway = await browser.PostAsync("/api/v1/internal/sessions", new { email = "a@example.com", password = Password });
        Assert.Equal(HttpStatusCode.NotFound, throughGateway.StatusCode);

        using var identity = app.Client("identity-api");
        using var direct = await identity.PostAsJsonAsync("/api/v1/internal/sessions", new { email = "a@example.com", password = Password }, Cancel);
        Assert.Equal(HttpStatusCode.Unauthorized, direct.StatusCode);
        Assert.Equal("application/problem+json", direct.Content.Headers.ContentType?.MediaType);
    }

    /// <summary>A fresh account, confirmed from its email and signed in on <paramref name="browser"/>.</summary>
    private async Task<string> SignedInAsync(Browser browser)
    {
        var email = $"{Guid.NewGuid():N}@example.com";

        using var registered = await browser.PostAsync("/api/v1/account/registrations",
            new { email, password = Password, displayName = "Sam" });
        Assert.Equal(HttpStatusCode.Accepted, registered.StatusCode);

        var (_, token) = await LinkFromEmailAsync(email, "confirm-email");
        using var confirmed = await browser.PostAsync("/api/v1/account/email-confirmations", new { email, token });
        Assert.Equal(HttpStatusCode.OK, confirmed.StatusCode);

        using var signedIn = await browser.PostAsync("/bff/sign-in", new { email, password = Password });
        Assert.Equal(HttpStatusCode.OK, signedIn.StatusCode);
        return email;
    }

    /// <summary>
    /// The link in the newest email of a kind to an address, as Mailpit holds it, split into the two values its
    /// fragment carries.
    /// </summary>
    private async Task<(string Email, string Token)> LinkFromEmailAsync(string to, string page)
    {
        using var mail = new HttpClient { BaseAddress = app.App.GetEndpoint("mail", "http") };

        for (var attempt = 0; attempt < 50; attempt++)
        {
            var search = await mail.GetFromJsonAsync<JsonElement>($"/api/v1/search?query={Uri.EscapeDataString($"to:\"{to}\"")}", Cancel);
            foreach (var message in search.GetProperty("messages").EnumerateArray())
            {
                var full = await mail.GetFromJsonAsync<JsonElement>($"/api/v1/message/{message.GetProperty("ID").GetString()}", Cancel);
                var match = Link().Match(full.GetProperty("Text").GetString() ?? string.Empty);
                if (match.Success && match.Groups["page"].Value == page)
                {
                    return (Uri.UnescapeDataString(match.Groups["email"].Value), Uri.UnescapeDataString(match.Groups["token"].Value));
                }
            }

            await Task.Delay(TimeSpan.FromMilliseconds(200), Cancel);
        }

        throw new InvalidOperationException($"No {page} email reached Mailpit for {to}.");
    }

    private static async Task<string?> CodeOf(HttpResponseMessage response)
    {
        using (response)
        {
            return (await response.Content.ReadFromJsonAsync<JsonElement>(Json, Cancel)).GetProperty("code").GetString();
        }
    }

    [GeneratedRegex(@"/app/account/(?<page>[a-z-]+)#email=(?<email>[^&\s]+)&token=(?<token>[^\s]+)")]
    private static partial Regex Link();

    /// <summary>
    /// A browser at the gateway: its own cookie jar, and the antiforgery token it was last given, sent with every unsafe
    /// request as the signed-in app sends it.
    /// </summary>
    private sealed class Browser : IDisposable
    {
        private readonly HttpClientHandler handler;
        private string? requestToken;

        public Browser(AppHostFixture app)
        {
            handler = new HttpClientHandler
            {
                CookieContainer = new CookieContainer(),
                UseCookies = true,
                // The local development certificate; this test only ever talks to the AppHost on this machine.
                ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator,
            };
            Client = new HttpClient(handler) { BaseAddress = app.App.GetEndpoint("gateway", "https") };
        }

        public HttpClient Client { get; }

        public async Task<T> GetAsync<T>(string path) =>
            (await Client.GetFromJsonAsync<T>(path, Json, Cancel))!;

        public Task<HttpResponseMessage> PostAsync(string path, object body) => SendAsync(HttpMethod.Post, path, body);

        public Task<HttpResponseMessage> PutAsync(string path, object body) => SendAsync(HttpMethod.Put, path, body);

        private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object body)
        {
            requestToken ??= (await GetAsync<Antiforgery>("/bff/antiforgery")).RequestToken;

            using var request = new HttpRequestMessage(method, path) { Content = JsonContent.Create(body) };
            request.Headers.Add("X-XSRF-TOKEN", requestToken);
            var response = await Client.SendAsync(request, Cancel);

            // A sign-in or sign-out changes who the token is bound to; the next request fetches a fresh one.
            if (path.StartsWith("/bff/sign-", StringComparison.Ordinal))
            {
                requestToken = null;
            }

            return response;
        }

        public void Dispose()
        {
            Client.Dispose();
            handler.Dispose();
        }
    }
}
