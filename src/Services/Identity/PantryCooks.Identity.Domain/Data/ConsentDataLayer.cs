using PantryCooks.Identity.Domain.Managers.Consent;

namespace PantryCooks.Identity.Domain.Data;

/// <summary>
/// Consent reads and the one write: decisions appended; when <c>sensitive-preferences</c> is withdrawn, the
/// account's diets and allergens emptied in the same transaction, so no moment holds them without consent (RP.0.8);
/// and the answer to <c>analytics</c> kept on the account row for the gateway's session routes (RP.0.11, PC-74).
/// Nothing is published: no service consumes consent by event (RP.4.7 may).
/// </summary>
internal interface IConsentDataLayer
{
    Task<IReadOnlyList<ConsentDecisionRecord>> LatestAsync(Guid accountId, CancellationToken cancellationToken);

    Task<bool> AccountExistsAsync(Guid accountId, CancellationToken cancellationToken);

    /// <summary>False when the account no longer exists, and nothing was recorded.</summary>
    /// <param name="analyticsAnswer">
    /// The answer just given to <c>analytics</c>, which is kept on the account row as well so the gateway's session
    /// routes can read it (RP.0.11, PC-74). Null when this call answered that purpose at all.
    /// </param>
    Task<bool> RecordAsync(
        Guid accountId, IReadOnlyList<ConsentDecisionRecord> decisions, bool clearSensitivePreferences,
        (int Version, bool Granted)? analyticsAnswer, DateTimeOffset now, CancellationToken cancellationToken);
}

internal sealed class ConsentDataLayer(
    IConsentRepository consent, IPreferencesRepository preferences, IIdentityTransactions transactions) : IConsentDataLayer
{
    public Task<IReadOnlyList<ConsentDecisionRecord>> LatestAsync(Guid accountId, CancellationToken cancellationToken) =>
        consent.LatestAsync(accountId, cancellationToken);

    public Task<bool> AccountExistsAsync(Guid accountId, CancellationToken cancellationToken) =>
        preferences.AccountExistsAsync(accountId, cancellationToken);

    public Task<bool> RecordAsync(
        Guid accountId, IReadOnlyList<ConsentDecisionRecord> decisions, bool clearSensitivePreferences,
        (int Version, bool Granted)? analyticsAnswer, DateTimeOffset now, CancellationToken cancellationToken) =>
        transactions.RunAsync(async ct =>
        {
            // Inside the transaction, so an account erased meanwhile is not given a record its key would refuse.
            if (!await preferences.AccountExistsAsync(accountId, ct).ConfigureAwait(false))
            {
                return false;
            }

            if (decisions.Count > 0)
            {
                await consent.AppendAsync(accountId, decisions, ct).ConfigureAwait(false);
            }

            if (clearSensitivePreferences)
            {
                await preferences.ClearSensitiveAsync(accountId, now, ct).ConfigureAwait(false);
            }

            if (analyticsAnswer is { } analytics)
            {
                await consent.SetAnalyticsAnswerAsync(accountId, analytics.Version, analytics.Granted, ct).ConfigureAwait(false);
            }

            return true;
        }, cancellationToken);
}
