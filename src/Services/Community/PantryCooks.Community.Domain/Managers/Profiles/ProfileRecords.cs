using PantryCooks.Community.Domain.Managers.MadeIts;

namespace PantryCooks.Community.Domain.Managers.Profiles;

/// <summary>
/// One profile to write, after Business has checked it (CM-08, RP.3.9): whose, the handle it would take on a first
/// write, and the card a moderator will read.
/// </summary>
/// <param name="AccountId">The session's account. Never a request field (<c>.claude/rules/tenancy.md</c>).</param>
/// <param name="Handle">The handle, folded; read only when the account has no profile yet.</param>
/// <param name="DisplayName">The name, trimmed.</param>
/// <param name="Bio">The sentence under it, trimmed, or null.</param>
/// <param name="PictureAssetId">The picture, or null.</param>
/// <param name="Visibility">
/// One of <c>ProfileVisibilities</c>, or null to keep what the profile has (CM-13, RP.3.10). Never part of the card:
/// a change to it alone writes no queue item and spends no allowance.
/// </param>
internal sealed record ProfileWrite(
    Guid AccountId,
    string Handle,
    string DisplayName,
    string? Bio,
    Guid? PictureAssetId,
    string? Visibility = null);

/// <summary>What a profile write did.</summary>
internal enum ProfileWriteOutcome
{
    /// <summary>It was written: a new profile, or its card changed.</summary>
    Written,

    /// <summary>Another account already has that handle. Nothing was written.</summary>
    HandleTaken,

    /// <summary>
    /// A handle was sent that is not the one this profile already has. The handle is fixed once chosen, and a
    /// request that would change it is refused rather than quietly ignored.
    /// </summary>
    HandleFixed,

    /// <summary>
    /// The picture is not one this account uploaded as a profile picture and PantryCooks has finished. Nothing was
    /// written: a profile missing the picture its owner chose is not the profile they asked for.
    /// </summary>
    PictureNotReady,

    /// <summary>
    /// The account has sent as many readings of its profile today as this deployment allows. Nothing was written.
    /// </summary>
    TooManyEdits,
}

/// <summary>What one profile write changed.</summary>
/// <param name="Outcome">What it did.</param>
internal sealed record ProfileWriteResult(ProfileWriteOutcome Outcome);

/// <summary>
/// What a moderator's decision does to a profile (CM-08, RP.3.9), worked out by Business and carried down, as an
/// <c>AdminAuditEntryDraft</c> is.
/// </summary>
/// <param name="ProfileId">The profile the decision is about.</param>
/// <param name="ContentVersion">
/// The reading of the card it was made about. A profile whose card has changed since is left alone (PC-263's rule).
/// </param>
/// <param name="ContentState">The state the card is left in: one of <c>ProfileContentStates</c>.</param>
/// <param name="Publish">Whether that card becomes what the public page shows.</param>
/// <param name="Reason">The moderator's words, or null for an approval.</param>
/// <param name="Withdraw">
/// Whether this decision takes down a reading the public is already reading (CM-13, RP.3.10). True of anything but an
/// approval, and it only ever bites when the reading decided about <em>is</em> the published one — which a report is
/// what brings about (PC-358). An edit refused is a different reading from the published one, so what a moderator
/// passed stays on the page, exactly as RC-11 says (PC-325, PC-341). Changes asked of a reading that is public take
/// it down while its author fixes it (PC-362).
/// </param>
internal sealed record ProfileDecision(
    Guid ProfileId, int ContentVersion, string ContentState, bool Publish, string? Reason, bool Withdraw = false);

/// <summary>
/// One profile as a moderator reads it (CM-08, RP.3.9): the name, the whole of the bio and the picture drawn, which
/// is the whole of what the decision is about.
/// </summary>
/// <remarks>
/// Community owns the profile and the projection its picture is drawn from, so reading one is a read of its own
/// store and not a call to another service — which is what PC-259 forbids. A picture nobody could see would be a
/// rubber stamp, exactly as a check-in's would (PC-339).
/// </remarks>
/// <param name="ProfileId">Community's id for the profile.</param>
/// <param name="Handle">Its public address.</param>
/// <param name="DisplayName">The name being judged. Untrusted text, wherever it is read.</param>
/// <param name="Bio">The sentence under it, in full, or null.</param>
/// <param name="ContentState">Where the card is: one of <c>ProfileContentStates</c>.</param>
/// <param name="Picture">The picture being judged, drawn from Community's own projection, or null.</param>
internal sealed record ProfileSubject(
    Guid ProfileId,
    string Handle,
    string DisplayName,
    string? Bio,
    string ContentState,
    CommunityPictureRecord? Picture);

/// <summary>One recipe on a profile as a repository reads it (CM-08, RP.3.9).</summary>
/// <param name="RecipeId">The recipe.</param>
/// <param name="Title">Its title, from Community's copy.</param>
/// <param name="Slug">Its slug.</param>
/// <param name="PublishedAt">When it first became public.</param>
/// <param name="RatingCount">How many have rated it, from Community's own figures.</param>
/// <param name="RatingSum">The sum of their stars, from which the average is divided in one place.</param>
internal sealed record ProfileRecipeRecord(
    Guid RecipeId, string Title, string Slug, DateTimeOffset PublishedAt, int RatingCount, int RatingSum);
