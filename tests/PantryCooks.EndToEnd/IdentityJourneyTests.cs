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

    private sealed record ConsentDecision(string Purpose, bool Granted, bool Required, DateTimeOffset? DecidedAt, string? Source);

    private sealed record ConsentOptions(string[] Purposes, string[] Optional, string[] Sources);

    private sealed record ConsentRecord(int PolicyVersion, bool Answered, ConsentDecision[] Decisions, ConsentOptions Options);

    private sealed record ConsentPolicy(int PolicyVersion, ConsentOptions Options);

    private sealed record DataGroup(string Name, string Holds, string Disposition, string? File);

    private sealed record ExportRecord(
        string ExportId,
        string Status,
        DateTimeOffset RequestedAt,
        DateTimeOffset? ReadyAt,
        DateTimeOffset ExpiresAt,
        int Downloads,
        string FileName,
        DataGroup[] Contents);

    private sealed record Deleted(string Status, DataGroup[] Erased);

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

    /// <summary>
    /// The data rights (RP.0.8, AC-05, NF-09) through the whole stack: the policy a visitor with no session may
    /// read, the choices an account records, the archive it downloads as a real ZIP, and the deletion that ends
    /// the account, frees its address and leaves another account untouched — each over SQL Server 2025, with the
    /// migration applied by the migration service.
    /// </summary>
    [Fact]
    public async Task An_account_records_its_privacy_choices_downloads_its_data_and_deletes_itself()
    {
        // The policy is readable with no session at all: the banner has to ask a visitor who has no account.
        using var visitor = new Browser(app);
        var policy = await visitor.GetAsync<ConsentPolicy>("/api/v1/consent-policy");
        Assert.Contains("analytics", policy.Options.Optional);
        Assert.DoesNotContain("essential", policy.Options.Optional);

        using var anonymousConsent = await visitor.Client.GetAsync("/api/v1/me/consent", Cancel);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymousConsent.StatusCode);

        using var browser = new Browser(app);
        var email = await SignedInAsync(browser);

        // Nothing answered yet, so nothing is allowed.
        var before = await browser.GetAsync<ConsentRecord>("/api/v1/me/consent");
        Assert.False(before.Answered);
        Assert.All(before.Decisions.Where(decision => !decision.Required), decision => Assert.False(decision.Granted));

        using var savedConsent = await browser.PutAsync("/api/v1/me/consent", new
        {
            decisions = new[]
            {
                new { purpose = "analytics", granted = true },
                new { purpose = "advertising", granted = false },
                new { purpose = "marketing-email", granted = true },
            },
            source = "settings",
        });
        Assert.Equal(HttpStatusCode.OK, savedConsent.StatusCode);
        Assert.Contains("no-store", savedConsent.Headers.CacheControl?.ToString() ?? string.Empty, StringComparison.Ordinal);

        var consent = await browser.GetAsync<ConsentRecord>("/api/v1/me/consent");
        Assert.True(consent.Answered);
        Assert.True(consent.Decisions.Single(decision => decision.Purpose == "analytics").Granted);
        Assert.False(consent.Decisions.Single(decision => decision.Purpose == "advertising").Granted);

        // A purpose left out is refused, and nothing changes: silence is not a refusal.
        using var incomplete = await browser.PutAsync("/api/v1/me/consent", new
        {
            decisions = new[] { new { purpose = "analytics", granted = false } },
            source = "settings",
        });
        Assert.Equal(HttpStatusCode.BadRequest, incomplete.StatusCode);
        Assert.True((await browser.GetAsync<ConsentRecord>("/api/v1/me/consent"))
            .Decisions.Single(decision => decision.Purpose == "analytics").Granted);

        // Something in every table the export carries.
        using var preferences = await browser.PutAsync("/api/v1/me/preferences", new
        {
            diets = new[] { "vegan" },
            allergens = new[] { "sesame" },
            dislikes = Array.Empty<string>(),
            units = "metric",
            skill = "confident",
            version = string.Empty,
        });
        Assert.Equal(HttpStatusCode.OK, preferences.StatusCode);

        using var asked = await browser.PostAsync("/api/v1/me/exports", new { });
        Assert.Equal(HttpStatusCode.Accepted, asked.StatusCode);
        var export = (await asked.Content.ReadFromJsonAsync<ExportRecord>(Json, Cancel))!;
        Assert.Equal("ready", export.Status);
        Assert.Contains(export.Contents, group => group.File == "preferences.json");

        using var archive = await browser.Client.GetAsync($"/api/v1/me/exports/{export.ExportId}/archive", Cancel);
        Assert.Equal(HttpStatusCode.OK, archive.StatusCode);
        Assert.Equal("application/zip", archive.Content.Headers.ContentType?.MediaType);

        // A real ZIP, holding the account's own rows and not its id.
        var bytes = await archive.Content.ReadAsByteArrayAsync(Cancel);
        using var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        Assert.Contains("account.json", zip.Entries.Select(entry => entry.FullName));
        var contents = string.Join("\n", zip.Entries.Select(entry =>
        {
            using var reader = new StreamReader(entry.Open());
            return reader.ReadToEnd();
        }));
        Assert.Contains(email, contents, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("sesame", contents, StringComparison.Ordinal);
        Assert.Contains("analytics", contents, StringComparison.Ordinal);
        Assert.DoesNotContain("passwordHash", contents, StringComparison.OrdinalIgnoreCase);

        // Another account's export is not reachable, and its own data is untouched by any of this.
        using var other = new Browser(app);
        var otherEmail = await SignedInAsync(other);
        using var notTheirs = await other.Client.GetAsync($"/api/v1/me/exports/{export.ExportId}", Cancel);
        Assert.Equal(HttpStatusCode.NotFound, notTheirs.StatusCode);

        using var deleted = await browser.PostAsync("/api/v1/account/deletions", new { currentPassword = Password });
        Assert.Equal(HttpStatusCode.OK, deleted.StatusCode);
        var answer = (await deleted.Content.ReadFromJsonAsync<Deleted>(Json, Cancel))!;
        Assert.Equal("deleted", answer.Status);
        Assert.Contains(answer.Erased, group => group.Name == "Accounts" && group.Disposition == "tombstoned");

        // The session is over and the password signs nothing in.
        Assert.False((await browser.GetAsync<Session>("/bff/session")).Authenticated);
        // The page signs out next, and the gateway refuses even that: the antiforgery token the browser holds was
        // bound to a session that no longer validates. It does not matter — `SessionService.signOut` treats the
        // page as signed out whatever the answer — and the cookie left behind names a session the gateway will
        // not revalidate, so it grants nothing. Clearing it on a failed validation is the gateway's own business.
        using var signedOut = await browser.PostAsync("/bff/sign-out", new { });
        Assert.Equal(HttpStatusCode.BadRequest, signedOut.StatusCode);
        Assert.Equal("account.signin.failed", await CodeOf(await browser.PostAsync("/bff/sign-in", new { email, password = Password })));

        // The address is free again: signing up with it is accepted, as a new account. The mailbox already holds
        // the deleted account's own confirmation link, so the new one is read by when it was sent.
        var signedUpAgainAt = DateTimeOffset.UtcNow;
        using var reused = new Browser(app);
        using var registeredAgain = await reused.PostAsync("/api/v1/account/registrations",
            new { email, password = Password, displayName = "Sam again" });
        Assert.Equal(HttpStatusCode.Accepted, registeredAgain.StatusCode);
        var (_, token) = await LinkFromEmailAsync(email, "confirm-email", signedUpAgainAt);
        using var confirmedAgain = await reused.PostAsync("/api/v1/account/email-confirmations", new { email, token });
        Assert.Equal(HttpStatusCode.OK, confirmedAgain.StatusCode);
        using var signedInAgain = await reused.PostAsync("/bff/sign-in", new { email, password = Password });
        Assert.Equal(HttpStatusCode.OK, signedInAgain.StatusCode);

        // The new account holds nothing of the deleted one's.
        Assert.False((await reused.GetAsync<ConsentRecord>("/api/v1/me/consent")).Answered);
        Assert.Empty((await reused.GetAsync<Preferences>("/api/v1/me/preferences")).Allergens);

        // And the other account kept its own session and its own choices throughout.
        Assert.True((await other.GetAsync<Session>("/bff/session")).Authenticated);
        Assert.False((await other.GetAsync<ConsentRecord>("/api/v1/me/consent")).Answered);
        Assert.NotEqual(email, otherEmail);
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
    /// <param name="after">
    /// Only consider email sent after this instant. One address may hold two links of the same kind — the second
    /// is the account someone signed up with an address a deletion freed (RP.0.8) — and only the newer token is
    /// good; without this the wait ends at once on the older one, because email is sent off the request and the
    /// newer link may not have arrived.
    /// </param>
    private async Task<(string Email, string Token)> LinkFromEmailAsync(string to, string page, DateTimeOffset? after = null)
    {
        using var mail = new HttpClient { BaseAddress = app.App.GetEndpoint("mail", "http") };

        for (var attempt = 0; attempt < 50; attempt++)
        {
            var search = await mail.GetFromJsonAsync<JsonElement>($"/api/v1/search?query={Uri.EscapeDataString($"to:\"{to}\"")}", Cancel);

            // Newest first, explicitly: an address may have been sent two links of the same kind — a deleted
            // account's and the new account someone signed up with the freed address — and only the newest
            // token is still good (RP.0.8).
            var newest = search.GetProperty("messages").EnumerateArray()
                .Where(message => after is null || message.GetProperty("Created").GetDateTimeOffset() > after)
                .OrderByDescending(message => message.GetProperty("Created").GetDateTimeOffset());

            foreach (var message in newest)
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
