using System.IO.Compression;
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

    [Fact]
    public async Task A_person_consents_downloads_their_data_and_deletes_their_account()
    {
        // RP.0.8 across the real stack: the consent policy any visitor reads, consent before an allergen is kept, an
        // archive built at download through the gateway, and an erasure after which the address is free again.
        using var browser = new Browser(app);
        using var policy = await browser.Client.GetAsync("/api/v1/account/consent-policy", Cancel);
        Assert.Equal(HttpStatusCode.OK, policy.StatusCode);
        Assert.Contains("sensitive-preferences", await policy.Content.ReadAsStringAsync(Cancel), StringComparison.Ordinal);

        var email = await SignedUpAndInAsync(browser);

        using var withoutConsent = await browser.SendAsync(HttpMethod.Put, "/api/v1/me/preferences",
            new { version = 0, diets = Array.Empty<string>(), allergens = new[] { "sesame" }, dislikes = Array.Empty<string>(), unitSystem = "us" });
        Assert.Equal("account.preferences.consent_required", await CodeOf(withoutConsent));

        using var consented = await browser.SendAsync(HttpMethod.Put, "/api/v1/me/consent",
            new { source = "preferences", decisions = new[] { new { purpose = "sensitive-preferences", version = 1, granted = true } } });
        Assert.Equal(HttpStatusCode.OK, consented.StatusCode);
        using var saved = await browser.SendAsync(HttpMethod.Put, "/api/v1/me/preferences",
            new { version = 0, diets = Array.Empty<string>(), allergens = new[] { "sesame" }, dislikes = new[] { "anchovies" }, unitSystem = "us" });
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);

        using var accepted = await browser.SendAsync(HttpMethod.Post, "/api/v1/me/data-exports", new { });
        Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
        var exportId = (await accepted.Content.ReadFromJsonAsync<JsonElement>(Json, Cancel)).GetProperty("id").GetString();
        using var archive = await browser.Client.GetAsync($"/api/v1/me/data-exports/{exportId}/archive", Cancel);
        Assert.Equal(HttpStatusCode.OK, archive.StatusCode);
        Assert.Equal("application/zip", archive.Content.Headers.ContentType!.MediaType);
        Assert.True(archive.Headers.CacheControl!.NoStore);
        using (var zip = new ZipArchive(await archive.Content.ReadAsStreamAsync(Cancel)))
        {
            using var reader = new StreamReader(zip.GetEntry("identity/preferences.json")!.Open());
            var preferences = await reader.ReadToEndAsync(Cancel);
            Assert.Contains("sesame", preferences, StringComparison.Ordinal);
            Assert.Contains("anchovies", preferences, StringComparison.Ordinal);
        }

        using var wrongPassword = await browser.SendAsync(HttpMethod.Post, "/api/v1/account/deletions", new { currentPassword = "not it" });
        Assert.Equal("account.deletion.invalid", await CodeOf(wrongPassword));
        using var deleted = await browser.SendAsync(HttpMethod.Post, "/api/v1/account/deletions", new { currentPassword = Password });
        Assert.Equal(HttpStatusCode.OK, deleted.StatusCode);

        // This host checks the session with Identity on every request (AppHostFixture), so the session of an erased
        // account ends at its next request; in a deployment, within RevalidationInterval.
        using var gone = await browser.Client.GetAsync("/api/v1/account", Cancel);
        Assert.Equal(HttpStatusCode.Unauthorized, gone.StatusCode);
        using var signedOut = await browser.SendAsync(HttpMethod.Post, "/bff/sign-out", new { });
        using var signInAgain = await browser.SendAsync(HttpMethod.Post, "/bff/sign-in", new { email, password = Password });
        Assert.Equal("account.signin.failed", await CodeOf(signInAgain));

        // The address is free: a new account can be made with it, and is sent its own confirmation.
        using var again = new Browser(app);
        using var registeredAgain = await again.SendAsync(HttpMethod.Post, "/api/v1/account/registrations",
            new { email, password = Password, displayName = "Sam again" });
        Assert.Equal(HttpStatusCode.Accepted, registeredAgain.StatusCode);
        var (confirmedEmail, _) = await LinkFromEmailAsync(email, "confirm-email", atLeast: 2);
        Assert.Equal(email, confirmedEmail);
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

    /// <summary>
    /// The link in the newest email of a kind to an address, as Mailpit holds it, split into the two values its
    /// fragment carries.
    /// </summary>
    /// <summary>Signs a new account up, confirms it from its email, and signs this browser in; its address.</summary>
    private async Task<string> SignedUpAndInAsync(Browser browser)
    {
        var email = $"{Guid.NewGuid():N}@example.com";
        using var registered = await browser.PostAsync("/api/v1/account/registrations", new { email, password = Password, displayName = "Sam" });
        Assert.Equal(HttpStatusCode.Accepted, registered.StatusCode);
        var (_, token) = await LinkFromEmailAsync(email, "confirm-email");
        using var confirmed = await browser.PostAsync("/api/v1/account/email-confirmations", new { email, token });
        Assert.Equal(HttpStatusCode.OK, confirmed.StatusCode);
        using var signedIn = await browser.PostAsync("/bff/sign-in", new { email, password = Password });
        Assert.Equal(HttpStatusCode.OK, signedIn.StatusCode);
        return email;
    }

    /// <summary>The newest link of a kind Mailpit holds for an address, once it holds <paramref name="atLeast"/> of them.</summary>
    private async Task<(string Email, string Token)> LinkFromEmailAsync(string to, string page, int atLeast = 1)
    {
        using var mail = new HttpClient { BaseAddress = app.App.GetEndpoint("mail", "http") };

        for (var attempt = 0; attempt < 50; attempt++)
        {
            var search = await mail.GetFromJsonAsync<JsonElement>($"/api/v1/search?query={Uri.EscapeDataString($"to:\"{to}\"")}", Cancel);
            var links = new List<(string Email, string Token)>();

            // Mailpit lists the newest first.
            foreach (var message in search.GetProperty("messages").EnumerateArray())
            {
                var full = await mail.GetFromJsonAsync<JsonElement>($"/api/v1/message/{message.GetProperty("ID").GetString()}", Cancel);
                var match = Link().Match(full.GetProperty("Text").GetString() ?? string.Empty);
                if (match.Success && match.Groups["page"].Value == page)
                {
                    links.Add((Uri.UnescapeDataString(match.Groups["email"].Value), Uri.UnescapeDataString(match.Groups["token"].Value)));
                }
            }

            if (links.Count >= atLeast)
            {
                return links[0];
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

        public async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object body)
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
