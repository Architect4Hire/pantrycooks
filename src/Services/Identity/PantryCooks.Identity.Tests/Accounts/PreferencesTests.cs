using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Identity.Domain;
using PantryCooks.Identity.Domain.Business;
using PantryCooks.Identity.Domain.Data;
using PantryCooks.Identity.Domain.Managers.Accounts;
using PantryCooks.Identity.Domain.Managers.Consent;
using PantryCooks.Identity.Domain.Managers.Preferences;
using PantryCooks.Identity.Tests.Support;

namespace PantryCooks.Identity.Tests.Accounts;

/// <summary>
/// An account's preferences (AC-03), through the facade on a real relational database: what a valid save is, that
/// nothing is cleared by omission, and that a save made from an old read is refused.
/// </summary>
public sealed class PreferencesTests : IAsyncLifetime
{
    private IdentityHost identity = null!;

    public async ValueTask InitializeAsync() => identity = await IdentityHost.CreateAsync();

    public ValueTask DisposeAsync() => identity.DisposeAsync();

    internal static SavePreferencesViewModel Save(
        int version = 0,
        string?[]? diets = null,
        string?[]? allergens = null,
        string?[]? dislikes = null,
        string? skillLevel = "intermediate",
        string? unitSystem = "us",
        int? householdSize = 2) =>
        new(version, diets ?? ["vegetarian"], allergens ?? ["peanuts"], dislikes ?? ["cilantro"], skillLevel, unitSystem, householdSize);

    private Task<OperationResult<PreferencesServiceModel>> GetAsync() =>
        identity.Preferences(preferences => preferences.GetOwnAsync(CancellationToken.None));

    private Task<OperationResult<PreferencesServiceModel>> SaveAsync(SavePreferencesViewModel input) =>
        identity.Preferences(preferences => preferences.SaveOwnAsync(input, CancellationToken.None));

    private async Task SignedInAsync()
    {
        var accountId = await identity.ConfirmedAccountAsync("sam@example.com");
        await identity.SignedInAgreeingAsync(accountId);
    }

    [Fact]
    public async Task An_account_that_has_saved_nothing_reads_version_0_and_the_defaults()
    {
        await SignedInAsync();

        var read = (await GetAsync()).Value!;

        Assert.Equal((0, null, "us", (int?)null), (read.Version, read.SkillLevel, read.UnitSystem, read.HouseholdSize));
        Assert.Empty(read.Diets);
        Assert.Empty(read.Allergens);
        Assert.Empty(read.Dislikes);
    }

    [Fact]
    public async Task A_save_is_read_back_with_known_keys_once_each_in_the_lists_own_order()
    {
        await SignedInAsync();

        var saved = await SaveAsync(Save(
            diets: ["vegan", " vegetarian ", "vegan"],
            allergens: ["sesame", "milk", "sesame"],
            dislikes: ["  Cilantro ", "olives", "cilantro"],
            skillLevel: "beginner",
            unitSystem: "metric",
            householdSize: 4));

        Assert.True(saved.Succeeded);
        var read = (await GetAsync()).Value!;
        Assert.Equal(1, read.Version);
        Assert.Equal(["vegetarian", "vegan"], read.Diets);
        Assert.Equal(["milk", "sesame"], read.Allergens);
        Assert.Equal(["Cilantro", "olives"], read.Dislikes);
        Assert.Equal(("beginner", "metric", 4), (read.SkillLevel, read.UnitSystem, read.HouseholdSize));
    }

    [Fact]
    public async Task Each_save_moves_the_version_on_and_empty_lists_clear_what_was_chosen()
    {
        await SignedInAsync();
        await SaveAsync(Save());

        var second = await SaveAsync(Save(version: 1, diets: [], allergens: [], dislikes: [], skillLevel: null, householdSize: null));

        Assert.Equal(2, second.Value!.Version);
        var read = (await GetAsync()).Value!;
        Assert.Empty(read.Diets);
        Assert.Empty(read.Allergens);
        Assert.Empty(read.Dislikes);
        Assert.Null(read.SkillLevel);
        Assert.Null(read.HouseholdSize);
    }

    [Fact]
    public async Task A_list_left_out_is_refused_and_never_read_as_none()
    {
        await SignedInAsync();
        await SaveAsync(Save(allergens: ["peanuts"]));

        var refused = await SaveAsync(new SavePreferencesViewModel(1, ["vegetarian"], null, null, null, "us", null));

        Assert.Equal(PreferencesErrorCodes.Invalid, refused.Error!.Code);
        Assert.Contains("allergens", refused.Error.FieldErrors.Keys);
        Assert.Contains("dislikes", refused.Error.FieldErrors.Keys);
        Assert.Equal(["peanuts"], (await GetAsync()).Value!.Allergens);
    }

    [Theory]
    [InlineData("diets")]
    [InlineData("allergens")]
    [InlineData("skillLevel")]
    [InlineData("unitSystem")]
    [InlineData("householdSize")]
    [InlineData("version")]
    public async Task An_answer_that_is_not_on_the_list_is_refused_on_its_field_and_nothing_is_saved(string field)
    {
        await SignedInAsync();
        var input = field switch
        {
            "diets" => Save(diets: ["carnivore"]),
            "allergens" => Save(allergens: ["peanut"]),
            "skillLevel" => Save(skillLevel: "chef"),
            "unitSystem" => Save(unitSystem: "imperial"),
            "householdSize" => Save(householdSize: 13),
            _ => new SavePreferencesViewModel(null, [], [], [], null, "us", null),
        };

        var refused = await SaveAsync(input);

        Assert.Equal(PreferencesErrorCodes.Invalid, refused.Error!.Code);
        Assert.Equal([field], refused.Error.FieldErrors.Keys);
        Assert.Equal(0, (await GetAsync()).Value!.Version);
    }

    [Theory]
    [InlineData("   ")]
    [InlineData("a‮b")]
    [InlineData("zero​width")]
    [InlineData("line\nbreak")]
    public async Task A_dislike_that_is_empty_or_carries_control_or_format_characters_is_refused(string dislike)
    {
        await SignedInAsync();

        var refused = await SaveAsync(Save(dislikes: [dislike]));

        Assert.Equal(["dislikes"], refused.Error!.FieldErrors.Keys);
    }

    [Fact]
    public async Task Dislikes_are_held_to_their_count_and_length()
    {
        await SignedInAsync();

        var tooMany = await SaveAsync(Save(dislikes: [.. Enumerable.Range(1, PreferenceChoices.MaxDislikes + 1).Select(n => $"thing {n}")]));
        var tooLong = await SaveAsync(Save(dislikes: [new string('a', PreferenceChoices.DislikeMaxLength + 1)]));
        var justFits = await SaveAsync(Save(dislikes: [.. Enumerable.Range(1, PreferenceChoices.MaxDislikes).Select(n => $"thing {n}")]));

        Assert.Equal(["dislikes"], tooMany.Error!.FieldErrors.Keys);
        Assert.Equal(["dislikes"], tooLong.Error!.FieldErrors.Keys);
        Assert.True(justFits.Succeeded);
    }

    [Fact]
    public async Task A_refusal_names_the_field_and_never_echoes_what_was_sent()
    {
        await SignedInAsync();

        var refused = await SaveAsync(Save(allergens: ["zz-secret-allergen"], dislikes: [new string('q', 61)]));

        var said = string.Join(' ', refused.Error!.FieldErrors.SelectMany(field => field.Value).Append(refused.Error.Message));
        Assert.DoesNotContain("zz-secret-allergen", said, StringComparison.Ordinal);
        Assert.DoesNotContain("qqqq", said, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_save_made_from_an_old_read_is_refused_as_stale_and_writes_nothing()
    {
        await SignedInAsync();
        await SaveAsync(Save(diets: ["vegan"]));
        await SaveAsync(Save(version: 1, diets: ["keto"]));

        var stale = await SaveAsync(Save(version: 1, diets: ["paleo"]));

        Assert.Equal(PreferencesErrorCodes.Stale, stale.Error!.Code);
        Assert.Equal(409, ProblemResults.StatusFor(PreferencesErrorCodes.Stale));
        var read = (await GetAsync()).Value!;
        Assert.Equal((2, "keto"), (read.Version, read.Diets.Single()));
    }

    [Fact]
    public async Task A_first_save_that_claims_a_version_is_stale()
    {
        await SignedInAsync();

        Assert.Equal(PreferencesErrorCodes.Stale, (await SaveAsync(Save(version: 3))).Error!.Code);
    }

    [Fact]
    public async Task Without_a_signed_in_person_there_are_no_preferences_to_read_or_save()
    {
        await identity.ConfirmedAccountAsync("sam@example.com");

        identity.Caller.Anonymous();
        Assert.Equal(AccountErrorCodes.AccountNotFound, (await GetAsync()).Error!.Code);
        Assert.Equal(AccountErrorCodes.AccountNotFound, (await SaveAsync(Save())).Error!.Code);

        identity.Caller.Service("household", onBehalfOf: Guid.NewGuid());
        Assert.Equal(AccountErrorCodes.AccountNotFound, (await GetAsync()).Error!.Code);
    }

    [Fact]
    public async Task A_service_acting_for_a_real_account_can_neither_read_nor_change_its_preferences()
    {
        var accountId = await identity.ConfirmedAccountAsync("sam@example.com");
        await identity.SignedInAgreeingAsync(accountId);
        await SaveAsync(Save(allergens: ["peanuts"]));

        // The query filter would admit this account; the facade's user-token gate is what refuses the service.
        identity.Caller.Service("household", onBehalfOf: accountId);
        var read = await GetAsync();
        var changed = await SaveAsync(Save(version: 1, allergens: []));

        Assert.Equal(AccountErrorCodes.AccountNotFound, read.Error!.Code);
        Assert.Equal(AccountErrorCodes.AccountNotFound, changed.Error!.Code);
        identity.Caller.SignedIn(accountId);
        Assert.Equal(["peanuts"], (await GetAsync()).Value!.Allergens);
    }

    [Fact]
    public async Task Deleting_the_account_deletes_its_preferences()
    {
        var accountId = await identity.ConfirmedAccountAsync("sam@example.com");
        await identity.SignedInAgreeingAsync(accountId);
        await SaveAsync(Save());

        await identity.Host.InScopeAsync(async provider =>
        {
            var users = provider.GetRequiredService<UserManager<Account>>();
            Assert.True((await users.DeleteAsync((await users.FindByIdAsync(accountId.ToString()))!)).Succeeded);
        });

        Assert.Equal(0, await identity.Host.QueryAsync(context => context.AccountPreferences.CountAsync()));
        Assert.Equal(AccountErrorCodes.AccountNotFound, (await GetAsync()).Error!.Code);
    }

    [Fact]
    public async Task A_session_for_an_account_that_no_longer_exists_is_answered_not_found()
    {
        identity.Caller.SignedIn(Guid.CreateVersion7(identity.Host.Clock.UtcNow));

        Assert.Equal(AccountErrorCodes.AccountNotFound, (await GetAsync()).Error!.Code);
        Assert.Equal(AccountErrorCodes.AccountNotFound, (await SaveAsync(Save())).Error!.Code);
    }

    [Fact]
    public async Task Diets_and_allergens_are_refused_without_consent_and_the_rest_saves()
    {
        identity.Caller.SignedIn(await identity.ConfirmedAccountAsync("sam@example.com"));

        var withAllergen = await SaveAsync(Save(diets: [], allergens: ["peanuts"]));
        var withDiet = await SaveAsync(Save(diets: ["vegan"], allergens: []));
        var withNeither = await SaveAsync(Save(diets: [], allergens: [], dislikes: ["olives"]));

        Assert.Equal(PreferencesErrorCodes.ConsentRequired, withAllergen.Error!.Code);
        Assert.Equal(PreferencesErrorCodes.ConsentRequired, withDiet.Error!.Code);
        Assert.True(withNeither.Succeeded);
        var read = (await GetAsync()).Value!;
        Assert.Equal((1, "olives"), (read.Version, read.Dislikes.Single()));
        Assert.Empty(read.Allergens);
    }

    [Fact]
    public async Task A_refusal_or_an_answer_to_older_wording_is_not_consent()
    {
        var accountId = await identity.ConfirmedAccountAsync("sam@example.com");
        identity.Caller.SignedIn(accountId);
        await identity.DecideAsync(ConsentPurposes.SensitivePreferences, false);
        Assert.Equal(PreferencesErrorCodes.ConsentRequired, (await SaveAsync(Save())).Error!.Code);

        // A yes given to a version of the wording that is no longer current.
        await identity.Host.InScopeAsync(async provider =>
        {
            var context = provider.GetRequiredService<IdentityDbContext>();
            context.ConsentRecords.Add(new ConsentRecord
            {
                AccountId = accountId,
                Purpose = ConsentPurposes.SensitivePreferences,
                Version = 0,
                Granted = true,
                Source = ConsentPurposes.FromPreferences,
                RecordedAt = identity.Host.Clock.UtcNow,
            });
            await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        });

        Assert.Equal(PreferencesErrorCodes.ConsentRequired, (await SaveAsync(Save())).Error!.Code);
    }

    [Fact]
    public async Task Withdrawing_consent_erases_diets_and_allergens_and_keeps_the_rest()
    {
        await SignedInAsync();
        await SaveAsync(Save(diets: ["vegan"], allergens: ["sesame"], dislikes: ["olives"]));

        Assert.True((await identity.DecideAsync(ConsentPurposes.SensitivePreferences, false)).Succeeded);

        var read = (await GetAsync()).Value!;
        Assert.Empty(read.Diets);
        Assert.Empty(read.Allergens);
        Assert.Equal((2, "olives", "intermediate"), (read.Version, read.Dislikes.Single(), read.SkillLevel));

        // Without consent they cannot be saved again; with it again, a page still holding version 1 cannot put them back.
        Assert.Equal(PreferencesErrorCodes.ConsentRequired, (await SaveAsync(Save(version: 2))).Error!.Code);
        await identity.DecideAsync(ConsentPurposes.SensitivePreferences, true);
        Assert.Equal(PreferencesErrorCodes.Stale, (await SaveAsync(Save(version: 1))).Error!.Code);
    }

    [Fact]
    public async Task A_save_that_read_the_consent_before_a_withdrawal_is_stale_whichever_commits_first()
    {
        // Nothing saved yet, so the withdrawal has nothing to clear; it still moves the version on, so the save that
        // checked the consent before it cannot then write diets or allergens.
        await SignedInAsync();
        Assert.Equal(0, (await GetAsync()).Value!.Version);

        await identity.DecideAsync(ConsentPurposes.SensitivePreferences, false);
        var afterWithdrawal = (await GetAsync()).Value!;
        await identity.DecideAsync(ConsentPurposes.SensitivePreferences, true);

        Assert.Equal(1, afterWithdrawal.Version);
        Assert.Empty(afterWithdrawal.Allergens);
        Assert.Equal(PreferencesErrorCodes.Stale, (await SaveAsync(Save(version: 0))).Error!.Code);
    }

    [Fact]
    public async Task The_choices_are_the_stable_keys_with_their_labels_and_limits()
    {
        var choices = await identity.Preferences(preferences => Task.FromResult(preferences.Choices()));

        Assert.Equal(9, choices.Allergens.Count);
        Assert.Contains(new PreferenceChoiceServiceModel("sesame", "Sesame"), choices.Allergens);
        Assert.Equal(["us", "metric"], choices.UnitSystems.Select(choice => choice.Key));
        Assert.Equal((30, 60, 1, 12), (choices.MaxDislikes, choices.DislikeMaxLength, choices.MinHouseholdSize, choices.MaxHouseholdSize));
    }
}

/// <summary>
/// Two accounts (<c>.claude/rules/tenancy.md</c>, "Required tests"): each reads and saves only its own preferences,
/// and the account query filter keeps one account's row from every read made for the other.
/// </summary>
public sealed class TwoAccountPreferencesTests : IAsyncLifetime
{
    private IdentityHost identity = null!;

    public async ValueTask InitializeAsync() => identity = await IdentityHost.CreateAsync();

    public ValueTask DisposeAsync() => identity.DisposeAsync();

    private Task<OperationResult<PreferencesServiceModel>> SaveAsync(SavePreferencesViewModel input) =>
        identity.Preferences(preferences => preferences.SaveOwnAsync(input, CancellationToken.None));

    private Task<OperationResult<PreferencesServiceModel>> GetAsync() =>
        identity.Preferences(preferences => preferences.GetOwnAsync(CancellationToken.None));

    [Fact]
    public async Task Each_account_reads_and_saves_only_its_own()
    {
        var a = await identity.ConfirmedAccountAsync("a@example.com");
        var b = await identity.ConfirmedAccountAsync("b@example.com");

        await identity.SignedInAgreeingAsync(a);
        Assert.True((await SaveAsync(PreferencesTests.Save(allergens: ["peanuts"], dislikes: ["olives"]))).Succeeded);

        await identity.SignedInAgreeingAsync(b);
        var readByB = (await GetAsync()).Value!;
        Assert.Equal(0, readByB.Version);
        Assert.Empty(readByB.Allergens);

        // B's first save is version 0 of B's own record, not a stale write over A's.
        Assert.True((await SaveAsync(PreferencesTests.Save(allergens: ["milk"], dislikes: []))).Succeeded);

        identity.Caller.SignedIn(a);
        var readByA = (await GetAsync()).Value!;
        Assert.Equal((1, "peanuts", "olives"), (readByA.Version, readByA.Allergens.Single(), readByA.Dislikes.Single()));
    }

    [Fact]
    public async Task The_query_filter_hides_every_other_accounts_row_and_shows_none_without_a_session()
    {
        var a = await identity.ConfirmedAccountAsync("a@example.com");
        var b = await identity.ConfirmedAccountAsync("b@example.com");
        await identity.SignedInAgreeingAsync(a);
        await SaveAsync(PreferencesTests.Save());
        await identity.SignedInAgreeingAsync(b);
        await SaveAsync(PreferencesTests.Save());

        identity.Caller.SignedIn(a);
        var seenByA = await identity.Host.QueryAsync(context => context.AccountPreferences.Select(row => row.AccountId).ToListAsync());
        var askedForBByA = await identity.Host.QueryAsync(context => context.AccountPreferences.AnyAsync(row => row.AccountId == b));
        identity.Caller.Anonymous();
        var seenWithoutSession = await identity.Host.QueryAsync(context => context.AccountPreferences.CountAsync());

        Assert.Equal([a], seenByA);
        Assert.False(askedForBByA);
        Assert.Equal(0, seenWithoutSession);
    }

    [Fact]
    public async Task One_context_follows_its_caller_from_query_to_query()
    {
        var a = await identity.ConfirmedAccountAsync("a@example.com");
        var b = await identity.ConfirmedAccountAsync("b@example.com");
        await identity.SignedInAgreeingAsync(a);
        await SaveAsync(PreferencesTests.Save());
        await identity.SignedInAgreeingAsync(b);
        await SaveAsync(PreferencesTests.Save());

        var seen = await identity.Host.InScopeAsync(async provider =>
        {
            var context = provider.GetRequiredService<IdentityDbContext>();
            identity.Caller.SignedIn(a);
            var asA = await context.AccountPreferences.Select(row => row.AccountId).SingleAsync();
            identity.Caller.SignedIn(b);
            var asB = await context.AccountPreferences.Select(row => row.AccountId).SingleAsync();
            return (asA, asB);
        });

        Assert.Equal((a, b), seen);
    }

    [Fact]
    public async Task The_context_refuses_to_write_another_accounts_row_or_any_row_without_a_caller()
    {
        var a = await identity.ConfirmedAccountAsync("a@example.com");
        var b = await identity.ConfirmedAccountAsync("b@example.com");

        async Task<Exception?> WriteAsync(Guid owner) =>
            await Record.ExceptionAsync(() => identity.Host.InScopeAsync(async provider =>
            {
                var context = provider.GetRequiredService<IdentityDbContext>();
                context.AccountPreferences.Add(new AccountPreferences { AccountId = owner, UpdatedAt = identity.Host.Clock.UtcNow });
                return await context.SaveChangesAsync(TestContext.Current.CancellationToken);
            }));

        identity.Caller.SignedIn(a);
        Assert.IsType<InvalidOperationException>(await WriteAsync(b));
        identity.Caller.Anonymous();
        Assert.IsType<InvalidOperationException>(await WriteAsync(a));

        identity.Caller.SignedIn(b);
        Assert.Equal(0, await identity.Host.QueryAsync(context => context.AccountPreferences.CountAsync()));
        identity.Caller.SignedIn(a);
        Assert.Equal(0, await identity.Host.QueryAsync(context => context.AccountPreferences.CountAsync()));
    }
}

/// <summary>
/// How Business answers what the data layer reports, for the two outcomes a test host cannot provoke on demand: a
/// first save that lost the insert race, and an account erased while its save was under way.
/// </summary>
public sealed class PreferencesSaveOutcomeTests
{
    private sealed class ReportingDataLayer(PreferencesSaveStatus status) : IPreferencesDataLayer
    {
        public bool Saved { get; private set; }

        public Task<PreferencesRecord?> FindAsync(Guid accountId, CancellationToken cancellationToken) =>
            Task.FromResult<PreferencesRecord?>(null);

        public Task<bool> AccountExistsAsync(Guid accountId, CancellationToken cancellationToken) => Task.FromResult(true);

        public Task<ConsentDecisionRecord?> SensitiveConsentAsync(Guid accountId, CancellationToken cancellationToken) =>
            Task.FromResult<ConsentDecisionRecord?>(new(ConsentPurposes.SensitivePreferences, 1, true, ConsentPurposes.FromPreferences, DateTimeOffset.UnixEpoch));

        public Task<PreferencesSaveStatus> SaveAsync(
            PreferencesRecord preferences, int expectedVersion, DateTimeOffset now, CancellationToken cancellationToken)
        {
            Saved = true;
            return Task.FromResult(status);
        }
    }

    [Theory]
    [InlineData(false, PreferencesErrorCodes.Stale)]
    [InlineData(true, AccountErrorCodes.AccountNotFound)]
    public async Task A_save_the_data_layer_could_not_make_is_answered_with_its_own_code(bool accountGone, string code)
    {
        var data = new ReportingDataLayer(accountGone ? PreferencesSaveStatus.AccountGone : PreferencesSaveStatus.Stale);
        var business = new PreferencesBusiness(data, new TestClock(), NullLogger<PreferencesBusiness>.Instance);

        var answered = await business.SaveAsync(Guid.NewGuid(), PreferencesTests.Save(), CancellationToken.None);

        Assert.True(data.Saved);
        Assert.Equal(code, answered.Error!.Code);
    }
}
