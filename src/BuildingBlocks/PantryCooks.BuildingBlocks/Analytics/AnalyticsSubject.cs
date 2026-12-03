using PantryCooks.BuildingBlocks.Auth;

namespace PantryCooks.BuildingBlocks.Analytics;

/// <summary>
/// The subject of this request's events, from the gateway-signed token alone: the account, when the token says the
/// account consented to <c>analytics</c> — and nothing otherwise.
/// </summary>
/// <remarks>
/// <para>
/// A service names an account only if it also erases those rows when the account is deleted, which it declares with
/// <c>ErasesAnalyticsAccounts()</c> (PC-82). A service that has not — Catalog, until it joins the deletion
/// choreography — records anonymous counts whatever the caller consented to, because a row naming an account nobody
/// erases would outlive the account.
/// </para>
/// <para>
/// The gateway reads the answer from Identity when it signs the session in and again at every session check, and
/// stamps it on the user token it mints (<c>.claude/rules/auth.md</c>, "Gateway-to-service trust"). A service
/// therefore needs no consent projection and no call to Identity, and the browser cannot assert consent: the claim
/// is signed, and anything the caller sent is stripped at the edge.
/// </para>
/// <para>
/// A service token carries no consent claim, so work a service does for an account — an event consumer, a job, a
/// worker — is recorded anonymously. The safe direction: it counts the action without naming anyone.
/// </para>
/// </remarks>
internal sealed class AnalyticsSubject(ICurrentCaller caller, AnalyticsSubjectPolicy policy) : IAnalyticsSubject
{
    public Guid? AccountId =>
        policy.MayNameAccounts && caller.IsUser && caller.HasAnalyticsConsent
            && Guid.TryParse(caller.AccountId, out var account)
                ? account
                : null;
}

/// <summary>
/// Whether this service may name an account in a recorded row (RP.0.11, PC-82). Anonymous unless the service
/// declared that it erases those rows with <c>ErasesAnalyticsAccounts()</c>; it is registered in code, never bound
/// from configuration, so a deployment cannot switch identifying on for a service whose code cannot erase.
/// </summary>
public sealed record AnalyticsSubjectPolicy(bool MayNameAccounts)
{
    public static readonly AnalyticsSubjectPolicy Anonymous = new(MayNameAccounts: false);
}
