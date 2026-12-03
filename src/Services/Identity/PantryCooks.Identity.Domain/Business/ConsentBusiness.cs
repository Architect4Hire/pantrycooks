using Microsoft.Extensions.Logging;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.BuildingBlocks.Time;
using PantryCooks.Identity.Domain.Data;
using PantryCooks.Identity.Domain.Managers.Accounts;
using PantryCooks.Identity.Domain.Managers.Consent;

namespace PantryCooks.Identity.Domain.Business;

/// <summary>
/// The consent rules (RP.0.8, NF-09): what is asked and in which words, what an account has answered, and what a valid
/// decision is. A decision names the version of the wording the person was shown; one made to older wording is
/// refused rather than recorded as agreement to words they never saw.
/// </summary>
internal interface IConsentBusiness
{
    ConsentPolicyServiceModel Policy();

    Task<OperationResult<ConsentServiceModel>> GetAsync(Guid accountId, CancellationToken cancellationToken);

    Task<OperationResult<ConsentServiceModel>> RecordAsync(Guid accountId, RecordConsentViewModel input, CancellationToken cancellationToken);
}

internal sealed class ConsentBusiness(IConsentDataLayer data, IClock clock, ILogger<ConsentBusiness> logger) : IConsentBusiness
{
    private const string InvalidMessage = "Check the highlighted fields.";
    private const string OutdatedMessage =
        "What we ask has changed since this page loaded. Read the new wording, then choose again.";

    public ConsentPolicyServiceModel Policy() => new(
        [.. ConsentPurposes.All.Select(purpose =>
            new ConsentPurposeServiceModel(purpose.Key, purpose.Version, purpose.AskedBy, purpose.Label, purpose.Description))]);

    public async Task<OperationResult<ConsentServiceModel>> GetAsync(Guid accountId, CancellationToken cancellationToken)
    {
        if (!await data.AccountExistsAsync(accountId, cancellationToken).ConfigureAwait(false))
        {
            return AccountNotFound();
        }

        return ToServiceModel(await data.LatestAsync(accountId, cancellationToken).ConfigureAwait(false));
    }

    public async Task<OperationResult<ConsentServiceModel>> RecordAsync(
        Guid accountId, RecordConsentViewModel input, CancellationToken cancellationToken)
    {
        var errors = new List<(string Field, string Message)>();

        var source = input.Source?.Trim();
        if (source is null || !ConsentPurposes.Sources.Contains(source, StringComparer.Ordinal))
        {
            errors.Add(("source", "Say where this choice was made."));
        }

        var decisions = new List<(ConsentPurpose Purpose, int Version, bool Granted)>();
        if (input.Decisions is not { Count: > 0 } given)
        {
            errors.Add(("decisions", "Make at least one choice."));
        }
        else
        {
            foreach (var decision in given)
            {
                if (ConsentPurposes.Find(decision?.Purpose?.Trim()) is not { } purpose
                    || decision!.Version is not { } version
                    || decision.Granted is not { } granted)
                {
                    errors.Add(("decisions", "Choose yes or no for each purpose on the list."));
                    break;
                }

                if (decisions.Any(existing => existing.Purpose.Key == purpose.Key))
                {
                    errors.Add(("decisions", "Choose once for each purpose."));
                    break;
                }

                decisions.Add((purpose, version, granted));
            }
        }

        if (errors.Count > 0)
        {
            return new OperationError(ConsentErrorCodes.Invalid, InvalidMessage, errors
                .GroupBy(error => error.Field, StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => group.Select(error => error.Message).ToArray(), StringComparer.Ordinal));
        }

        if (decisions.Any(decision => decision.Version != decision.Purpose.Version))
        {
            return OperationError.Of(ConsentErrorCodes.Outdated, OutdatedMessage);
        }

        if (!await data.AccountExistsAsync(accountId, cancellationToken).ConfigureAwait(false))
        {
            return AccountNotFound();
        }

        // Only a change is recorded: the browser re-sending what the account already said adds nothing to its record.
        var now = clock.UtcNow;
        var latest = await data.LatestAsync(accountId, cancellationToken).ConfigureAwait(false);
        var changes = decisions
            .Where(decision => decision.Purpose.StateOf(latest.SingleOrDefault(record => record.Purpose == decision.Purpose.Key))
                != (decision.Granted ? ConsentStates.Granted : ConsentStates.Denied))
            .Select(decision => new ConsentDecisionRecord(decision.Purpose.Key, decision.Version, decision.Granted, source!, now))
            .ToList();

        // Withdrawing consent to keep diets and allergens erases them, in the same transaction, whatever was said before.
        var withdrawsSensitive = decisions.Any(decision =>
            decision.Purpose.Key == ConsentPurposes.SensitivePreferences && !decision.Granted);

        // The answer to analytics is also kept on the account row, in the same transaction, for the gateway's
        // session routes to read (RP.0.11, PC-74). Every answer, not only a change: the row and the record can then
        // never disagree, whichever this call repeats.
        var analytics = decisions
            .Where(decision => decision.Purpose.Key == ConsentPurposes.Analytics)
            .Select(decision => ((int Version, bool Granted)?)(decision.Version, decision.Granted))
            .FirstOrDefault();

        if (!await data.RecordAsync(accountId, changes, withdrawsSensitive, analytics, now, cancellationToken).ConfigureAwait(false))
        {
            return AccountNotFound();
        }

        // Which purposes changed is not logged: that someone has diets or allergies to keep is itself sensitive.
        logger.LogInformation("Recorded {Count} consent decision(s) for account {AccountId}.", changes.Count, accountId);
        return ToServiceModel(await data.LatestAsync(accountId, cancellationToken).ConfigureAwait(false));
    }

    private static ConsentServiceModel ToServiceModel(IReadOnlyList<ConsentDecisionRecord> latest) => new(
        [.. ConsentPurposes.All.Select(purpose =>
        {
            var record = latest.SingleOrDefault(row => row.Purpose == purpose.Key);
            var state = purpose.StateOf(record);
            return new ConsentStateServiceModel(purpose.Key, purpose.Version, state, state == ConsentStates.Unset ? null : record!.RecordedAt);
        })]);

    private static OperationError AccountNotFound() =>
        OperationError.Of(AccountErrorCodes.AccountNotFound, "This account no longer exists.");
}
