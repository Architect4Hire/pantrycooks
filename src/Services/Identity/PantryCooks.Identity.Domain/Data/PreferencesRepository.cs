using Microsoft.EntityFrameworkCore;
using PantryCooks.Identity.Domain.Managers.Preferences;

namespace PantryCooks.Identity.Domain.Data;

/// <summary>The preferences an account has saved, read and written by its own id under the account query filter.</summary>
internal interface IPreferencesRepository
{
    Task<PreferencesRecord?> FindAsync(Guid accountId, CancellationToken cancellationToken);

    Task<bool> AccountExistsAsync(Guid accountId, CancellationToken cancellationToken);

    Task<PreferencesSaveStatus> SaveAsync(PreferencesRecord preferences, int expectedVersion, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// Empties the account's diets and allergens, as withdrawing <c>sensitive-preferences</c> asks (RP.0.8), and always
    /// moves the version on — making the row, empty, when there is none — so any save that read the consent before the
    /// withdrawal is stale, whichever commits first.
    /// </summary>
    Task ClearSensitiveAsync(Guid accountId, DateTimeOffset now, CancellationToken cancellationToken);
}

internal sealed class PreferencesRepository(IdentityDbContext context) : IPreferencesRepository
{
    public async Task<PreferencesRecord?> FindAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var row = await context.AccountPreferences.AsNoTracking()
            .SingleOrDefaultAsync(preferences => preferences.AccountId == accountId, cancellationToken)
            .ConfigureAwait(false);

        return row is null ? null : ToRecord(row);
    }

    public Task<bool> AccountExistsAsync(Guid accountId, CancellationToken cancellationToken) =>
        context.Accounts.AnyAsync(account => account.Id == accountId, cancellationToken);

    public async Task<PreferencesSaveStatus> SaveAsync(
        PreferencesRecord preferences, int expectedVersion, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var row = await context.AccountPreferences
            .SingleOrDefaultAsync(existing => existing.AccountId == preferences.AccountId, cancellationToken)
            .ConfigureAwait(false);

        if ((row?.Version ?? 0) != expectedVersion)
        {
            return PreferencesSaveStatus.Stale;
        }

        if (row is null)
        {
            row = new AccountPreferences { AccountId = preferences.AccountId };
            context.AccountPreferences.Add(row);
        }

        row.Diets = [.. preferences.Diets];
        row.Allergens = [.. preferences.Allergens];
        row.Dislikes = [.. preferences.Dislikes];
        row.SkillLevel = preferences.SkillLevel;
        row.UnitSystem = preferences.UnitSystem;
        row.HouseholdSize = preferences.HouseholdSize;
        row.Version = expectedVersion + 1;
        row.UpdatedAt = now;

        try
        {
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return PreferencesSaveStatus.Saved;
        }
        catch (DbUpdateConcurrencyException)
        {
            // Another save changed the row between this read and this write: the version token no longer matched.
            return PreferencesSaveStatus.Stale;
        }
        catch (DbUpdateException) when (expectedVersion == 0)
        {
            // Two first saves raced and the other inserted the row first (the account id is the key): worth reading
            // again. The account erased meanwhile, so the foreign key refused the row: not found. Anything else is a
            // fault, not a conflict, and is not dressed up as one.
            if (!await AccountExistsAsync(preferences.AccountId, cancellationToken).ConfigureAwait(false))
            {
                return PreferencesSaveStatus.AccountGone;
            }

            if (await context.AccountPreferences.AsNoTracking()
                .AnyAsync(existing => existing.AccountId == preferences.AccountId, cancellationToken).ConfigureAwait(false))
            {
                return PreferencesSaveStatus.Stale;
            }

            throw;
        }
    }

    public async Task ClearSensitiveAsync(Guid accountId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var row = await context.AccountPreferences
            .SingleOrDefaultAsync(existing => existing.AccountId == accountId, cancellationToken)
            .ConfigureAwait(false);

        if (row is null)
        {
            row = new AccountPreferences { AccountId = accountId };
            context.AccountPreferences.Add(row);
        }

        row.Diets = [];
        row.Allergens = [];
        row.Version++;
        row.UpdatedAt = now;
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private static PreferencesRecord ToRecord(AccountPreferences row) =>
        new(row.AccountId, row.Diets, row.Allergens, row.Dislikes, row.SkillLevel, row.UnitSystem, row.HouseholdSize, row.Version);
}
