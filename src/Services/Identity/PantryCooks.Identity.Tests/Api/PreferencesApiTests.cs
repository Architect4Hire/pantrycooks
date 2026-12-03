using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using PantryCooks.Identity.Contracts;
using PantryCooks.Identity.Domain.Managers.Accounts;
using PantryCooks.Identity.Domain.Managers.Consent;
using PantryCooks.Identity.Domain.Managers.Preferences;
using PantryCooks.Identity.Tests.Support;

namespace PantryCooks.Identity.Tests.Api;

/// <summary>
/// The preferences routes over HTTP (<c>/api/v1/me/preferences</c>, AC-03): which token they take, the problem shape
/// of a refusal, and that no diet, allergen or dislike ever reaches a log (NF-09).
/// </summary>
public sealed class PreferencesApiTests(IdentityApiFactory api) : IClassFixture<IdentityApiFactory>
{
    private const string Route = "/api/v1/me/preferences";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>A confirmed account that has agreed to keeping its diets and allergens (RP.0.8).</summary>
    private async Task<Guid> ConfirmedAccountAsync()
    {
        var accountId = await api.ConfirmedAccountAsync();
        await api.DecideAsync(accountId, ConsentPurposes.SensitivePreferences, true, ConsentPurposes.FromPreferences);
        return accountId;
    }

    private static object Body(int version, string[] diets, string[] allergens, string[] dislikes) =>
        new { version, diets, allergens, dislikes, skillLevel = "advanced", unitSystem = "metric", householdSize = 3 };

    [Fact]
    public async Task A_person_saves_and_reads_back_their_own_preferences()
    {
        using var user = api.AsUser(await ConfirmedAccountAsync());

        using var before = await user.GetAsync(Route, Cancel);
        Assert.Equal(0, (await before.Content.ReadFromJsonAsync<PreferencesServiceModel>(Json, Cancel))!.Version);

        using var saved = await user.PutAsJsonAsync(Route, Body(0, ["vegan"], ["sesame", "milk"], ["olives"]), Cancel);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);

        using var after = await user.GetAsync(Route, Cancel);
        var read = (await after.Content.ReadFromJsonAsync<PreferencesServiceModel>(Json, Cancel))!;
        Assert.Equal((1, "vegan", "metric", 3), (read.Version, read.Diets.Single(), read.UnitSystem, read.HouseholdSize));
        Assert.Equal(["milk", "sesame"], read.Allergens);
    }

    [Fact]
    public async Task A_stale_save_is_a_409_whose_problem_says_to_read_again()
    {
        using var user = api.AsUser(await ConfirmedAccountAsync());
        using var first = await user.PutAsJsonAsync(Route, Body(0, [], [], []), Cancel);
        using var second = await user.PutAsJsonAsync(Route, Body(1, [], [], []), Cancel);

        using var stale = await user.PutAsJsonAsync(Route, Body(1, ["keto"], [], []), Cancel);

        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        using var problem = JsonDocument.Parse(await stale.Content.ReadAsStringAsync(Cancel));
        Assert.Equal(PreferencesErrorCodes.Stale, problem.RootElement.GetProperty("code").GetString());
        Assert.Equal("reread", problem.RootElement.GetProperty("retry").GetString());
    }

    [Fact]
    public async Task An_invalid_save_is_a_400_naming_the_field()
    {
        using var user = api.AsUser(await ConfirmedAccountAsync());

        using var refused = await user.PutAsJsonAsync(Route, new { version = 0, diets = Array.Empty<string>(), dislikes = Array.Empty<string>(), unitSystem = "us" }, Cancel);

        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        using var problem = JsonDocument.Parse(await refused.Content.ReadAsStringAsync(Cancel));
        Assert.Equal(PreferencesErrorCodes.Invalid, problem.RootElement.GetProperty("code").GetString());
        Assert.True(problem.RootElement.GetProperty("errors").TryGetProperty("allergens", out _));
    }

    [Fact]
    public async Task Diets_and_allergens_without_consent_are_refused_and_other_preferences_save()
    {
        using var user = api.AsUser(await api.ConfirmedAccountAsync());

        using var refused = await user.PutAsJsonAsync(Route, Body(0, [], ["peanuts"], []), Cancel);
        using var saved = await user.PutAsJsonAsync(Route, Body(0, [], [], ["olives"]), Cancel);

        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        using var problem = JsonDocument.Parse(await refused.Content.ReadAsStringAsync(Cancel));
        Assert.Equal(PreferencesErrorCodes.ConsentRequired, problem.RootElement.GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
    }

    [Fact]
    public async Task A_visitor_is_refused_and_a_service_is_not_a_person()
    {
        var accountId = await ConfirmedAccountAsync();
        using var anonymous = api.Anonymous();
        using var household = api.AsService("household", onBehalfOf: accountId);

        using var byVisitor = await anonymous.GetAsync(Route, Cancel);
        using var byService = await household.GetAsync(Route, Cancel);

        Assert.Equal(HttpStatusCode.Unauthorized, byVisitor.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, byService.StatusCode);
    }

    [Fact]
    public async Task Each_token_reads_and_saves_its_own_account_and_an_account_id_in_the_body_is_ignored()
    {
        var a = await ConfirmedAccountAsync();
        var b = await ConfirmedAccountAsync();
        using var asA = api.AsUser(a);
        using var asB = api.AsUser(b);

        // A names B in the body; the field is not part of the request and the session decides whose record this is.
        using var savedByA = await asA.PutAsJsonAsync(Route,
            new { accountId = b, version = 0, diets = Array.Empty<string>(), allergens = new[] { "peanuts" }, dislikes = Array.Empty<string>(), unitSystem = "us" }, Cancel);
        Assert.Equal(HttpStatusCode.OK, savedByA.StatusCode);

        using var readByB = await asB.GetAsync(Route, Cancel);
        var bBefore = (await readByB.Content.ReadFromJsonAsync<PreferencesServiceModel>(Json, Cancel))!;
        Assert.Equal(0, bBefore.Version);
        Assert.Empty(bBefore.Allergens);

        using var savedByB = await asB.PutAsJsonAsync(Route, Body(0, [], ["milk"], []), Cancel);
        Assert.Equal(HttpStatusCode.OK, savedByB.StatusCode);

        using var readByA = await asA.GetAsync(Route, Cancel);
        var aAfter = (await readByA.Content.ReadFromJsonAsync<PreferencesServiceModel>(Json, Cancel))!;
        Assert.Equal((1, "peanuts"), (aAfter.Version, aAfter.Allergens.Single()));
    }

    [Fact]
    public async Task A_token_for_an_account_that_no_longer_exists_is_answered_404()
    {
        using var ghost = api.AsUser(Guid.CreateVersion7());

        using var read = await ghost.GetAsync(Route, Cancel);
        using var saved = await ghost.PutAsJsonAsync(Route, Body(0, [], [], []), Cancel);

        Assert.Equal(HttpStatusCode.NotFound, read.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, saved.StatusCode);
        Assert.Contains(AccountErrorCodes.AccountNotFound, await saved.Content.ReadAsStringAsync(Cancel), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_choices_route_lists_every_answer_and_the_limits()
    {
        using var user = api.AsUser(await ConfirmedAccountAsync());

        using var answered = await user.GetAsync(Route + "/choices", Cancel);

        var choices = (await answered.Content.ReadFromJsonAsync<PreferenceChoicesServiceModel>(Json, Cancel))!;
        Assert.Equal(8, choices.Diets.Count);
        Assert.Equal(9, choices.Allergens.Count);
        Assert.Equal(PreferenceChoices.MaxDislikes, choices.MaxDislikes);
    }

    [Fact]
    public async Task No_diet_allergen_or_dislike_ever_reaches_a_log()
    {
        // Values no other line of this host would write: two rare keys, a dislike and an unknown allergen of this
        // test's own. They travel through a save, a read, a refused save and a stale one.
        var dislike = $"zz-dislike-{Guid.NewGuid():N}";
        var unknownAllergen = $"zz-allergen-{Guid.NewGuid():N}";
        string[] watched = [dislike, unknownAllergen, "crustacean-shellfish", "tree-nuts", "pescatarian"];

        using var user = api.AsUser(await ConfirmedAccountAsync());
        using var saved = await user.PutAsJsonAsync(Route, Body(0, ["pescatarian"], ["crustacean-shellfish", "tree-nuts"], [dislike]), Cancel);
        using var read = await user.GetAsync(Route, Cancel);
        using var refused = await user.PutAsJsonAsync(Route, Body(1, ["pescatarian"], [unknownAllergen], [dislike]), Cancel);
        using var stale = await user.PutAsJsonAsync(Route, Body(0, ["pescatarian"], ["tree-nuts"], [dislike]), Cancel);

        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        Assert.Contains(dislike, await read.Content.ReadAsStringAsync(Cancel), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);

        var logs = api.Logs.Entries;
        Assert.NotEmpty(logs);
        Assert.Contains(logs, entry => entry.Contains("Saved preferences", StringComparison.Ordinal));
        foreach (var value in watched)
        {
            Assert.DoesNotContain(logs, entry => entry.Contains(value, StringComparison.OrdinalIgnoreCase));
        }
    }
}
