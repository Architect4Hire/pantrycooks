using PantryCooks.Identity.Domain.Managers.Consent;

namespace PantryCooks.Identity.Domain.Data;

/// <summary>
/// Consent reads and the one write: decisions appended, and, when <c>sensitive-preferences</c> is withdrawn, the
/// account's diets and allergens emptied in the same transaction, so no moment holds them without consent (RP.0.8).
/// Nothing is published: no service consumes consent yet (RP.0.11 and RP.4.7 will read it).
/// </summary>
internal interface IConsentDataLayer
{
    Task<IReadOnlyList<ConsentDecisionRecord>> LatestAsync(Guid accountId, CancellationToken cancellationToken);

    Task<bool> AccountExistsAsync(Guid accountId, CancellationToken cancellationToken);

    /// <summary>False when the account no longer exists, and nothing was recorded.</summary>
    Task<bool> RecordAsync(
        Guid accountId, IReadOnlyList<ConsentDecisionRecord> decisions, bool clearSensitivePreferences, DateTimeOffset now,
        CancellationToken cancellationToken);
}

internal sealed class ConsentDataLayer(
    IConsentRepository consent, IPreferencesRepository preferences, IIdentityTransactions transactions) : IConsentDataLayer
{
    public Task<IReadOnlyList<ConsentDecisionRecord>> LatestAsync(Guid accountId, CancellationToken cancellationToken) =>
        consent.LatestAsync(accountId, cancellationToken);

    public Task<bool> AccountExistsAsync(Guid accountId, CancellationToken cancellationToken) =>
        preferences.AccountExistsAsync(accountId, cancellationToken);

    public Task<bool> RecordAsync(
        Guid accountId, IReadOnlyList<ConsentDecisionRecord> decisions, bool clearSensitivePreferences, DateTimeOffset now,
        CancellationToken cancellationToken) =>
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

            return true;
        }, cancellationToken);
}
