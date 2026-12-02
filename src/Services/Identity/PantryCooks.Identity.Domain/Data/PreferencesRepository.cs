using Microsoft.EntityFrameworkCore;
using PantryCooks.Identity.Domain.Managers.Accounts;
using PantryCooks.Identity.Domain.Managers.Preferences;

namespace PantryCooks.Identity.Domain.Data;

/// <summary>
/// One account's preferences row. Every method is keyed by the account the session named, which is also the
/// primary key, so no query here can reach another account's row.
/// </summary>
/// <remarks>
/// Nothing is logged: a diet, an allergen and a disliked ingredient are sensitive (NF-09), and the surest way to
/// keep them out of a log is for the layer that handles them to write none.
/// </remarks>
internal interface IPreferencesRepository
{
    Task<AccountPreferences?> FindAsync(Guid accountId, CancellationToken cancellationToken);

    /// <summary>True when the account exists at all, so a session whose account is gone reads as not found.</summary>
    Task<bool> AccountExistsAsync(Guid accountId, CancellationToken cancellationToken);

    /// <summary>
    /// Writes the record, inserting it when there is none. <see cref="PreferencesSaveStatus.Stale"/> when the
    /// version it was read at is no longer the stored one, in which case nothing is written.
    /// </summary>
    Task<PreferencesSaveStatus> SaveAsync(AccountPreferences preferences, Guid readVersion, CancellationToken cancellationToken);
}

internal enum PreferencesSaveStatus
{
    Saved,

    /// <summary>The version read is not the stored one: saved elsewhere since. Nothing was written.</summary>
    Stale,

    /// <summary>The account itself is gone.</summary>
    AccountMissing,
}

internal sealed class PreferencesRepository(IdentityDbContext context) : IPreferencesRepository
{
    public Task<AccountPreferences?> FindAsync(Guid accountId, CancellationToken cancellationToken) =>
        context.AccountPreferences
            .AsNoTracking()
            .FirstOrDefaultAsync(preferences => preferences.AccountId == accountId, cancellationToken);

    public Task<bool> AccountExistsAsync(Guid accountId, CancellationToken cancellationToken) =>
        context.Accounts.Living().AnyAsync(account => account.Id == accountId, cancellationToken);

    public async Task<PreferencesSaveStatus> SaveAsync(
        AccountPreferences preferences, Guid readVersion, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(preferences);

        var stored = await context.AccountPreferences
            .FirstOrDefaultAsync(row => row.AccountId == preferences.AccountId, cancellationToken)
            .ConfigureAwait(false);

        if (stored is null)
        {
            // There is no row, so the page must have read the empty record. A version it could only have got from
            // a row that existed means the row was saved and then erased, or the page invented one.
            if (readVersion != Guid.Empty)
            {
                return PreferencesSaveStatus.Stale;
            }

            if (!await AccountExistsAsync(preferences.AccountId, cancellationToken).ConfigureAwait(false))
            {
                return PreferencesSaveStatus.AccountMissing;
            }

            context.AccountPreferences.Add(preferences);
            try
            {
                await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (DbUpdateException)
            {
                // Two first saves at once: the second loses the primary key and reads again (the row now exists).
                return PreferencesSaveStatus.Stale;
            }

            return PreferencesSaveStatus.Saved;
        }

        if (stored.Version != readVersion)
        {
            return PreferencesSaveStatus.Stale;
        }

        stored.Diets = [.. preferences.Diets];
        stored.Allergens = [.. preferences.Allergens];
        stored.Dislikes = [.. preferences.Dislikes];
        stored.Units = preferences.Units;
        stored.Skill = preferences.Skill;
        stored.HouseholdSize = preferences.HouseholdSize;
        stored.DefaultStoreName = preferences.DefaultStoreName;
        stored.Version = preferences.Version;
        stored.UpdatedAt = preferences.UpdatedAt;

        try
        {
            // Version is the concurrency token, so the UPDATE carries the version it was read at: two saves from
            // the same read cannot both win, however close together they are.
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateConcurrencyException)
        {
            return PreferencesSaveStatus.Stale;
        }

        return PreferencesSaveStatus.Saved;
    }
}
