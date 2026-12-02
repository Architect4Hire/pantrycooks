using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using PantryCooks.Identity.Domain.Gateways;
using PantryCooks.Identity.Domain.Managers.Preferences;
using PantryCooks.Identity.Tests.Support;

namespace PantryCooks.Identity.Tests.Api;

/// <summary>
/// The preferences routes over HTTP (<c>/api/v1/me/preferences</c>): which token they take, what a refusal looks
/// like, that the account is the token's and never the request's, and that nothing sensitive escapes into a log
/// or a cache (NF-09).
/// </summary>
public sealed class PreferencesApiTests(IdentityApiFactory api) : IClassFixture<IdentityApiFactory>
{
    private const string Route = "/api/v1/me/preferences";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static string UniqueEmail() => $"{Guid.NewGuid():N}@example.com";

    private async Task<Guid> ConfirmedAccountAsync()
    {
        var email = UniqueEmail();
        using var anonymous = api.Anonymous();
        using var registered = await anonymous.PostAsJsonAsync("/api/v1/account/registrations",
            new { email, password = IdentityHost.Password, displayName = "Sam" }, Cancel);
        Assert.Equal(HttpStatusCode.Accepted, registered.StatusCode);

        var link = api.Messages.Last(AccountMessageKind.EmailConfirmation, email);
        using var confirmed = await anonymous.PostAsJsonAsync("/api/v1/account/email-confirmations",
            new { email, token = link.Token }, Cancel);
        Assert.Equal(HttpStatusCode.OK, confirmed.StatusCode);
        return link.AccountId;
    }

    /// <summary>A complete, well-formed save: a PUT replaces, so every part of the record is in the body.</summary>
    private static object Body(string diet, string version) => new
    {
        diets = new[] { diet },
        allergens = Array.Empty<string>(),
        dislikes = Array.Empty<string>(),
        units = "us",
        skill = "beginner",
        version,
    };

    private static async Task<PreferencesServiceModel> BodyOf(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<PreferencesServiceModel>(Json, TestContext.Current.CancellationToken))!;

    [Fact]
    public async Task A_signed_in_account_reads_its_defaults_saves_and_reads_them_back()
    {
        var accountId = await ConfirmedAccountAsync();
        using var user = api.AsUser(accountId);

        using var before = await user.GetAsync(Route, Cancel);
        Assert.Equal(HttpStatusCode.OK, before.StatusCode);
        var defaults = await BodyOf(before);
        Assert.Equal(string.Empty, defaults.Version);

        using var saved = await user.PutAsJsonAsync(Route, new
        {
            diets = new[] { "vegetarian" },
            allergens = new[] { "peanuts" },
            dislikes = new[] { "coriander" },
            units = "metric",
            skill = "confident",
            householdSize = 3,
            defaultStoreName = "Jewel-Osco",
            version = defaults.Version,
        }, Cancel);

        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        var written = await BodyOf(saved);
        Assert.NotEqual(string.Empty, written.Version);

        using var after = await user.GetAsync(Route, Cancel);
        var read = await BodyOf(after);
        Assert.Equal(["vegetarian"], read.Diets);
        Assert.Equal(["peanuts"], read.Allergens);
        Assert.Equal(3, read.HouseholdSize);
        Assert.Equal(written.Version, read.Version);
    }

    [Fact]
    public async Task Neither_route_is_answered_for_a_visitor_a_service_or_a_service_acting_for_an_account()
    {
        var accountId = await ConfirmedAccountAsync();

        using var anonymous = api.Anonymous();
        using var recipes = api.AsService("recipes");
        using var onBehalf = api.AsService("recipes", onBehalfOf: accountId);

        using var byVisitor = await anonymous.GetAsync(Route, Cancel);
        using var byService = await recipes.GetAsync(Route, Cancel);
        using var byServiceForAccount = await onBehalf.GetAsync(Route, Cancel);

        Assert.Equal(HttpStatusCode.Unauthorized, byVisitor.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, byService.StatusCode);

        // A product route takes only a user token, whoever the service says it is acting for
        // (.claude/rules/auth.md, "Gateway-to-service trust").
        Assert.Equal(HttpStatusCode.Forbidden, byServiceForAccount.StatusCode);
    }

    [Fact]
    public async Task An_account_id_in_the_body_changes_nothing_about_whose_record_is_written()
    {
        var mine = await ConfirmedAccountAsync();
        var theirs = await ConfirmedAccountAsync();

        using var me = api.AsUser(mine);
        using var saved = await me.PutAsJsonAsync(Route, new
        {
            accountId = theirs,
            diets = new[] { "vegan" },
            allergens = Array.Empty<string>(),
            dislikes = Array.Empty<string>(),
            units = "us",
            skill = "beginner",
            version = string.Empty,
        }, Cancel);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);

        using var them = api.AsUser(theirs);
        using var theirRead = await them.GetAsync(Route, Cancel);
        var theirPreferences = await BodyOf(theirRead);

        Assert.Empty(theirPreferences.Diets);
        Assert.Equal(string.Empty, theirPreferences.Version);
    }

    [Fact]
    public async Task A_stale_save_is_a_409_whose_retry_advice_is_to_read_again()
    {
        var accountId = await ConfirmedAccountAsync();
        using var user = api.AsUser(accountId);

        using var first = await user.PutAsJsonAsync(Route, Body("vegan", string.Empty), Cancel);
        var version = (await BodyOf(first)).Version;

        using var second = await user.PutAsJsonAsync(Route, Body("keto", version), Cancel);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);

        using var stale = await user.PutAsJsonAsync(Route, Body("paleo", version), Cancel);

        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        var body = await stale.Content.ReadAsStringAsync(Cancel);
        Assert.Contains(PreferencesErrorCodes.Conflict, body, StringComparison.Ordinal);
        Assert.Contains("\"retry\":\"reread\"", body.Replace(" ", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_refused_save_names_the_field_and_not_what_was_in_it()
    {
        var accountId = await ConfirmedAccountAsync();
        using var user = api.AsUser(accountId);

        using var refused = await user.PutAsJsonAsync(Route, new
        {
            diets = new[] { "macrobiotic-raw-food" },
            allergens = new[] { "kiwi-fruit" },
            dislikes = Array.Empty<string>(),
            units = "us",
            skill = "beginner",
            version = string.Empty,
        }, Cancel);

        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        var body = await refused.Content.ReadAsStringAsync(Cancel);
        Assert.Contains(PreferencesErrorCodes.Invalid, body, StringComparison.Ordinal);
        Assert.Contains("diets", body, StringComparison.Ordinal);
        Assert.Contains("allergens", body, StringComparison.Ordinal);
        Assert.DoesNotContain("macrobiotic-raw-food", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("kiwi-fruit", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Exception", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Neither_answer_may_be_cached_and_the_record_carries_no_account_id()
    {
        var accountId = await ConfirmedAccountAsync();
        using var user = api.AsUser(accountId);

        using var saved = await user.PutAsJsonAsync(Route, Body("vegan", string.Empty), Cancel);
        using var read = await user.GetAsync(Route, Cancel);

        Assert.Contains("no-store", saved.Headers.CacheControl?.ToString() ?? string.Empty, StringComparison.Ordinal);
        Assert.Contains("no-store", read.Headers.CacheControl?.ToString() ?? string.Empty, StringComparison.Ordinal);

        // The account's id is the Pantry family subject and stays inside the platform (RP.0.6, PC-42).
        var body = await read.Content.ReadAsStringAsync(Cancel);
        Assert.DoesNotContain(accountId.ToString(), body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(accountId.ToString("N"), body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task A_body_the_binder_cannot_read_names_the_field_and_says_nothing_about_the_server()
    {
        // householdSize is an int on the wire, so a fraction fails before the facade runs. The framework's own
        // message for that carries the ViewModel's fully-qualified name and the byte offset it stopped at:
        // exception text and internal structure, which a problem body never carries
        // (.claude/rules/api-contract.md, "Shapes"). RP.0.7 is the first route with a typed body field, which is
        // how this surfaced; the fix is in ProblemResults.MalformedRequest and covers every service.
        var accountId = await ConfirmedAccountAsync();
        using var user = api.AsUser(accountId);

        using var refused = await user.PutAsJsonAsync(Route, new
        {
            diets = Array.Empty<string>(),
            allergens = Array.Empty<string>(),
            dislikes = Array.Empty<string>(),
            units = "us",
            skill = "beginner",
            householdSize = 2.5,
            version = string.Empty,
        }, Cancel);

        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        var body = await refused.Content.ReadAsStringAsync(Cancel);

        Assert.Contains("householdSize", body, StringComparison.Ordinal);
        Assert.Contains("request.malformed", body, StringComparison.Ordinal);
        Assert.DoesNotContain("PantryCooks.", body, StringComparison.Ordinal);
        Assert.DoesNotContain("BytePositionInLine", body, StringComparison.Ordinal);
        Assert.DoesNotContain("LineNumber", body, StringComparison.Ordinal);
        Assert.DoesNotContain("Exception", body, StringComparison.Ordinal);
    }

    /// <summary>
    /// The test RP.0.7 asks for: a diet, an allergen and a disliked ingredient never reach a log (NF-09). Every
    /// line the service wrote while handling a successful round trip and a refused save is searched — the
    /// formatted message, each structured value and every scope.
    /// </summary>
    [Fact]
    public async Task A_diet_an_allergen_and_a_dislike_never_reach_a_log_or_a_url()
    {
        var accountId = await ConfirmedAccountAsync();
        using var user = api.AsUser(accountId);

        // Values no other part of the system could have written, so a hit is this request's.
        const string Diet = "pescatarian";
        const string Allergen = "molluscs";
        const string Dislike = "zz-sensitive-dislike-marker";
        const string Store = "zz-sensitive-store-marker";

        api.Logs.Clear();

        using var saved = await user.PutAsJsonAsync(Route, new
        {
            diets = new[] { Diet },
            allergens = new[] { Allergen },
            dislikes = new[] { Dislike },
            units = "metric",
            skill = "confident",
            householdSize = 2,
            defaultStoreName = Store,
            version = string.Empty,
        }, Cancel);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);

        using var read = await user.GetAsync(Route, Cancel);
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);

        // And a refused save, because a refusal is where a value is most likely to be logged "to help".
        using var refused = await user.PutAsJsonAsync(Route, new
        {
            diets = new[] { "not-a-diet" },
            allergens = new[] { Allergen },
            dislikes = new[] { Dislike },
            units = "us",
            skill = "beginner",
            version = (await BodyOf(saved)).Version,
        }, Cancel);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);

        // And a body that could not be read at all, which the binder reports rather than the domain.
        using var unreadable = await user.PutAsJsonAsync(Route, new
        {
            diets = new[] { Diet },
            allergens = new[] { Allergen },
            dislikes = new[] { Dislike },
            units = "us",
            skill = "beginner",
            householdSize = 2.5,
            version = string.Empty,
        }, Cancel);
        Assert.Equal(HttpStatusCode.BadRequest, unreadable.StatusCode);

        var logged = api.Logs.Text;
        Assert.NotEqual(string.Empty, logged);

        foreach (var sensitive in new[] { Diet, Allergen, Dislike, Store })
        {
            Assert.DoesNotContain(sensitive, logged, StringComparison.OrdinalIgnoreCase);
        }

        // Nor in a URL, which a proxy log, a browser history and a referrer header all keep: the route takes no
        // query string, and the values travel in the body only.
        Assert.Equal(Route, saved.RequestMessage!.RequestUri!.AbsolutePath);
        Assert.Equal(string.Empty, saved.RequestMessage.RequestUri.Query);
        Assert.Equal(Route, read.RequestMessage!.RequestUri!.AbsolutePath);
        Assert.Equal(string.Empty, read.RequestMessage.RequestUri.Query);
    }
}
