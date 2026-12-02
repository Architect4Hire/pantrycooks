using PantryCooks.BuildingBlocks.Results;
using PantryCooks.BuildingBlocks.Time;
using PantryCooks.Identity.Domain.Data;
using PantryCooks.Identity.Domain.Managers.Accounts;
using PantryCooks.Identity.Domain.Managers.DataRights;

namespace PantryCooks.Identity.Domain.Business;

/// <summary>
/// What a valid set of consent decisions is, and what silence means (NF-09, AC-05).
/// </summary>
/// <remarks>
/// <para>
/// <strong>No answer is a refusal.</strong> A purpose with no decision, or with one taken under an older policy
/// version, reads as <c>granted: false</c> and undecided. Consent is never inferred from silence, from a page
/// view, or from a banner the person closed.
/// </para>
/// <para>
/// <strong>Nothing here is logged.</strong> There is no logger in this class, deliberately: a person's privacy
/// choices are their own, and a refusal names the field and the rule rather than what was in it.
/// </para>
/// <para>
/// <strong>No event is published.</strong> <c>.claude/rules/services.md</c> names
/// <c>AccountPreferencesChanged</c> among Identity's events and consent will travel the same way, but there is no
/// consumer yet and the Service Bus emulator refuses a topic with no subscription (PC-18). When Commerce's ads
/// and the analytics pipeline exist, the event carries the purpose and the answer — never a diet, an allergen or
/// an address.
/// </para>
/// </remarks>
internal interface IConsentBusiness
{
    Task<OperationResult<ConsentServiceModel>> GetAsync(Guid accountId, CancellationToken cancellationToken);

    Task<OperationResult<ConsentServiceModel>> SaveAsync(
        Guid accountId, SaveConsentViewModel input, CancellationToken cancellationToken);
}

internal sealed class ConsentBusiness(IConsentDataLayer data, IClock clock) : IConsentBusiness
{
    private const string InvalidRequestMessage = "Check the highlighted fields.";

    public async Task<OperationResult<ConsentServiceModel>> GetAsync(Guid accountId, CancellationToken cancellationToken) =>
        await data.ReadAsync(accountId, cancellationToken).ConfigureAwait(false) is { } decisions
            ? ToServiceModel(decisions)
            : AccountGone();

    public async Task<OperationResult<ConsentServiceModel>> SaveAsync(
        Guid accountId, SaveConsentViewModel input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);

        var errors = new List<(string Field, string Message)>();
        var answers = Answers(errors, input.Decisions);
        var source = SourceOf(errors, input.Source);

        if (errors.Count > 0)
        {
            return Invalid(errors);
        }

        var current = await data.ReadAsync(accountId, cancellationToken).ConfigureAwait(false);
        if (current is null)
        {
            return AccountGone();
        }

        var now = clock.UtcNow;
        var changes = new List<AccountConsentDecision>();

        foreach (var (purpose, granted) in answers)
        {
            // An answer identical to the one that already stands, under the same policy version, writes nothing:
            // a person toggling a switch cannot grow an append-only table, and the proof of consent keeps the
            // instant the decision was actually made rather than the instant it was last confirmed.
            var standing = current.FirstOrDefault(decision => decision.Purpose == purpose);
            if (standing is not null
                && standing.Granted == granted
                && standing.PolicyVersion == ConsentVocabulary.PolicyVersion)
            {
                continue;
            }

            changes.Add(new AccountConsentDecision
            {
                DecisionId = Guid.CreateVersion7(now),
                AccountId = accountId,
                Purpose = purpose,
                Granted = granted,
                DecidedAt = now,
                PolicyVersion = ConsentVocabulary.PolicyVersion,
                Source = source,
            });
        }

        return await data.AppendAsync(accountId, changes, cancellationToken).ConfigureAwait(false) is { } saved
            ? ToServiceModel(saved)
            : AccountGone();
    }

    /// <summary>
    /// One answer per optional purpose, each stated. A purpose left out is refused rather than read as a
    /// refusal: "I say no" and "I have not been asked" are different facts, and only the first is consent
    /// evidence. <see cref="ConsentPurpose.Essential"/> is not a choice and is refused by name.
    /// </summary>
    private static List<(ConsentPurpose Purpose, bool Granted)> Answers(
        List<(string, string)> errors, IReadOnlyList<ConsentDecisionViewModel>? sent)
    {
        if (sent is null)
        {
            errors.Add(("decisions", "Send an answer for every choice; send it as false for the ones you refuse."));
            return [];
        }

        var answers = new Dictionary<ConsentPurpose, bool>();
        var unknown = false;
        var essential = false;
        var repeated = false;
        var unanswered = false;

        foreach (var decision in sent)
        {
            var key = (decision?.Purpose ?? string.Empty).Trim();
            var purpose = ConsentVocabulary.ReadPurpose(key);

            if (purpose is null)
            {
                unknown = true;
                continue;
            }

            if (purpose == ConsentPurpose.Essential)
            {
                essential = true;
                continue;
            }

            if (decision!.Granted is not { } granted)
            {
                unanswered = true;
                continue;
            }

            if (!answers.TryAdd(purpose.Value, granted))
            {
                repeated = true;
            }
        }

        if (unknown)
        {
            errors.Add(("decisions", "Choose from the list of purposes. Reload the page if it looks out of date."));
        }

        if (essential)
        {
            errors.Add(("decisions", "Essential cookies are not a choice: without them nobody can sign in. Leave them out."));
        }

        if (unanswered)
        {
            errors.Add(("decisions", "Say yes or no to each purpose."));
        }

        if (repeated)
        {
            errors.Add(("decisions", "Send each purpose once."));
        }

        var missing = ConsentVocabulary.Optional.Where(purpose => !answers.ContainsKey(purpose)).ToList();
        if (missing.Count > 0 && !unknown && !unanswered)
        {
            errors.Add(("decisions",
                $"Answer every purpose. Missing: {string.Join(", ", missing.Select(ConsentVocabulary.Wire))}."));
        }

        return [.. ConsentVocabulary.Optional
            .Where(answers.ContainsKey)
            .Select(purpose => (purpose, answers[purpose]))];
    }

    private static ConsentSource SourceOf(List<(string, string)> errors, string? sent)
    {
        var value = (sent ?? string.Empty).Trim();
        if (value.Length == 0)
        {
            errors.Add(("source", "Say where this answer was given."));
            return ConsentSource.Banner;
        }

        if (ConsentVocabulary.ReadSource(value) is { } source)
        {
            return source;
        }

        errors.Add(("source", "Say where this answer was given."));
        return ConsentSource.Banner;
    }

    /// <summary>
    /// The decisions as the banner and the page read them: every purpose named, including the ones never
    /// answered, so neither has to know that an absent row means no.
    /// </summary>
    private static ConsentServiceModel ToServiceModel(IReadOnlyList<AccountConsentDecision> latest)
    {
        var decisions = new List<ConsentDecisionServiceModel>(ConsentVocabulary.All.Count);
        var answered = true;

        foreach (var purpose in ConsentVocabulary.All)
        {
            if (purpose == ConsentPurpose.Essential)
            {
                decisions.Add(new ConsentDecisionServiceModel(
                    ConsentVocabulary.Wire(purpose), Granted: true, Required: true, DecidedAt: null, Source: null));
                continue;
            }

            var standing = latest.FirstOrDefault(decision => decision.Purpose == purpose);
            var current = standing is not null && standing.PolicyVersion == ConsentVocabulary.PolicyVersion;
            answered &= current;

            decisions.Add(new ConsentDecisionServiceModel(
                ConsentVocabulary.Wire(purpose),
                Granted: current && standing!.Granted,
                Required: false,
                DecidedAt: current ? standing!.DecidedAt : null,
                Source: current ? ConsentVocabulary.Wire(standing!.Source) : null));
        }

        return new ConsentServiceModel(
            ConsentVocabulary.PolicyVersion, answered, decisions, ConsentOptionsServiceModel.Current);
    }

    private static OperationError AccountGone() =>
        OperationError.Of(AccountErrorCodes.AccountNotFound, "This account no longer exists.");

    private static OperationError Invalid(IEnumerable<(string Field, string Message)> errors) =>
        new(DataRightsErrorCodes.ConsentInvalid, InvalidRequestMessage, errors
            .GroupBy(error => error.Field, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Select(error => error.Message).ToArray(), StringComparer.Ordinal));
}
