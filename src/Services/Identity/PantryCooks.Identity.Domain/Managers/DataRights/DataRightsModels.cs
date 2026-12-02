using PantryCooks.BuildingBlocks.Problems;

namespace PantryCooks.Identity.Domain.Managers.DataRights;

// ViewModels: HTTP input. Every field is nullable and checked in Business, so a missing field is a field error
// with the operation's own code rather than a framework 400.

/// <summary>One purpose's answer as the banner or the privacy page submits it.</summary>
public sealed record ConsentDecisionViewModel(string? Purpose, bool? Granted);

/// <summary>
/// Every optional purpose's answer, together. A <c>PUT</c> replaces, and a purpose left out is refused rather
/// than read as a refusal: an absent answer and a stated "no" are different facts, and only one of them is proof.
/// </summary>
public sealed record SaveConsentViewModel(IReadOnlyList<ConsentDecisionViewModel>? Decisions, string? Source);

/// <summary>
/// Deleting the account. The current password is the proof the person at the keyboard owns it; a wrong one counts
/// toward lockout exactly as a wrong password change does.
/// </summary>
public sealed record DeleteAccountViewModel(string? CurrentPassword);

// ServiceModels: application output.

/// <param name="DecidedAt">Null when this purpose has never been answered under the current policy version.</param>
public sealed record ConsentDecisionServiceModel(
    string Purpose, bool Granted, bool Required, DateTimeOffset? DecidedAt, string? Source);

/// <summary>
/// The account's consent, with the purposes it may answer. The catalogue travels with the record so the banner
/// and the page hold no vocabulary of their own.
/// </summary>
/// <param name="Answered">
/// True when every optional purpose has an answer under <paramref name="PolicyVersion"/>. The banner shows itself
/// when this is false, and never again once it is true — until the policy version changes.
/// </param>
public sealed record ConsentServiceModel(
    int PolicyVersion,
    bool Answered,
    IReadOnlyList<ConsentDecisionServiceModel> Decisions,
    ConsentOptionsServiceModel Options);

/// <summary>The terms the banner and the privacy page draw themselves from.</summary>
public sealed record ConsentOptionsServiceModel(
    IReadOnlyList<string> Purposes, IReadOnlyList<string> Optional, IReadOnlyList<string> Sources)
{
    public static readonly ConsentOptionsServiceModel Current = new(
        ConsentVocabulary.Purposes,
        [.. ConsentVocabulary.Optional.Select(ConsentVocabulary.Wire)],
        ConsentVocabulary.Sources);
}

/// <summary>
/// The consent policy itself: which purposes exist and which version of the policy they belong to. Platform
/// reference data — the same for every visitor, personal to nobody — so it is read without a session.
/// </summary>
/// <remarks>
/// The banner has to be able to ask a visitor who has no account, and record the answer in their own browser
/// against the version of the policy they were shown. Without this route the browser would have to keep its own
/// copy of the version, which would drift from the server's the first time the policy changed, and an answer
/// taken under the old one would be read as current.
/// </remarks>
public sealed record ConsentPolicyServiceModel(int PolicyVersion, ConsentOptionsServiceModel Options)
{
    public static readonly ConsentPolicyServiceModel Current =
        new(ConsentVocabulary.PolicyVersion, ConsentOptionsServiceModel.Current);
}

/// <summary>One group of the account's data, as the export manifest and the privacy page name it.</summary>
/// <param name="Disposition"><c>tombstoned</c>, <c>erased</c>, <c>transport-cleared</c> or <c>not-account-data</c>.</param>
public sealed record AccountDataGroupServiceModel(string Name, string Holds, string Disposition, string? File);

/// <summary>
/// An export request as its operation resource (<c>.claude/rules/api-contract.md</c>, "Resource conventions").
/// </summary>
/// <param name="Status"><c>ready</c> while it can be downloaded, <c>expired</c> after that.</param>
/// <param name="Contents">What the archive holds, from <see cref="AccountDataMap"/>.</param>
public sealed record AccountExportServiceModel(
    string ExportId,
    string Status,
    DateTimeOffset RequestedAt,
    DateTimeOffset? ReadyAt,
    DateTimeOffset ExpiresAt,
    int Downloads,
    string FileName,
    IReadOnlyList<AccountDataGroupServiceModel> Contents)
{
    public const string Ready = "ready";
    public const string Expired = "expired";
}

/// <summary>The archive, as the controller sends it: bytes, a media type and a file name.</summary>
public sealed record AccountExportArchiveServiceModel(byte[] Bytes, string FileName)
{
    public const string MediaType = "application/zip";
}

/// <summary>
/// A finished deletion, with what it erased. Said in the answer as well as on the page, so the list the person
/// was shown is the list the server acted on.
/// </summary>
public sealed record AccountDeletedServiceModel(string Status, IReadOnlyList<AccountDataGroupServiceModel> Erased)
{
    public const string Deleted = "deleted";
}

/// <summary>
/// Stable error codes for the consent, export and deletion routes (<c>.claude/rules/api-contract.md</c>,
/// "Shapes"). A client branches on them, so renaming one is a breaking change.
/// </summary>
public static class DataRightsErrorCodes
{
    /// <summary>A purpose outside the list, one left out, one sent twice, or an unknown source.</summary>
    public const string ConsentInvalid = "account.consent.invalid";

    /// <summary>No export by that id belongs to this account. The same answer as one that never existed.</summary>
    public const string ExportNotFound = "account.export.not_found";

    /// <summary>The export has expired. Asking for a new one is what cures it, so the advice is not to retry this.</summary>
    public const string ExportGone = "account.export.gone";

    /// <summary>
    /// The account has asked for as many exports as it may in a day. It carries the caller's own figures only,
    /// and the instant the allowance resolves at.
    /// </summary>
    public const string ExportExhausted = "account.export.exhausted";

    /// <summary>No password, or not this account's password.</summary>
    public const string DeletionInvalid = "account.deletion.invalid";
}
