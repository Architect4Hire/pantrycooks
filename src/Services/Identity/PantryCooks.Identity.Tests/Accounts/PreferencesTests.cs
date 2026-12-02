using PantryCooks.Identity.Domain.Managers.Accounts;
using PantryCooks.Identity.Domain.Managers.Preferences;
using PantryCooks.Identity.Tests.Support;

namespace PantryCooks.Identity.Tests.Accounts;

/// <summary>
/// The preferences record (AC-03): what a valid one is, what the defaults read as, that a term outside the
/// managed list is refused without being repeated, and that two accounts never see each other's.
/// </summary>
public sealed class PreferencesTests : IAsyncLifetime
{
    private IdentityHost host = null!;

    public async ValueTask InitializeAsync() => host = await IdentityHost.CreateAsync();

    public async ValueTask DisposeAsync() => await host.DisposeAsync();

    /// <summary>
    /// A well-formed save. The three lists default to empty rather than absent, because an absent list is
    /// refused: a test that means to leave one out passes <c>null</c> explicitly.
    /// </summary>
    private static SavePreferencesViewModel Save(
        IReadOnlyList<string>? diets = null,
        IReadOnlyList<string>? allergens = null,
        IReadOnlyList<string>? dislikes = null,
        string? units = "us",
        string? skill = "beginner",
        int? householdSize = null,
        string? store = null,
        string? version = null) =>
        new(diets ?? [], allergens ?? [], dislikes ?? [], units, skill, householdSize, store, version);

    /// <summary>A save with exactly the fields given and every other one absent, as a thin client might send.</summary>
    private static SavePreferencesViewModel Partial(
        IReadOnlyList<string>? diets = null,
        IReadOnlyList<string>? allergens = null,
        IReadOnlyList<string>? dislikes = null,
        string? units = null,
        string? skill = null,
        string? version = null) =>
        new(diets, allergens, dislikes, units, skill, null, null, version);

    [Fact]
    public async Task An_account_that_has_never_saved_reads_the_defaults_and_the_terms_it_may_pick_from()
    {
        var accountId = await host.ConfirmedAccountAsync("sam@example.com");

        var read = await host.ReadPreferencesAsync(accountId);

        Assert.True(read.Succeeded);
        var preferences = read.Value;
        Assert.Empty(preferences.Diets);
        Assert.Empty(preferences.Allergens);
        Assert.Empty(preferences.Dislikes);
        Assert.Equal("us", preferences.Units);
        Assert.Equal("beginner", preferences.Skill);
        Assert.Null(preferences.HouseholdSize);
        Assert.Null(preferences.DefaultStoreName);
        Assert.Equal(string.Empty, preferences.Version);
        Assert.Null(preferences.UpdatedAt);
        Assert.Equal(PreferenceVocabulary.Diets, preferences.Options.Diets);
        Assert.Equal(PreferenceVocabulary.Allergens, preferences.Options.Allergens);
    }

    [Fact]
    public async Task A_saved_record_is_what_is_read_back()
    {
        var accountId = await host.ConfirmedAccountAsync("sam@example.com");

        var saved = await host.SavePreferencesAsync(accountId, Save(
            diets: ["vegetarian", "gluten-free"],
            allergens: ["peanuts"],
            dislikes: ["coriander", "fennel"],
            units: "metric",
            skill: "confident",
            householdSize: 4,
            store: "Jewel-Osco"));

        Assert.True(saved.Succeeded);
        var read = await host.ReadPreferencesAsync(accountId);

        Assert.True(read.Succeeded);
        Assert.Equal(["vegetarian", "gluten-free"], read.Value.Diets);
        Assert.Equal(["peanuts"], read.Value.Allergens);
        Assert.Equal(["coriander", "fennel"], read.Value.Dislikes);
        Assert.Equal("metric", read.Value.Units);
        Assert.Equal("confident", read.Value.Skill);
        Assert.Equal(4, read.Value.HouseholdSize);
        Assert.Equal("Jewel-Osco", read.Value.DefaultStoreName);
        Assert.NotEqual(string.Empty, read.Value.Version);
        Assert.NotNull(read.Value.UpdatedAt);
    }

    [Fact]
    public async Task A_save_replaces_the_whole_record_rather_than_merging_into_it()
    {
        var accountId = await host.ConfirmedAccountAsync("sam@example.com");
        var first = await host.SavePreferencesAsync(accountId, Save(diets: ["vegan"], allergens: ["sesame"], householdSize: 2));
        Assert.True(first.Succeeded);

        var second = await host.SavePreferencesAsync(accountId, Save(version: first.Value.Version));

        Assert.True(second.Succeeded);
        Assert.Empty(second.Value.Diets);
        Assert.Empty(second.Value.Allergens);
        Assert.Null(second.Value.HouseholdSize);
    }

    [Theory]
    [InlineData("diets", "paleolithic")]
    [InlineData("allergens", "gluten")]
    public async Task A_term_outside_the_managed_list_is_refused_by_the_field_and_is_not_repeated_back(string field, string term)
    {
        var accountId = await host.ConfirmedAccountAsync("sam@example.com");

        var refused = string.Equals(field, "diets", StringComparison.Ordinal)
            ? await host.SavePreferencesAsync(accountId, Save(diets: [term]))
            : await host.SavePreferencesAsync(accountId, Save(allergens: [term]));

        Assert.False(refused.Succeeded);
        Assert.Equal(PreferencesErrorCodes.Invalid, refused.Error.Code);
        Assert.Contains(field, refused.Error.FieldErrors.Keys, StringComparer.Ordinal);

        // A term the person typed is their own diet or allergen: sensitive, so a refusal names the field, not
        // the value (NF-09).
        Assert.DoesNotContain(term, string.Join('|', refused.Error.FieldErrors.SelectMany(error => error.Value)), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(term, refused.Error.Message, StringComparison.OrdinalIgnoreCase);

        // Nothing was written.
        var read = await host.ReadPreferencesAsync(accountId);
        Assert.Equal(string.Empty, read.Value!.Version);
    }

    [Fact]
    public async Task A_term_sent_twice_is_kept_once_and_in_the_order_it_was_sent()
    {
        var accountId = await host.ConfirmedAccountAsync("sam@example.com");

        var saved = await host.SavePreferencesAsync(accountId, Save(
            diets: ["gluten-free", " vegan ", "gluten-free"],
            dislikes: ["Coriander", "coriander", "  "]));

        Assert.True(saved.Succeeded);
        Assert.Equal(["gluten-free", "vegan"], saved.Value.Diets);
        Assert.Equal(["Coriander"], saved.Value.Dislikes);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(21)]
    public async Task A_household_size_outside_the_range_is_refused(int size)
    {
        var accountId = await host.ConfirmedAccountAsync("sam@example.com");

        var refused = await host.SavePreferencesAsync(accountId, Save(householdSize: size));

        Assert.False(refused.Succeeded);
        Assert.Equal(PreferencesErrorCodes.Invalid, refused.Error.Code);
        Assert.Contains("householdSize", refused.Error.FieldErrors.Keys, StringComparer.Ordinal);
    }

    [Fact]
    public async Task Too_many_dislikes_a_line_too_long_and_a_store_name_too_long_are_each_refused()
    {
        var accountId = await host.ConfirmedAccountAsync("sam@example.com");

        var tooMany = await host.SavePreferencesAsync(accountId, Save(
            dislikes: [.. Enumerable.Range(0, PreferencePolicy.MaxDislikes + 1).Select(index => $"ingredient {index}")]));
        var tooLong = await host.SavePreferencesAsync(accountId, Save(
            dislikes: [new string('x', PreferencePolicy.DislikeMaxLength + 1)]));
        var storeTooLong = await host.SavePreferencesAsync(accountId, Save(
            store: new string('x', PreferencePolicy.StoreNameMaxLength + 1)));

        Assert.Contains("dislikes", tooMany.Error!.FieldErrors.Keys, StringComparer.Ordinal);
        Assert.Contains("dislikes", tooLong.Error!.FieldErrors.Keys, StringComparer.Ordinal);
        Assert.Contains("defaultStoreName", storeTooLong.Error!.FieldErrors.Keys, StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_unit_system_or_skill_level_that_is_not_one_of_the_listed_ones_is_refused()
    {
        var accountId = await host.ConfirmedAccountAsync("sam@example.com");

        var units = await host.SavePreferencesAsync(accountId, Save(units: "imperial"));
        var skill = await host.SavePreferencesAsync(accountId, Save(skill: "chef"));

        Assert.Contains("units", units.Error!.FieldErrors.Keys, StringComparer.Ordinal);
        Assert.Contains("skill", skill.Error!.FieldErrors.Keys, StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_save_against_a_version_that_is_no_longer_the_stored_one_is_refused_and_writes_nothing()
    {
        var accountId = await host.ConfirmedAccountAsync("sam@example.com");
        var first = await host.SavePreferencesAsync(accountId, Save(diets: ["vegan"]));
        var second = await host.SavePreferencesAsync(accountId, Save(diets: ["keto"], version: first.Value!.Version));
        Assert.True(second.Succeeded);

        // The first page is still holding the version it read.
        var stale = await host.SavePreferencesAsync(accountId, Save(diets: ["paleo"], version: first.Value.Version));

        Assert.False(stale.Succeeded);
        Assert.Equal(PreferencesErrorCodes.Conflict, stale.Error.Code);

        var read = await host.ReadPreferencesAsync(accountId);
        Assert.Equal(["keto"], read.Value!.Diets);
    }

    [Fact]
    public async Task A_first_save_that_carries_a_version_is_refused_as_stale()
    {
        var accountId = await host.ConfirmedAccountAsync("sam@example.com");

        var refused = await host.SavePreferencesAsync(accountId, Save(version: Guid.CreateVersion7().ToString("D")));

        Assert.False(refused.Succeeded);
        Assert.Equal(PreferencesErrorCodes.Conflict, refused.Error.Code);
    }

    [Fact]
    public async Task A_version_that_is_not_a_version_at_all_is_a_field_error()
    {
        var accountId = await host.ConfirmedAccountAsync("sam@example.com");

        var refused = await host.SavePreferencesAsync(accountId, Save(version: "the-last-one"));

        Assert.Equal(PreferencesErrorCodes.Invalid, refused.Error!.Code);
        Assert.Contains("version", refused.Error.FieldErrors.Keys, StringComparer.Ordinal);
    }

    [Fact]
    public async Task One_accounts_preferences_are_never_the_others()
    {
        var alex = await host.ConfirmedAccountAsync("alex@example.com");
        var blair = await host.ConfirmedAccountAsync("blair@example.com");

        var alexSaved = await host.SavePreferencesAsync(alex, Save(
            diets: ["vegan"], allergens: ["peanuts"], dislikes: ["okra"], units: "metric", householdSize: 1, store: "Alex's shop"));
        Assert.True(alexSaved.Succeeded);

        // Blair has saved nothing: Blair reads the defaults, not Alex's record.
        var blairRead = await host.ReadPreferencesAsync(blair);
        Assert.Empty(blairRead.Value!.Diets);
        Assert.Empty(blairRead.Value.Allergens);
        Assert.Empty(blairRead.Value.Dislikes);
        Assert.Equal("us", blairRead.Value.Units);
        Assert.Null(blairRead.Value.DefaultStoreName);

        // Blair saving does not touch Alex's record.
        Assert.True((await host.SavePreferencesAsync(blair, Save(diets: ["keto"], allergens: ["milk"]))).Succeeded);

        var alexRead = await host.ReadPreferencesAsync(alex);
        Assert.Equal(["vegan"], alexRead.Value!.Diets);
        Assert.Equal(["peanuts"], alexRead.Value.Allergens);
        Assert.Equal(["okra"], alexRead.Value.Dislikes);
        Assert.Equal("Alex's shop", alexRead.Value.DefaultStoreName);
    }

    [Fact]
    public async Task A_caller_that_is_not_a_signed_in_user_reads_and_saves_nothing()
    {
        var accountId = await host.ConfirmedAccountAsync("sam@example.com");
        Assert.True((await host.SavePreferencesAsync(accountId, Save(diets: ["vegan"]))).Succeeded);

        host.Caller.Anonymous();
        var anonymousRead = await host.Preferences(preferences => preferences.GetOwnPreferencesAsync(CancellationToken.None));

        host.Caller.Service("recipes", onBehalfOf: accountId);
        var serviceRead = await host.Preferences(preferences => preferences.GetOwnPreferencesAsync(CancellationToken.None));
        var serviceSave = await host.Preferences(preferences =>
            preferences.SaveOwnPreferencesAsync(Save(diets: ["keto"]), CancellationToken.None));

        Assert.Equal(AccountErrorCodes.AccountNotFound, anonymousRead.Error!.Code);
        Assert.Equal(AccountErrorCodes.AccountNotFound, serviceRead.Error!.Code);
        Assert.Equal(AccountErrorCodes.AccountNotFound, serviceSave.Error!.Code);
    }

    [Theory]
    [InlineData("diets")]
    [InlineData("allergens")]
    [InlineData("dislikes")]
    [InlineData("units")]
    [InlineData("skill")]
    public async Task A_save_that_leaves_a_part_of_the_record_out_is_refused_and_changes_nothing(string missing)
    {
        // A PUT replaces. A list left out must not read as "none": that would let a client clear an account's
        // allergens by omission, which is allergen absence inferred from missing data
        // (.claude/rules/recipes.md, "Diet, allergens, nutrition").
        var accountId = await host.ConfirmedAccountAsync("sam@example.com");
        var first = await host.SavePreferencesAsync(accountId, Save(
            diets: ["vegan"], allergens: ["peanuts"], dislikes: ["okra"], units: "metric", skill: "confident"));
        Assert.True(first.Succeeded);

        var input = Partial(
            diets: missing == "diets" ? null : ["vegan"],
            allergens: missing == "allergens" ? null : ["peanuts"],
            dislikes: missing == "dislikes" ? null : ["okra"],
            units: missing == "units" ? null : "metric",
            skill: missing == "skill" ? null : "confident",
            version: first.Value.Version);

        var refused = await host.SavePreferencesAsync(accountId, input);

        Assert.False(refused.Succeeded);
        Assert.Equal(PreferencesErrorCodes.Invalid, refused.Error.Code);
        Assert.Contains(missing, refused.Error.FieldErrors.Keys, StringComparer.Ordinal);

        // The record is exactly as it was.
        var read = await host.ReadPreferencesAsync(accountId);
        Assert.Equal(["vegan"], read.Value!.Diets);
        Assert.Equal(["peanuts"], read.Value.Allergens);
        Assert.Equal(["okra"], read.Value.Dislikes);
        Assert.Equal("metric", read.Value.Units);
        Assert.Equal(first.Value.Version, read.Value.Version);
    }

    [Fact]
    public async Task An_empty_list_is_accepted_and_means_none()
    {
        // The other half of the rule above: absence has to be stated, and stating it works.
        var accountId = await host.ConfirmedAccountAsync("sam@example.com");
        var first = await host.SavePreferencesAsync(accountId, Save(allergens: ["peanuts"]));
        Assert.True(first.Succeeded);

        var cleared = await host.SavePreferencesAsync(accountId, Save(allergens: [], version: first.Value.Version));

        Assert.True(cleared.Succeeded);
        Assert.Empty(cleared.Value.Allergens);
    }

    [Fact]
    public async Task Saving_preferences_publishes_no_event()
    {
        // .claude/rules/services.md names AccountPreferencesChanged among Identity's events, but there is no
        // consumer and therefore no topic yet (PC-18). When there is one, the event carries the units, the skill
        // level and the household size and no diet, allergen or dislike (.claude/rules/tenancy.md).
        var accountId = await host.ConfirmedAccountAsync("sam@example.com");

        Assert.True((await host.SavePreferencesAsync(accountId, Save(diets: ["vegan"], allergens: ["milk"]))).Succeeded);

        Assert.Empty(await host.Host.OutboxAsync());
    }

    [Fact]
    public async Task A_session_whose_account_is_gone_reads_and_saves_nothing()
    {
        var read = await host.ReadPreferencesAsync(Guid.CreateVersion7());
        var saved = await host.SavePreferencesAsync(Guid.CreateVersion7(), Save(diets: ["vegan"]));

        Assert.Equal(AccountErrorCodes.AccountNotFound, read.Error!.Code);
        Assert.Equal(AccountErrorCodes.AccountNotFound, saved.Error!.Code);
    }
}
