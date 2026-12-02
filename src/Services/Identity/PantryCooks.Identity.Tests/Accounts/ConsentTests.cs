using Microsoft.EntityFrameworkCore;
using PantryCooks.Identity.Domain.Managers.DataRights;
using PantryCooks.Identity.Tests.Support;

namespace PantryCooks.Identity.Tests.Accounts;

/// <summary>
/// The consent record (AC-05, NF-09): that silence is a refusal, that every purpose must be stated, that the
/// table is append-only proof of when a choice was made, and that two accounts never see each other's choices.
/// </summary>
public sealed class ConsentTests : IAsyncLifetime
{
    private IdentityHost host = null!;

    public async ValueTask InitializeAsync() => host = await IdentityHost.CreateAsync();

    public async ValueTask DisposeAsync() => await host.DisposeAsync();

    /// <summary>An answer to every optional purpose, which is what a save must carry.</summary>
    private static SaveConsentViewModel Save(
        bool analytics = false, bool advertising = false, bool marketing = false, string? source = "banner") =>
        new(
            [
                new ConsentDecisionViewModel("analytics", analytics),
                new ConsentDecisionViewModel("advertising", advertising),
                new ConsentDecisionViewModel("marketing-email", marketing),
            ],
            source);

    private static bool Granted(ConsentServiceModel consent, string purpose) =>
        consent.Decisions.Single(decision => decision.Purpose == purpose).Granted;

    private static ConsentDecisionServiceModel Decision(ConsentServiceModel consent, string purpose) =>
        consent.Decisions.Single(decision => decision.Purpose == purpose);

    private Task<int> RowCountAsync(Guid accountId) =>
        host.Host.QueryAsync(context => context.AccountConsentDecisions.CountAsync(row => row.AccountId == accountId));

    [Fact]
    public async Task An_account_that_has_answered_nothing_has_refused_everything()
    {
        var accountId = await host.ConfirmedAccountAsync("sam@example.com");

        var read = await host.ReadConsentAsync(accountId);

        Assert.True(read.Succeeded);
        var consent = read.Value;
        Assert.False(consent.Answered);
        Assert.Equal(ConsentVocabulary.PolicyVersion, consent.PolicyVersion);

        // Every purpose is named, including the ones never answered, so no client has to know that an absent row
        // means no.
        Assert.Equal(ConsentVocabulary.Purposes, [.. consent.Decisions.Select(decision => decision.Purpose)]);

        foreach (var purpose in ConsentVocabulary.Optional.Select(ConsentVocabulary.Wire))
        {
            var decision = Decision(consent, purpose);
            Assert.False(decision.Granted);
            Assert.False(decision.Required);
            Assert.Null(decision.DecidedAt);
            Assert.Null(decision.Source);
        }

        // Essential is stated, never offered: without it nobody can sign in.
        var essential = Decision(consent, "essential");
        Assert.True(essential.Granted);
        Assert.True(essential.Required);
        Assert.Equal(0, await RowCountAsync(accountId));
    }

    [Fact]
    public async Task An_answer_is_recorded_with_the_moment_and_the_place_it_was_given()
    {
        var accountId = await host.ConfirmedAccountAsync("sam@example.com");

        var saved = await host.SaveConsentAsync(accountId, Save(analytics: true, source: "settings"));

        Assert.True(saved.Succeeded);
        Assert.True(saved.Value.Answered);
        Assert.True(Granted(saved.Value, "analytics"));
        Assert.False(Granted(saved.Value, "advertising"));
        Assert.False(Granted(saved.Value, "marketing-email"));

        var analytics = Decision(saved.Value, "analytics");
        Assert.Equal(host.Host.Clock.UtcNow, analytics.DecidedAt);
        Assert.Equal("settings", analytics.Source);

        // A refusal is a decision too: three rows, not one.
        Assert.Equal(3, await RowCountAsync(accountId));
        Assert.Equal(saved.Value.Decisions, (await host.ReadConsentAsync(accountId)).Value!.Decisions);
    }

    [Fact]
    public async Task Answering_the_same_way_again_records_nothing_and_keeps_the_original_moment()
    {
        var accountId = await host.ConfirmedAccountAsync("sam@example.com");
        var first = await host.SaveConsentAsync(accountId, Save(analytics: true));
        var decidedAt = Decision(first.Value!, "analytics").DecidedAt;

        host.Host.Clock.Advance(TimeSpan.FromDays(7));
        var again = await host.SaveConsentAsync(accountId, Save(analytics: true));

        Assert.True(again.Succeeded);
        Assert.Equal(3, await RowCountAsync(accountId));

        // The proof of consent is when the person decided, not when a page last confirmed it for them.
        Assert.Equal(decidedAt, Decision(again.Value!, "analytics").DecidedAt);
    }

    [Fact]
    public async Task Withdrawing_consent_adds_a_row_and_keeps_the_one_that_granted_it()
    {
        var accountId = await host.ConfirmedAccountAsync("sam@example.com");
        await host.SaveConsentAsync(accountId, Save(analytics: true));

        host.Host.Clock.Advance(TimeSpan.FromDays(30));
        var withdrawn = await host.SaveConsentAsync(accountId, Save(analytics: false));

        Assert.True(withdrawn.Succeeded);
        Assert.False(Granted(withdrawn.Value!, "analytics"));
        Assert.Equal(host.Host.Clock.UtcNow, Decision(withdrawn.Value!, "analytics").DecidedAt);

        // Append-only: granted then withdrawn, both still there, which is what Article 7 asks to be able to show.
        var history = await host.Host.QueryAsync(context => context.AccountConsentDecisions
            .Where(row => row.AccountId == accountId && row.Purpose == ConsentPurpose.Analytics)
            .OrderBy(row => row.DecidedAt)
            .Select(row => row.Granted)
            .ToListAsync());
        Assert.Equal<bool[]>([true, false], [.. history]);
    }

    [Fact]
    public async Task A_decision_taken_under_an_older_policy_version_reads_as_unanswered()
    {
        var accountId = await host.ConfirmedAccountAsync("sam@example.com");
        await host.SaveConsentAsync(accountId, Save(analytics: true, advertising: true, marketing: true));

        // As raising ConsentVocabulary.PolicyVersion would leave the rows already stored.
        await host.Host.QueryAsync(async context =>
        {
            await context.AccountConsentDecisions
                .Where(row => row.AccountId == accountId)
                .ExecuteUpdateAsync(setters => setters.SetProperty(row => row.PolicyVersion, ConsentVocabulary.PolicyVersion - 1));
            return 0;
        });

        var read = await host.ReadConsentAsync(accountId);

        Assert.True(read.Succeeded);
        Assert.False(read.Value.Answered);

        // Not carried over: a person who consented to an older policy has not consented to this one.
        Assert.False(Granted(read.Value, "analytics"));
        Assert.Null(Decision(read.Value, "analytics").DecidedAt);
    }

    [Theory]
    [InlineData("analytics")]
    [InlineData("advertising")]
    [InlineData("marketing-email")]
    public async Task A_purpose_left_out_is_refused_rather_than_read_as_a_refusal(string omitted)
    {
        var accountId = await host.ConfirmedAccountAsync("sam@example.com");
        var complete = Save(analytics: true, advertising: true, marketing: true);
        var incomplete = new SaveConsentViewModel(
            [.. complete.Decisions!.Where(decision => decision.Purpose != omitted)], complete.Source);

        var saved = await host.SaveConsentAsync(accountId, incomplete);

        Assert.False(saved.Succeeded);
        Assert.Equal(DataRightsErrorCodes.ConsentInvalid, saved.Error.Code);
        Assert.Contains(omitted, Assert.Contains("decisions", saved.Error.FieldErrors)[0], StringComparison.Ordinal);
        Assert.Equal(0, await RowCountAsync(accountId));
    }

    [Fact]
    public async Task A_body_with_no_decisions_at_all_is_refused()
    {
        var accountId = await host.ConfirmedAccountAsync("sam@example.com");

        var saved = await host.SaveConsentAsync(accountId, new SaveConsentViewModel(null, "banner"));

        Assert.False(saved.Succeeded);
        Assert.Equal(DataRightsErrorCodes.ConsentInvalid, saved.Error.Code);
        Assert.Contains("decisions", saved.Error.FieldErrors);
    }

    [Fact]
    public async Task Essential_cookies_are_not_a_choice_and_an_answer_about_them_is_refused()
    {
        var accountId = await host.ConfirmedAccountAsync("sam@example.com");
        var complete = Save();
        var withEssential = new SaveConsentViewModel(
            [.. complete.Decisions!, new ConsentDecisionViewModel("essential", false)], complete.Source);

        var saved = await host.SaveConsentAsync(accountId, withEssential);

        Assert.False(saved.Succeeded);
        Assert.Equal(DataRightsErrorCodes.ConsentInvalid, saved.Error.Code);
        Assert.Equal(0, await RowCountAsync(accountId));
    }

    [Fact]
    public async Task An_unknown_purpose_a_repeated_one_and_an_unanswered_one_are_each_refused()
    {
        var accountId = await host.ConfirmedAccountAsync("sam@example.com");
        var complete = Save();

        var unknown = await host.SaveConsentAsync(accountId, new SaveConsentViewModel(
            [.. complete.Decisions!, new ConsentDecisionViewModel("profiling", true)], "banner"));
        Assert.Equal(DataRightsErrorCodes.ConsentInvalid, unknown.Error!.Code);

        var repeated = await host.SaveConsentAsync(accountId, new SaveConsentViewModel(
            [.. complete.Decisions!, new ConsentDecisionViewModel("analytics", true)], "banner"));
        Assert.Equal(DataRightsErrorCodes.ConsentInvalid, repeated.Error!.Code);

        var unanswered = await host.SaveConsentAsync(accountId, new SaveConsentViewModel(
            [
                new ConsentDecisionViewModel("analytics", null),
                new ConsentDecisionViewModel("advertising", false),
                new ConsentDecisionViewModel("marketing-email", false),
            ],
            "banner"));
        Assert.Equal(DataRightsErrorCodes.ConsentInvalid, unanswered.Error!.Code);

        Assert.Equal(0, await RowCountAsync(accountId));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("imported")]
    public async Task A_decision_with_no_believable_source_is_refused(string? source)
    {
        var accountId = await host.ConfirmedAccountAsync("sam@example.com");

        var saved = await host.SaveConsentAsync(accountId, Save(analytics: true, source: source));

        Assert.False(saved.Succeeded);
        Assert.Contains("source", saved.Error.FieldErrors);
        Assert.Equal(0, await RowCountAsync(accountId));
    }

    [Fact]
    public async Task One_accounts_choices_are_never_the_others()
    {
        var sam = await host.ConfirmedAccountAsync("sam@example.com");
        var ada = await host.ConfirmedAccountAsync("ada@example.com");

        await host.SaveConsentAsync(sam, Save(analytics: true, advertising: true, marketing: true));

        var adas = await host.ReadConsentAsync(ada);
        Assert.True(adas.Succeeded);
        Assert.False(adas.Value.Answered);
        Assert.False(Granted(adas.Value, "analytics"));
        Assert.Equal(0, await RowCountAsync(ada));

        // And saving as Ada leaves Sam's alone.
        await host.SaveConsentAsync(ada, Save());
        Assert.True(Granted((await host.ReadConsentAsync(sam)).Value!, "analytics"));
        Assert.Equal(3, await RowCountAsync(sam));
    }

    [Fact]
    public async Task A_caller_that_is_not_a_signed_in_person_reads_nothing()
    {
        var accountId = await host.ConfirmedAccountAsync("sam@example.com");
        await host.SaveConsentAsync(accountId, Save(analytics: true));

        host.Caller.Anonymous();
        Assert.False((await host.Consent(consent => consent.GetOwnConsentAsync(CancellationToken.None))).Succeeded);

        host.Caller.Service("search", onBehalfOf: accountId);
        var asService = await host.Consent(consent => consent.GetOwnConsentAsync(CancellationToken.None));
        Assert.False(asService.Succeeded);
        Assert.Equal("account.not_found", asService.Error.Code);
    }
}
