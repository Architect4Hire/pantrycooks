using PantryCooks.Identity.Contracts;
using PantryCooks.Identity.Domain.Managers.Consent;
using PantryCooks.Identity.Tests.Support;

namespace PantryCooks.Identity.Tests.Accounts;

/// <summary>
/// How analytics learns the account's consent (RP.0.11, PC-73): Identity answers the gateway's session routes with
/// it, at sign-in and at every session check, so the gateway can stamp it on the user tokens it mints and no
/// service needs a consent projection or a call of its own.
/// </summary>
public sealed class SessionConsentTests : IAsyncLifetime
{
    private IdentityHost identity = null!;

    public async ValueTask InitializeAsync() => identity = await IdentityHost.CreateAsync();

    public ValueTask DisposeAsync() => identity.DisposeAsync();

    private const string Email = "sam@example.com";

    private async Task<Guid> ConfirmedAsync()
    {
        var accountId = await identity.ConfirmedAccountAsync(Email);
        identity.Caller.SignedIn(accountId);
        return accountId;
    }

    private async Task<SessionAccount> SignInAsync()
    {
        var session = await identity.SignInAsync(Email);
        Assert.True(session.Succeeded);
        return session.Value!;
    }

    private async Task<SessionAccount> CheckedAsync(SessionAccount session)
    {
        var checked_ = await identity.ValidateAsync(session);
        Assert.True(checked_.Succeeded);
        return checked_.Value!;
    }

    /// <summary>Unset behaves as denied: an account that has never answered is not identified in the funnel.</summary>
    [Fact]
    public async Task An_account_that_has_not_answered_does_not_consent()
    {
        await ConfirmedAsync();

        var session = await SignInAsync();

        Assert.False(session.AnalyticsConsent);
        Assert.False((await CheckedAsync(session)).AnalyticsConsent);
    }

    [Fact]
    public async Task Granting_it_reaches_the_session_at_sign_in_and_at_every_check()
    {
        var accountId = await ConfirmedAsync();
        identity.Caller.SignedIn(accountId);
        Assert.True((await identity.DecideAsync(ConsentPurposes.Analytics, true, ConsentPurposes.FromBanner)).Succeeded);

        var session = await SignInAsync();

        Assert.True(session.AnalyticsConsent);
        Assert.True((await CheckedAsync(session)).AnalyticsConsent);
    }

    [Fact]
    public async Task Withdrawing_it_is_said_at_the_next_session_check()
    {
        var accountId = await ConfirmedAsync();
        identity.Caller.SignedIn(accountId);
        Assert.True((await identity.DecideAsync(ConsentPurposes.Analytics, true, ConsentPurposes.FromBanner)).Succeeded);
        var session = await SignInAsync();
        Assert.True(session.AnalyticsConsent);

        identity.Caller.SignedIn(accountId);
        Assert.True((await identity.DecideAsync(ConsentPurposes.Analytics, false)).Succeeded);

        Assert.False((await CheckedAsync(session)).AnalyticsConsent);
        Assert.False((await SignInAsync()).AnalyticsConsent);
    }

    /// <summary>
    /// Agreeing to keep diets and allergens is a different purpose: it never implies the analytics answer, so
    /// consenting to one does not identify the person in the funnel.
    /// </summary>
    [Fact]
    public async Task Another_purpose_does_not_grant_this_one()
    {
        var accountId = await ConfirmedAsync();
        await identity.SignedInAgreeingAsync(accountId);

        Assert.False((await SignInAsync()).AnalyticsConsent);
    }
}
