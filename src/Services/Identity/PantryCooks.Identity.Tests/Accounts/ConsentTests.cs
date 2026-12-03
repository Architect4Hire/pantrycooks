using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Identity.Domain;
using PantryCooks.Identity.Domain.Managers.Accounts;
using PantryCooks.Identity.Domain.Managers.Consent;
using PantryCooks.Identity.Tests.Support;

namespace PantryCooks.Identity.Tests.Accounts;

/// <summary>
/// The consent record (RP.0.8, NF-09), through the facade on a real relational database: what is asked, what an
/// account has answered, and that a decision is recorded only as the person made it, to the words they saw.
/// </summary>
public sealed class ConsentTests : IAsyncLifetime
{
    private IdentityHost identity = null!;

    public async ValueTask InitializeAsync() => identity = await IdentityHost.CreateAsync();

    public ValueTask DisposeAsync() => identity.DisposeAsync();

    private Task<OperationResult<ConsentServiceModel>> GetAsync() =>
        identity.Consent(consent => consent.GetOwnAsync(CancellationToken.None));

    private Task<OperationResult<ConsentServiceModel>> RecordAsync(string? source, params ConsentDecisionViewModel?[]? decisions) =>
        identity.Consent(consent => consent.RecordOwnAsync(new RecordConsentViewModel(source, decisions), CancellationToken.None));

    private static ConsentDecisionViewModel Decision(string purpose, bool granted, int? version = null) =>
        new(purpose, version ?? ConsentPurposes.Find(purpose)!.Version, granted);

    private Task<int> RecordCountAsync() => identity.Host.QueryAsync(context => context.ConsentRecords.CountAsync());

    private async Task<Guid> SignedInAsync(string email = "sam@example.com")
    {
        var accountId = await identity.ConfirmedAccountAsync(email);
        identity.Caller.SignedIn(accountId);
        return accountId;
    }

    private static ConsentStateServiceModel StateOf(ConsentServiceModel consent, string purpose) =>
        consent.Purposes.Single(state => state.Purpose == purpose);

    [Fact]
    public async Task The_policy_names_each_purpose_with_its_wording_version_and_where_it_is_asked()
    {
        var policy = await identity.Consent(consent => Task.FromResult(consent.Policy()));

        Assert.Equal(
            [(ConsentPurposes.Analytics, ConsentPurposes.AskedByBanner), (ConsentPurposes.SensitivePreferences, ConsentPurposes.AskedByPreferences)],
            policy.Purposes.Select(purpose => (purpose.Key, purpose.AskedBy)));
        Assert.All(policy.Purposes, purpose =>
        {
            Assert.Equal(1, purpose.Version);
            Assert.False(string.IsNullOrWhiteSpace(purpose.Label));
            Assert.False(string.IsNullOrWhiteSpace(purpose.Description));
        });
    }

    [Fact]
    public async Task A_new_account_has_answered_nothing()
    {
        await SignedInAsync();

        var consent = (await GetAsync()).Value!;

        Assert.All(consent.Purposes, state => Assert.Equal((ConsentStates.Unset, (DateTimeOffset?)null), (state.State, state.DecidedAt)));
    }

    [Fact]
    public async Task Each_decision_is_recorded_and_the_latest_one_is_the_answer()
    {
        await SignedInAsync();
        var first = identity.Host.Clock.UtcNow;

        await RecordAsync(ConsentPurposes.FromBanner, Decision(ConsentPurposes.Analytics, true), Decision(ConsentPurposes.SensitivePreferences, false));
        identity.Host.Clock.Advance(TimeSpan.FromDays(2));
        var answered = (await RecordAsync(ConsentPurposes.FromSettings, Decision(ConsentPurposes.Analytics, false))).Value!;

        Assert.Equal((ConsentStates.Denied, first.AddDays(2)), (StateOf(answered, ConsentPurposes.Analytics).State, StateOf(answered, ConsentPurposes.Analytics).DecidedAt!.Value));
        Assert.Equal((ConsentStates.Denied, first), (StateOf(answered, ConsentPurposes.SensitivePreferences).State, StateOf(answered, ConsentPurposes.SensitivePreferences).DecidedAt!.Value));

        // Append-only: the earlier yes is still on the record, with where it was given.
        var history = await identity.Host.QueryAsync(context => context.ConsentRecords.OrderBy(row => row.Id)
            .Select(row => new { row.Purpose, row.Granted, row.Source }).ToListAsync());
        Assert.Equal(3, history.Count);
        Assert.Equal((ConsentPurposes.Analytics, true, ConsentPurposes.FromBanner), (history[0].Purpose, history[0].Granted, history[0].Source));
    }

    [Fact]
    public async Task Saying_again_what_is_already_the_answer_adds_nothing_to_the_record()
    {
        await SignedInAsync();
        await RecordAsync(ConsentPurposes.FromBanner, Decision(ConsentPurposes.Analytics, true));

        var again = await RecordAsync(ConsentPurposes.FromVisit, Decision(ConsentPurposes.Analytics, true));

        Assert.True(again.Succeeded);
        Assert.Equal(1, await RecordCountAsync());
    }

    [Fact]
    public async Task A_decision_to_older_wording_is_refused_and_nothing_is_recorded()
    {
        await SignedInAsync();

        var outdated = await RecordAsync(ConsentPurposes.FromBanner,
            Decision(ConsentPurposes.SensitivePreferences, false), Decision(ConsentPurposes.Analytics, true, version: 0));

        Assert.Equal(ConsentErrorCodes.Outdated, outdated.Error!.Code);
        Assert.Equal((409, ProblemRetry.Reread), (ProblemResults.StatusFor(outdated.Error.Code), ProblemResults.RetryFor(outdated.Error.Code, 409)));
        Assert.Equal(0, await RecordCountAsync());
    }

    [Fact]
    public async Task An_answer_to_a_wording_that_has_since_changed_reads_as_unset()
    {
        var accountId = await SignedInAsync();
        await identity.Host.InScopeAsync(async provider =>
        {
            var context = provider.GetRequiredService<IdentityDbContext>();
            context.ConsentRecords.Add(new ConsentRecord
            {
                AccountId = accountId,
                Purpose = ConsentPurposes.Analytics,
                Version = 0,
                Granted = true,
                Source = ConsentPurposes.FromBanner,
                RecordedAt = identity.Host.Clock.UtcNow,
            });
            await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        });

        Assert.Equal(ConsentStates.Unset, StateOf((await GetAsync()).Value!, ConsentPurposes.Analytics).State);
    }

    public static TheoryData<string?, ConsentDecisionViewModel?[]?, string> Malformed => new()
    {
        { "kiosk", [Decision(ConsentPurposes.Analytics, true)], "source" },
        { null, [Decision(ConsentPurposes.Analytics, true)], "source" },
        { ConsentPurposes.FromBanner, [], "decisions" },
        { ConsentPurposes.FromBanner, null, "decisions" },
        { ConsentPurposes.FromBanner, [new ConsentDecisionViewModel("cookies", 1, true)], "decisions" },
        { ConsentPurposes.FromBanner, [new ConsentDecisionViewModel(ConsentPurposes.Analytics, 1, null)], "decisions" },
        { ConsentPurposes.FromBanner, [new ConsentDecisionViewModel(ConsentPurposes.Analytics, null, true)], "decisions" },
        { ConsentPurposes.FromBanner, [null], "decisions" },
        { ConsentPurposes.FromBanner, [Decision(ConsentPurposes.Analytics, true), Decision(ConsentPurposes.Analytics, false)], "decisions" },
    };

    [Theory]
    [MemberData(nameof(Malformed))]
    public async Task A_malformed_decision_is_refused_on_its_field(string? source, ConsentDecisionViewModel?[]? decisions, string field)
    {
        await SignedInAsync();

        var refused = await RecordAsync(source, decisions);

        Assert.Equal(ConsentErrorCodes.Invalid, refused.Error!.Code);
        Assert.Equal([field], refused.Error.FieldErrors.Keys);
        Assert.Equal(0, await RecordCountAsync());
    }

    [Fact]
    public async Task Without_a_signed_in_person_there_is_nothing_to_read_or_record()
    {
        var accountId = await identity.ConfirmedAccountAsync("sam@example.com");

        identity.Caller.Anonymous();
        Assert.Equal(AccountErrorCodes.AccountNotFound, (await GetAsync()).Error!.Code);

        // A service acting for a real account is not the person consenting.
        identity.Caller.Service("household", onBehalfOf: accountId);
        Assert.Equal(AccountErrorCodes.AccountNotFound,
            (await RecordAsync(ConsentPurposes.FromSettings, Decision(ConsentPurposes.SensitivePreferences, true))).Error!.Code);
        Assert.Equal(0, await RecordCountAsync());
    }
}

/// <summary>
/// Two accounts (<c>.claude/rules/tenancy.md</c>, "Required tests"): each reads and records only its own consent,
/// and the account query filter keeps one account's decisions from every read made for the other.
/// </summary>
public sealed class TwoAccountConsentTests : IAsyncLifetime
{
    private IdentityHost identity = null!;

    public async ValueTask InitializeAsync() => identity = await IdentityHost.CreateAsync();

    public ValueTask DisposeAsync() => identity.DisposeAsync();

    [Fact]
    public async Task Each_account_reads_and_records_only_its_own()
    {
        var a = await identity.ConfirmedAccountAsync("a@example.com");
        var b = await identity.ConfirmedAccountAsync("b@example.com");

        identity.Caller.SignedIn(a);
        await identity.DecideAsync(ConsentPurposes.Analytics, true);

        identity.Caller.SignedIn(b);
        var readByB = (await identity.Consent(consent => consent.GetOwnAsync(CancellationToken.None))).Value!;
        var seenByB = await identity.Host.QueryAsync(context => context.ConsentRecords.CountAsync());
        await identity.DecideAsync(ConsentPurposes.Analytics, false);

        identity.Caller.SignedIn(a);
        var readByA = (await identity.Consent(consent => consent.GetOwnAsync(CancellationToken.None))).Value!;

        Assert.Equal(ConsentStates.Unset, readByB.Purposes.Single(state => state.Purpose == ConsentPurposes.Analytics).State);
        Assert.Equal(0, seenByB);
        Assert.Equal(ConsentStates.Granted, readByA.Purposes.Single(state => state.Purpose == ConsentPurposes.Analytics).State);
        Assert.Equal([a], await identity.Host.QueryAsync(context => context.ConsentRecords.Select(row => row.AccountId).ToListAsync()));
    }
}
