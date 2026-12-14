using Microsoft.Extensions.Options;
using PantryCooks.Ai.Domain.Data;
using PantryCooks.Ai.Domain.Managers;
using PantryCooks.Ai.Domain.Managers.Metering;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.BuildingBlocks.Time;

namespace PantryCooks.Ai.Domain.Business;

/// <summary>
/// The allowance rules (RP.3.3): which period an instant falls in, what an account may spend in it, whether a run may
/// be admitted, and what a finished run is charged.
/// </summary>
/// <remarks>
/// Deterministic domain code throughout. A model never takes part in an admission decision and never sees a balance
/// (<c>.claude/rules/ai.md</c>), and the arithmetic here is the same for everybody because the rates are
/// configuration rather than anything learned from an account's history.
/// </remarks>
internal interface IAiMeteringBusiness
{
    /// <summary>What is left of this period's allowance, for the account being acted for.</summary>
    Task<OperationResult<AiAllowanceServiceModel>> ReadAllowanceAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Takes the hold a run must have before a provider is called, retrying a contended period a bounded number of
    /// times.
    /// </summary>
    Task<AiAdmission> AdmitAsync(Guid accountId, Guid taskId, string kind, CancellationToken cancellationToken);

    /// <summary>What one provider attempt costs the period it was admitted to.</summary>
    AiCallCharge ChargeFor(
        AiQuotaUnit unit, string kind, string? modelName, int? inputTokens, int? outputTokens, bool reachedProvider);

    /// <summary>Releases every hold whose lease has lapsed, a bounded page at a time.</summary>
    Task<int> ReleaseExpiredHoldsAsync(CancellationToken cancellationToken);
}

internal sealed class AiMeteringBusiness(
    IAiDataLayer data,
    ICurrentCaller caller,
    IClock clock,
    IOptions<AiQuotaOptions> options,
    IAiAccountContext account) : IAiMeteringBusiness
{
    /// <summary>
    /// The floor a hold may not take a period below. Zero: an allowance is spent when it is spent, and a "reserve"
    /// below zero would be a second, undocumented allowance.
    /// </summary>
    private const decimal AllowanceFloor = 0m;

    private AiQuotaOptions Options => options.Value;

    public async Task<OperationResult<AiAllowanceServiceModel>> ReadAllowanceAsync(CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(caller.AccountId, out var accountId))
        {
            // No session, no allowance. The route requires an authenticated user, so this is the belt to that braces.
            return OperationResult<AiAllowanceServiceModel>.Failure(
                OperationError.Of(AiErrorCodes.TaskNotFound, "This account has no AI allowance."));
        }

        var period = await OpenPeriodAsync(accountId, cancellationToken).ConfigureAwait(false);
        var settings = await data.FindAllowanceAsync(accountId, cancellationToken).ConfigureAwait(false);

        return OperationResult<AiAllowanceServiceModel>.Success(new AiAllowanceServiceModel(
            period.Unit.ToString().ToLowerInvariant(),
            period.Allowance,
            period.Spent,
            period.Held,
            Math.Max(0m, period.Remaining),
            period.StartsAt,
            period.EndsAt,

            // The server draws the line, once, so two surfaces cannot disagree about when to warn somebody. An
            // allowance of nothing is nearly spent rather than a division by zero.
            period.Allowance <= 0m || period.Remaining <= period.Allowance * Options.NearlySpentFraction,
            settings?.IsSuspended ?? false));
    }

    public async Task<AiAdmission> AdmitAsync(
        Guid accountId, Guid taskId, string kind, CancellationToken cancellationToken)
    {
        var settings = await data.FindAllowanceAsync(accountId, cancellationToken).ConfigureAwait(false);

        if (settings?.IsSuspended == true)
        {
            // Switched off administratively. Refused before a period is even read: there is nothing an allowance
            // could say that would change the answer.
            return new AiAdmission(AiAdmissionOutcome.Suspended, null, AiQuotaUnit.Credits, 0m, 0m, null);
        }

        var admission = new AiAdmission(AiAdmissionOutcome.Contended, null, AiQuotaUnit.Credits, 0m, 0m, null);

        for (var attempt = 1; attempt <= AiQuotaPolicy.ContendedWriteAttempts; attempt++)
        {
            var period = await OpenPeriodAsync(accountId, cancellationToken).ConfigureAwait(false);
            var estimate = AiCallCharges.Hold(Options, period.Unit, kind);

            var hold = new AiHold
            {
                Id = Guid.CreateVersion7(),
                AccountId = accountId,
                TaskId = taskId,
                PeriodId = period.Id,
                Estimate = estimate,
                Status = AiHoldStatus.Held,
                TakenAt = clock.UtcNow,

                // Released with the run's lease, and never later than the policy's ceiling: a hold outliving the run
                // it was taken for is allowance an account cannot spend.
                ExpiresAt = clock.UtcNow + Min(AiTaskClaims.LeaseDuration, AiQuotaPolicy.MaxHoldDuration),
            };

            admission = await data.AdmitAsync(hold, period.Id, AllowanceFloor, cancellationToken).ConfigureAwait(false);

            if (admission.Outcome is not AiAdmissionOutcome.Contended)
            {
                return admission;
            }
        }

        return admission;
    }

    public AiCallCharge ChargeFor(
        AiQuotaUnit unit, string kind, string? modelName, int? inputTokens, int? outputTokens, bool reachedProvider) =>
        AiCallCharges.For(Options, unit, kind, modelName, inputTokens, outputTokens, reachedProvider);

    public async Task<int> ReleaseExpiredHoldsAsync(CancellationToken cancellationToken)
    {
        var released = 0;
        var asAt = clock.UtcNow;

        // Identifiers first, through the one documented exemption, then one account at a time through the ordinary
        // filtered path (.claude/rules/tenancy.md, "Persistence": a queue claim returns identifiers only and the
        // worker resolves the account through the ordinary path before reading anything else).
        var accounts = await data
            .AccountsWithStaleHoldsAsync(asAt, AiQuotaPolicy.SweepBatchSize, cancellationToken).ConfigureAwait(false);

        foreach (var accountId in accounts)
        {
            using var acting = account.ActFor(accountId);

            var stale = await data
                .StaleHoldsAsync(asAt, AiQuotaPolicy.SweepBatchSize, cancellationToken).ConfigureAwait(false);

            foreach (var hold in stale)
            {
                if (await data.ReleaseHoldAsync(hold.Id, AiHoldStatus.Expired, cancellationToken).ConfigureAwait(false))
                {
                    released++;
                }
            }
        }

        return released;
    }

    /// <summary>
    /// The period this instant falls in, opening it with the figures in force if it is not there yet.
    /// </summary>
    /// <remarks>
    /// The allowance, the unit, the length, the anchor and the zone are read from the account's own row where it has
    /// one and from configuration where it does not, and are then <b>frozen onto the period</b>. A period's totals
    /// were accumulated against the figure that was in force, and re-reading a changed figure would silently re-price
    /// a period that is already half spent.
    /// </remarks>
    private async Task<AiAllowancePeriod> OpenPeriodAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var settings = await data.FindAllowanceAsync(accountId, cancellationToken).ConfigureAwait(false);

        var length = settings?.PeriodLength ?? Options.DefaultPeriodLength;
        var anchor = settings?.PeriodAnchor ?? Options.DefaultPeriodAnchor;
        var zone = settings?.TimeZoneId ?? Options.DefaultTimeZoneId;

        if (!AiQuotaPeriodCalculator.IsKnownTimeZone(zone))
        {
            // A zone this machine cannot resolve would make every later boundary calculation throw, long after
            // whoever configured it had gone. UTC is the honest fallback and the default anyway.
            zone = "Etc/UTC";
        }

        var (startsAt, endsAt) = AiQuotaPeriodCalculator.Period(clock.UtcNow, length, anchor, zone);

        if (await data.FindPeriodAsync(accountId, startsAt, cancellationToken).ConfigureAwait(false) is { } existing)
        {
            return existing;
        }

        return await data.OpenPeriodAsync(
            new AiAllowancePeriod
            {
                Id = Guid.CreateVersion7(),
                AccountId = accountId,
                StartsAt = startsAt,
                EndsAt = endsAt,
                Allowance = settings?.Allowance ?? Options.DefaultAllowance,
                Unit = settings?.Unit ?? Options.DefaultUnit,
                Held = 0m,
                Spent = 0m,
                OpenedAt = clock.UtcNow,
                Version = 1,
            },
            cancellationToken).ConfigureAwait(false);
    }

    private static TimeSpan Min(TimeSpan left, TimeSpan right) => left <= right ? left : right;
}
