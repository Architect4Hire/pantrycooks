using PantryCooks.Identity.Domain.Managers.Consent;
using PantryCooks.Identity.Domain.Managers.Preferences;

namespace PantryCooks.Identity.Domain.Data;

/// <summary>
/// Preferences reads and saves. A save is one row written in one <c>SaveChanges</c>, so it is its own transaction;
/// nothing is published yet (no service subscribes to <c>AccountPreferencesChanged</c> until Household shares a
/// member's diets and allergens with consent). Whether diets and allergens may be kept is read from the account's
/// consent record (RP.0.8).
/// </summary>
internal interface IPreferencesDataLayer
{
    Task<PreferencesRecord?> FindAsync(Guid accountId, CancellationToken cancellationToken);

    Task<bool> AccountExistsAsync(Guid accountId, CancellationToken cancellationToken);

    Task<PreferencesSaveStatus> SaveAsync(PreferencesRecord preferences, int expectedVersion, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>The account's latest answer to <c>sensitive-preferences</c>, or null when it never gave one.</summary>
    Task<ConsentDecisionRecord?> SensitiveConsentAsync(Guid accountId, CancellationToken cancellationToken);
}

internal sealed class PreferencesDataLayer(IPreferencesRepository preferences, IConsentRepository consent) : IPreferencesDataLayer
{
    public Task<ConsentDecisionRecord?> SensitiveConsentAsync(Guid accountId, CancellationToken cancellationToken) =>
        consent.LatestAsync(accountId, ConsentPurposes.SensitivePreferences, cancellationToken);

    public Task<PreferencesRecord?> FindAsync(Guid accountId, CancellationToken cancellationToken) =>
        preferences.FindAsync(accountId, cancellationToken);

    public Task<bool> AccountExistsAsync(Guid accountId, CancellationToken cancellationToken) =>
        preferences.AccountExistsAsync(accountId, cancellationToken);

    public Task<PreferencesSaveStatus> SaveAsync(
        PreferencesRecord record, int expectedVersion, DateTimeOffset now, CancellationToken cancellationToken) =>
        preferences.SaveAsync(record, expectedVersion, now, cancellationToken);
}
