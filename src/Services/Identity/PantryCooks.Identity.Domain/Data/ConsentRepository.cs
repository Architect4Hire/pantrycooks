using Microsoft.EntityFrameworkCore;
using PantryCooks.Identity.Domain.Managers.Accounts;
using PantryCooks.Identity.Domain.Managers.DataRights;

namespace PantryCooks.Identity.Domain.Data;

/// <summary>
/// The account's consent decisions. Every method is keyed by the account the session named, which is also the
/// first column of the table's one index, so no query here can reach another account's rows.
/// </summary>
/// <remarks>
/// Nothing is logged. A person's privacy choices are their own, and the surest way to keep them out of a log is
/// for the layer that handles them to write none.
/// </remarks>
internal interface IConsentRepository
{
    /// <summary>True when the account exists and has not been deleted.</summary>
    Task<bool> AccountExistsAsync(Guid accountId, CancellationToken cancellationToken);

    /// <summary>The account's latest decision about each purpose, newest first; purposes never answered are absent.</summary>
    Task<IReadOnlyList<AccountConsentDecision>> LatestAsync(Guid accountId, CancellationToken cancellationToken);

    /// <summary>Every decision the account has ever made, for its export.</summary>
    Task<IReadOnlyList<AccountConsentDecision>> HistoryAsync(Guid accountId, CancellationToken cancellationToken);

    /// <summary>Appends decisions. The table is append-only: nothing here updates or deletes a row.</summary>
    Task AppendAsync(IReadOnlyList<AccountConsentDecision> decisions, CancellationToken cancellationToken);
}

internal sealed class ConsentRepository(IdentityDbContext context) : IConsentRepository
{
    public Task<bool> AccountExistsAsync(Guid accountId, CancellationToken cancellationToken) =>
        context.Accounts.Living().AnyAsync(account => account.Id == accountId, cancellationToken);

    /// <remarks>
    /// One index seek per purpose rather than one grouped query. There are three purposes, fixed in code, and a
    /// "latest row per group" query is the kind that translates differently on SQL Server and on the tests'
    /// SQLite — the one place a read must not differ between them is the one that decides whether a person has
    /// consented.
    /// </remarks>
    public async Task<IReadOnlyList<AccountConsentDecision>> LatestAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var latest = new List<AccountConsentDecision>(ConsentVocabulary.Optional.Count);

        foreach (var purpose in ConsentVocabulary.Optional)
        {
            var decision = await context.AccountConsentDecisions
                .AsNoTracking()
                .Where(row => row.AccountId == accountId && row.Purpose == purpose)
                .OrderByDescending(row => row.DecidedAt)
                .FirstOrDefaultAsync(cancellationToken)
                .ConfigureAwait(false);

            if (decision is not null)
            {
                latest.Add(decision);
            }
        }

        return latest;
    }

    public async Task<IReadOnlyList<AccountConsentDecision>> HistoryAsync(Guid accountId, CancellationToken cancellationToken) =>
        await context.AccountConsentDecisions
            .AsNoTracking()
            .Where(row => row.AccountId == accountId)
            .OrderBy(row => row.DecidedAt)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task AppendAsync(IReadOnlyList<AccountConsentDecision> decisions, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(decisions);

        if (decisions.Count == 0)
        {
            return;
        }

        context.AccountConsentDecisions.AddRange(decisions);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
