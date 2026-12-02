using PantryCooks.Identity.Domain.Managers.Preferences;

namespace PantryCooks.Identity.Domain.Data;

/// <summary>
/// The preferences record as one complete read and one complete replace. There is one table and one row, so a
/// save is a single <c>SaveChanges</c> and needs no explicit transaction; nothing else is written with it, and no
/// event is published (see <c>PreferencesBusiness</c>).
/// </summary>
internal interface IPreferencesDataLayer
{
    /// <summary>
    /// The account's preferences, or the defaults when it has never saved any. Null when the account itself is
    /// gone.
    /// </summary>
    Task<AccountPreferences?> ReadAsync(Guid accountId, CancellationToken cancellationToken);

    Task<PreferencesSaveStatus> ReplaceAsync(AccountPreferences preferences, Guid readVersion, CancellationToken cancellationToken);
}

internal sealed class PreferencesDataLayer(IPreferencesRepository repository) : IPreferencesDataLayer
{
    public async Task<AccountPreferences?> ReadAsync(Guid accountId, CancellationToken cancellationToken)
    {
        if (await repository.FindAsync(accountId, cancellationToken).ConfigureAwait(false) is { } stored)
        {
            return stored;
        }

        // No row is the ordinary case for an account that has not been to the page yet; no account at all is not.
        return await repository.AccountExistsAsync(accountId, cancellationToken).ConfigureAwait(false)
            ? AccountPreferences.Default(accountId)
            : null;
    }

    public Task<PreferencesSaveStatus> ReplaceAsync(
        AccountPreferences preferences, Guid readVersion, CancellationToken cancellationToken) =>
        repository.SaveAsync(preferences, readVersion, cancellationToken);
}
