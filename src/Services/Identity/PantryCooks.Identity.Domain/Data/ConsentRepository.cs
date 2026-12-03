using Microsoft.EntityFrameworkCore;
using PantryCooks.Identity.Domain.Managers.Consent;

namespace PantryCooks.Identity.Domain.Data;

/// <summary>The account's consent record, read and appended under the account query filter. Rows are never changed.</summary>
internal interface IConsentRepository
{
    /// <summary>The latest decision for each purpose the account has answered.</summary>
    Task<IReadOnlyList<ConsentDecisionRecord>> LatestAsync(Guid accountId, CancellationToken cancellationToken);

    /// <summary>The latest decision for one purpose, or null when it was never answered.</summary>
    Task<ConsentDecisionRecord?> LatestAsync(Guid accountId, string purpose, CancellationToken cancellationToken);

    Task AppendAsync(Guid accountId, IReadOnlyList<ConsentDecisionRecord> decisions, CancellationToken cancellationToken);

    /// <summary>
    /// Keeps the account's answer to <c>analytics</c> on the account row, where the gateway's session routes read it
    /// (RP.0.11, PC-74). Called inside the same transaction as the appended decision.
    /// </summary>
    Task SetAnalyticsAnswerAsync(Guid accountId, int version, bool granted, CancellationToken cancellationToken);
}

internal sealed class ConsentRepository(IdentityDbContext context) : IConsentRepository
{
    public async Task<IReadOnlyList<ConsentDecisionRecord>> LatestAsync(Guid accountId, CancellationToken cancellationToken)
    {
        // An account makes a handful of decisions, appended only when one changes: read them and keep the last of each.
        var rows = await context.ConsentRecords.AsNoTracking()
            .Where(record => record.AccountId == accountId)
            .OrderBy(record => record.Id)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        return [.. rows.GroupBy(row => row.Purpose, StringComparer.Ordinal).Select(group => ToRecord(group.Last()))];
    }

    public async Task<ConsentDecisionRecord?> LatestAsync(Guid accountId, string purpose, CancellationToken cancellationToken)
    {
        var row = await context.ConsentRecords.AsNoTracking()
            .Where(record => record.AccountId == accountId && record.Purpose == purpose)
            .OrderByDescending(record => record.Id)
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);

        return row is null ? null : ToRecord(row);
    }

    public async Task AppendAsync(Guid accountId, IReadOnlyList<ConsentDecisionRecord> decisions, CancellationToken cancellationToken)
    {
        foreach (var decision in decisions)
        {
            context.ConsentRecords.Add(new ConsentRecord
            {
                AccountId = accountId,
                Purpose = decision.Purpose,
                Version = decision.Version,
                Granted = decision.Granted,
                Source = decision.Source,
                RecordedAt = decision.RecordedAt,
            });
        }

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task SetAnalyticsAnswerAsync(Guid accountId, int version, bool granted, CancellationToken cancellationToken) =>
        // The account row is not account-owned and has no query filter: it is read by its own id, from the session
        // or from a token the account was sent (IdentityDbContext). This update is by that id too.
        context.Accounts
            .Where(account => account.Id == accountId)
            .ExecuteUpdateAsync(
                account => account
                    .SetProperty(row => row.AnalyticsConsentVersion, version)
                    .SetProperty(row => row.AnalyticsConsentGranted, granted),
                cancellationToken);

    private static ConsentDecisionRecord ToRecord(ConsentRecord row) =>
        new(row.Purpose, row.Version, row.Granted, row.Source, row.RecordedAt);
}
