using PantryCooks.Media.Contracts;

namespace PantryCooks.Community.Domain.Managers.MadeIts;

/// <summary>
/// One check-in to write, after Business has checked it (CM-04, RP.3.8): whose, which recipe, on what day, the note
/// and the photographs.
/// </summary>
/// <param name="RecipeId">The recipe, which Community's copy must hold as public.</param>
/// <param name="AccountId">The session's account. Never a request field (<c>.claude/rules/tenancy.md</c>).</param>
/// <param name="Note">The note as the author wrote it, trimmed, or null for a check-in with none.</param>
/// <param name="PhotoAssetIds">
/// The photographs, in the author's own order, each already checked to be ready and this account's own.
/// </param>
internal sealed record MadeItWrite(
    Guid RecipeId, Guid AccountId, string? Note, IReadOnlyList<Guid> PhotoAssetIds);

/// <summary>What a check-in write did.</summary>
internal enum MadeItWriteOutcome
{
    /// <summary>It was written: a new check-in for the day, or its content changed.</summary>
    Written,

    /// <summary>Community's copy holds no public recipe with that id. Nothing was written.</summary>
    UnknownRecipe,

    /// <summary>
    /// One of the photographs is not one this account uploaded and PantryCooks has finished. Nothing was written: a
    /// check-in missing the picture the cook chose is not the check-in they asked for.
    /// </summary>
    PictureNotReady,

    /// <summary>
    /// The account has checked in with something to show as many times today as this deployment allows. The check-in
    /// itself was not written either: a cook who is told "not today" has not checked in, and a half-written answer
    /// would be worse than a refusal (RP.3.7's rule for words, applied here).
    /// </summary>
    TooManyCheckIns,
}

/// <summary>What one check-in write changed.</summary>
/// <param name="Outcome">What it did.</param>
/// <param name="AssetId">
/// The photograph the write was refused over, for <see cref="MadeItWriteOutcome.PictureNotReady"/>; otherwise
/// <c>null</c>. The field it is named in is Business's to work out, because only Business saw the request's order.
/// </param>
internal sealed record MadeItWriteResult(MadeItWriteOutcome Outcome, Guid? AssetId = null);

/// <summary>
/// What a moderator's decision does to a check-in's content (CM-04, RP.3.8), worked out by Business and carried
/// down, as an <c>AdminAuditEntryDraft</c> is.
/// </summary>
/// <param name="MadeItId">The check-in the decision is about.</param>
/// <param name="ContentVersion">
/// The reading of the note and the photographs it was made about. A check-in whose content has changed since is left
/// alone (PC-263's rule).
/// </param>
/// <param name="ContentState">The state the content is left in: one of <c>MadeItContentStates</c>.</param>
/// <param name="Publish">Whether that content becomes what the gallery shows.</param>
/// <param name="Reason">The moderator's words, or null for an approval.</param>
/// <param name="Withdraw">
/// Whether this decision takes down a reading the public is already reading (CM-13, RP.3.10). True of anything but an
/// approval, and it only ever bites when the reading decided about <em>is</em> the published one — which a report is
/// what brings about (PC-358). An edit refused is a different reading from the published one, so what a moderator
/// passed stays on the page, exactly as RC-11 says (PC-325, PC-341). Changes asked of a reading that is public take
/// it down while its author fixes it (PC-362).
/// </param>
internal sealed record MadeItDecision(
    Guid MadeItId, int ContentVersion, string ContentState, bool Publish, string? Reason, bool Withdraw = false);

/// <summary>
/// What Media said about one ready picture, as Community's projection applies it: the event's own fields and the
/// instant it was published, so an older delivery is ignored (<c>.claude/rules/messaging.md</c>, "Consuming").
/// </summary>
internal sealed record CommunityPictureUpdate(
    MediaReadyV1 Picture, Guid OwnerAccountId, DateTimeOffset OccurredAt);

/// <summary>One projected picture as a repository reads it, with its renditions narrowest first.</summary>
/// <param name="AssetId">Media's asset id.</param>
/// <param name="Width">The intrinsic width.</param>
/// <param name="Height">The intrinsic height.</param>
/// <param name="AltText">The uploader's words, or null.</param>
/// <param name="RightsHolder">Who holds the copyright, or null.</param>
/// <param name="Attribution">The credit line, or null.</param>
/// <param name="Renditions">Its renditions.</param>
internal sealed record CommunityPictureRecord(
    Guid AssetId,
    int Width,
    int Height,
    string? AltText,
    string? RightsHolder,
    string? Attribution,
    IReadOnlyList<CommunityRenditionRecord> Renditions);

/// <summary>One rendition as a repository reads it.</summary>
internal sealed record CommunityRenditionRecord(
    Guid Id, string Format, string MediaType, int Width, int Height, long ByteSize);

/// <summary>
/// One check-in as a moderator reads it (CM-04, RP.3.8): the note in full and every photograph drawn, which is the
/// whole of what the decision is about.
/// </summary>
/// <remarks>
/// Community owns the check-in and the projection its pictures are drawn from, so reading one is a read of its own
/// store and not a call to another service — which is what PC-259 forbids. A photograph nobody could see would be a
/// rubber stamp, and "photos go through moderation" would mean nothing (RP.3.8).
/// </remarks>
/// <param name="MadeItId">Community's id for the check-in.</param>
/// <param name="Note">The note as its author wrote it, in full, or null. Untrusted text, wherever it is read.</param>
/// <param name="ContentState">Where the content is: one of <c>MadeItContentStates</c>.</param>
/// <param name="MadeOn">The day it was made.</param>
/// <param name="RecipeId">The recipe made, which the page links to.</param>
/// <param name="RecipeTitle">Its title, from Community's copy, or null where the copy has not caught up.</param>
/// <param name="RecipeSlug">Its slug, likewise.</param>
/// <param name="Photos">Every photograph of the reading being judged, drawn from Community's own projection.</param>
internal sealed record MadeItSubject(
    Guid MadeItId,
    string? Note,
    string ContentState,
    DateOnly MadeOn,
    Guid RecipeId,
    string? RecipeTitle,
    string? RecipeSlug,
    IReadOnlyList<CommunityPictureRecord> Photos);

/// <summary>
/// What a moderator's decision does to a check-in's content (CM-04, RP.3.8). A policy, pure, so the moderators'
/// Business and the check-in's own agree about it without either calling the other — as
/// <c>ReviewModeration</c> is for a review's words.
/// </summary>
internal static class MadeItModeration
{
    /// <summary>Whether a queued item is one of Community's own check-ins.</summary>
    public static bool IsOwnMadeIt(string kind, string subjectService) =>
        string.Equals(kind, PantryCooks.Community.Contracts.ModerationKinds.MadeIt, StringComparison.Ordinal)
        && string.Equals(subjectService, Moderation.ModerationSubjectServices.Community, StringComparison.Ordinal);

    /// <summary>
    /// What <paramref name="decision"/> does to the queued item, or null when the item is not one of Community's own
    /// check-ins.
    /// </summary>
    public static MadeItDecision? DecisionFor(
        string kind, string subjectService, Guid subjectId, int subjectVersion, string decision, string? reason)
    {
        if (!IsOwnMadeIt(kind, subjectService))
        {
            return null;
        }

        var state = decision switch
        {
            PantryCooks.Community.Contracts.ModerationDecisions.Approved =>
                PantryCooks.Community.Contracts.MadeItContentStates.Published,
            PantryCooks.Community.Contracts.ModerationDecisions.Rejected =>
                PantryCooks.Community.Contracts.MadeItContentStates.Rejected,
            PantryCooks.Community.Contracts.ModerationDecisions.ChangesRequested =>
                PantryCooks.Community.Contracts.MadeItContentStates.ChangesRequested,
            _ => throw new ArgumentOutOfRangeException(nameof(decision), decision, "That is not a decision."),
        };

        return new MadeItDecision(
            subjectId,
            subjectVersion,
            state,
            Publish: decision == PantryCooks.Community.Contracts.ModerationDecisions.Approved,
            reason,

            // Anything but an approval takes down the reading it was taken about, where that reading is the one the
            // public reads — which is what a report brings about, and the only way a published reading is ever judged
            // twice (CM-13, RP.3.10, PC-358). Changes asked of a reading that is *public* take it down while its
            // author fixes it: "nothing becomes public" cannot mean "and what is public stays there" (PC-362).
            Withdraw: decision != PantryCooks.Community.Contracts.ModerationDecisions.Approved);
    }
}
