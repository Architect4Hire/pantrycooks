using PantryCooks.BuildingBlocks.Problems;

namespace PantryCooks.Identity.Domain.Managers.Consent;

// ViewModels: HTTP input. Every field is nullable and checked in Business.

/// <summary>One or more consent decisions, each naming the version of the wording the person was shown.</summary>
public sealed record RecordConsentViewModel(string? Source, IReadOnlyList<ConsentDecisionViewModel?>? Decisions);

public sealed record ConsentDecisionViewModel(string? Purpose, int? Version, bool? Granted);

// ServiceModels: application output.

/// <summary>What is asked, in which words, and where: the same for everyone, signed in or not.</summary>
public sealed record ConsentPolicyServiceModel(IReadOnlyList<ConsentPurposeServiceModel> Purposes);

public sealed record ConsentPurposeServiceModel(string Key, int Version, string AskedBy, string Label, string Description);

/// <summary>The signed-in account's current answer to every purpose.</summary>
public sealed record ConsentServiceModel(IReadOnlyList<ConsentStateServiceModel> Purposes);

/// <param name="State"><c>unset</c> (never answered, or answered to older wording), <c>granted</c> or <c>denied</c>.</param>
/// <param name="DecidedAt">When the current answer was given; null while unset.</param>
public sealed record ConsentStateServiceModel(string Purpose, int Version, string State, DateTimeOffset? DecidedAt);

public static class ConsentStates
{
    public const string Unset = "unset";
    public const string Granted = "granted";
    public const string Denied = "denied";
}

public static class ConsentErrorCodes
{
    public const string Invalid = "account.consent.invalid";

    /// <summary>
    /// A decision named a version of a purpose's wording that is no longer current. Nothing was recorded: read the
    /// policy again and show the person the current words.
    /// </summary>
    [RetryAdvice(ProblemRetry.Reread)]
    public const string Outdated = "account.consent.outdated.conflict";
}
