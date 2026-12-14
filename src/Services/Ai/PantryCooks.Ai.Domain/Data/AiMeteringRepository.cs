using Microsoft.EntityFrameworkCore;
using PantryCooks.Ai.Domain.Managers.Metering;

namespace PantryCooks.Ai.Domain.Data;

/// <summary>The allowance tables' EF Core queries, and nothing else.</summary>
internal interface IAiMeteringRepository
{
    Task<AiAllowance?> FindAllowanceAsync(Guid accountId, CancellationToken cancellationToken);

    Task<AiAllowancePeriod?> FindPeriodAsync(
        Guid accountId, DateTimeOffset startsAt, CancellationToken cancellationToken);

    /// <summary>The period a hold was taken against, by its own id.</summary>
    /// <remarks>
    /// A hold names its period rather than being matched back to one by date: a run that started seconds before a
    /// period rolled settles against the period it was admitted to, and recomputing the boundary at settlement would
    /// charge the next one.
    /// </remarks>
    Task<AiAllowancePeriod?> FindPeriodByIdAsync(Guid id, CancellationToken cancellationToken);

    void AddPeriod(AiAllowancePeriod period);

    Task<AiHold?> FindHoldForTaskAsync(Guid taskId, CancellationToken cancellationToken);

    Task<AiHold?> FindHoldAsync(Guid id, CancellationToken cancellationToken);

    void AddHold(AiHold hold);

    /// <summary>
    /// The holds still standing whose lease has lapsed, with their periods, a bounded page at a time.
    /// </summary>
    /// <remarks>
    /// Read through the ordinary filtered path and therefore per account: the sweep resolves each account first and
    /// asks for its stale holds, so nothing here steps around the query filter
    /// (<c>.claude/rules/tenancy.md</c>, "Persistence").
    /// </remarks>
    Task<IReadOnlyList<AiHold>> StaleHoldsAsync(DateTimeOffset asAt, int take, CancellationToken cancellationToken);

    /// <summary>
    /// Which accounts hold a lapsed hold, identifiers only, for the sweep to resolve one at a time.
    /// </summary>
    /// <remarks>
    /// The one read in this service that steps around the query filter, and a documented background queue-claim path
    /// (<c>.claude/rules/tenancy.md</c>, "Persistence"): a sweep runs as the service and has no account of its own, so
    /// the filter would answer nothing and every stale hold would stand for ever. <b>It returns account ids and
    /// nothing else</b>, and the sweep then acts for each account through the ordinary path.
    /// </remarks>
    Task<IReadOnlyList<Guid>> AccountsWithStaleHoldsAsync(
        DateTimeOffset asAt, int take, CancellationToken cancellationToken);
}

internal sealed class AiMeteringRepository(AiDbContext context) : IAiMeteringRepository
{
    public Task<AiAllowance?> FindAllowanceAsync(Guid accountId, CancellationToken cancellationToken) =>
        context.Allowances.FirstOrDefaultAsync(allowance => allowance.AccountId == accountId, cancellationToken);

    public Task<AiAllowancePeriod?> FindPeriodAsync(
        Guid accountId, DateTimeOffset startsAt, CancellationToken cancellationToken) =>
        context.AllowancePeriods.FirstOrDefaultAsync(
            period => period.AccountId == accountId && period.StartsAt == startsAt, cancellationToken);

    public Task<AiAllowancePeriod?> FindPeriodByIdAsync(Guid id, CancellationToken cancellationToken) =>
        context.AllowancePeriods.FirstOrDefaultAsync(period => period.Id == id, cancellationToken);

    public void AddPeriod(AiAllowancePeriod period) => context.AllowancePeriods.Add(period);

    public Task<AiHold?> FindHoldForTaskAsync(Guid taskId, CancellationToken cancellationToken) =>
        context.Holds.FirstOrDefaultAsync(hold => hold.TaskId == taskId, cancellationToken);

    public Task<AiHold?> FindHoldAsync(Guid id, CancellationToken cancellationToken) =>
        context.Holds.FirstOrDefaultAsync(hold => hold.Id == id, cancellationToken);

    public void AddHold(AiHold hold) => context.Holds.Add(hold);

    public async Task<IReadOnlyList<AiHold>> StaleHoldsAsync(
        DateTimeOffset asAt, int take, CancellationToken cancellationToken) =>
        await context.Holds
            .Where(hold => hold.Status == AiHoldStatus.Held && hold.ExpiresAt <= asAt)
            .OrderBy(hold => hold.ExpiresAt)
            .Take(take)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Guid>> AccountsWithStaleHoldsAsync(
        DateTimeOffset asAt, int take, CancellationToken cancellationToken) =>

        // Identifiers only, and the exemption's whole justification: the sweep acts as the service, so the filter
        // would answer nothing. Nothing of any account's data is read here — the sweep resolves each account and then
        // reads its holds through StaleHoldsAsync, filtered.
        //
        // Grouped rather than Distinct'd. Written as OrderBy().Select().Distinct(), EF silently drops the ORDER BY —
        // the generated SQL is `SELECT DISTINCT TOP(n) AccountId`, with no ordering at all — so "oldest deadline
        // first" was a comment rather than a behaviour, and which accounts a bounded pass swept was arbitrary. The
        // architecture review found the shape; checking the generated SQL found what was actually wrong with it.
        await context.Holds
            .IgnoreQueryFilters()
            .Where(hold => hold.Status == AiHoldStatus.Held && hold.ExpiresAt <= asAt)
            .GroupBy(hold => hold.AccountId)
            .OrderBy(accounts => accounts.Min(hold => hold.ExpiresAt))
            .Select(accounts => accounts.Key)
            .Take(take)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
}
