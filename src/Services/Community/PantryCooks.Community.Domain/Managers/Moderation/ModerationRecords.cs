using System.Globalization;
using AiContracts = PantryCooks.Ai.Contracts;

namespace PantryCooks.Community.Domain.Managers.Moderation;

/// <summary>
/// One thing to put in the queue, as the producing service's event describes it (RP.3.2). The ids and the facts the
/// queue shows; nothing of the content itself.
/// </summary>
internal sealed record ModerationIntake(
    string Kind,
    string SubjectService,
    Guid SubjectId,
    int SubjectVersion,
    Guid? AuthorAccountId,
    string Title,
    DateTimeOffset SubmittedAt);

/// <summary>
/// What a model found, as the event described it and before Business has checked it (AI-07, RP.3.4).
/// </summary>
/// <param name="TaskId">The task Community asked for.</param>
/// <param name="ItemId">The item read.</param>
/// <param name="Spam">0 to 100.</param>
/// <param name="Toxicity">0 to 100.</param>
/// <param name="Flags">The reasons named.</param>
/// <param name="Note">One sentence for the moderator, or null.</param>
/// <param name="ModelName">What answered.</param>
/// <param name="PromptTemplateId">The template it answered from.</param>
/// <param name="PromptTemplateVersion">That template's version.</param>
/// <param name="ScoredAt">When the answer was accepted.</param>
internal sealed record ModerationScoredIntake(
    Guid TaskId,
    Guid ItemId,
    int Spam,
    int Toxicity,
    IReadOnlyList<string> Flags,
    string? Note,
    string ModelName,
    string PromptTemplateId,
    string PromptTemplateVersion,
    DateTimeOffset ScoredAt);

/// <summary>What intake did with one submission.</summary>
internal enum IntakeOutcome
{
    /// <summary>It was not in the queue and now is.</summary>
    Queued,

    /// <summary>Changes had been asked for; the author sent it back, so it is waiting again.</summary>
    Requeued,

    /// <summary>It is already waiting. Nothing was written.</summary>
    AlreadyQueued,

    /// <summary>This version has already been judged. Nothing was written.</summary>
    AlreadyDecided,
}

/// <summary>What a decision write did.</summary>
internal enum DecisionWrite
{
    Written,

    /// <summary>No item has that id.</summary>
    Unknown,

    /// <summary>The item has moved on since it was read. Nothing was written.</summary>
    Stale,

    /// <summary>The item is not waiting. Nothing was written.</summary>
    AlreadyDecided,
}

/// <summary>What the queue was asked for, after Business has checked it.</summary>
/// <param name="State">One state to answer, or null for every state.</param>
/// <param name="Kind">One kind to answer, or null for every kind.</param>
/// <param name="Sort">One of <see cref="ModerationQueueSorts"/>.</param>
/// <param name="After">The row the page starts after, or null at the start.</param>
/// <param name="Take">How many rows to read.</param>
internal sealed record ModerationQuery(
    string? State, string? Kind, string Sort, ModerationQueueCursorValue? After, int Take);

/// <summary>
/// Where a page resumes, in whichever order it was asked for.
/// </summary>
/// <remarks>
/// One type for both orders rather than two, because a cursor is only ever read back by the sort that wrote it:
/// <see cref="Risk"/> is null in a <c>queued</c> page and carries the figure in a <c>risk</c> one. Business refuses a
/// cursor whose shape does not match the sort it was handed, which is what stops a page resuming in the middle of an
/// order it was never written for.
/// </remarks>
/// <param name="QueuedAt">When the row it ended on last entered the queue.</param>
/// <param name="Id">That row's id, which breaks a tie.</param>
/// <param name="Risk">That row's risk figure in a risk-ordered page, or null — unscored, or ordered by queue.</param>
internal readonly record struct ModerationQueueCursorValue(DateTimeOffset QueuedAt, Guid Id, int? Risk);

/// <summary>What a scored answer writes onto one item (AI-07, RP.3.4).</summary>
/// <param name="ItemId">The item read.</param>
/// <param name="TaskId">The task it was asked about, which the stored row must still expect.</param>
/// <param name="Spam">0 to 100.</param>
/// <param name="Toxicity">0 to 100.</param>
/// <param name="Flags">The reasons named, already held to the published list by the AI service.</param>
/// <param name="Note">One sentence for the moderator, or null.</param>
/// <param name="ModelName">What answered.</param>
/// <param name="PromptTemplateId">The template it answered from.</param>
/// <param name="PromptTemplateVersion">That template's version.</param>
/// <param name="ScoredAt">When the answer was accepted.</param>
internal sealed record ModerationScoreUpdate(
    Guid ItemId,
    Guid TaskId,
    int Spam,
    int Toxicity,
    IReadOnlyList<string> Flags,
    string? Note,
    string ModelName,
    string PromptTemplateId,
    string PromptTemplateVersion,
    DateTimeOffset ScoredAt);

/// <summary>What intake wrote, and the scoring it should ask for.</summary>
/// <param name="Outcome">What intake did with the submission.</param>
/// <param name="Scoring">
/// The score to ask the AI service for, or null — because nothing was written, or because this deployment scores
/// nothing.
/// </param>
internal sealed record ModerationIntakeWrite(IntakeOutcome Outcome, ModerationScoreRequest? Scoring);

/// <summary>One piece of scoring to ask for, as the command carries it.</summary>
/// <param name="TaskId">The id Community chose for the work, which its answer names back.</param>
/// <param name="ItemId">The item to read, which is the subject the AI service is given.</param>
/// <param name="Kind">The kind of thing it is, for the log line only; the AI service reads it from Community itself.</param>
internal sealed record ModerationScoreRequest(Guid TaskId, Guid ItemId, string Kind);

/// <summary>What a score write did.</summary>
internal enum ScoreWrite
{
    /// <summary>The item now carries it.</summary>
    Written,

    /// <summary>No item of that id, or no score row expecting an answer. Nothing was written.</summary>
    Unknown,

    /// <summary>
    /// The row is waiting for a different task, or is not waiting at all. Nothing was written: the item has been
    /// asked about again since, and an older reading must not overwrite a newer one.
    /// </summary>
    Superseded,
}

/// <summary>
/// The queue's cursor: where the last page ended, opaque to the caller. Ticks rather than a formatted time, so it
/// reads back to exactly the instant it was written from, as the admin audit log's cursor does.
/// </summary>
/// <remarks>
/// A risk-ordered page writes a third part, the figure it ended on; a queue-ordered page writes two, exactly as it
/// did before RP.3.4, so a cursor already in a moderator's hands still reads. A cursor of the wrong shape for the
/// sort it is handed to is refused by Business rather than resumed in an order it was never written for.
/// </remarks>
internal static class ModerationQueueCursor
{
    /// <summary>
    /// What a row with no score is ordered as. Below every real figure, so an unscored item comes after every scored
    /// one in a risk-ordered page — and does so in one comparison, rather than as a separate pass over nulls.
    /// </summary>
    public const int Unscored = -1;

    public static string Write(ModerationQueueCursorValue value) =>
        value.Risk is { } risk
            ? string.Create(CultureInfo.InvariantCulture, $"{value.QueuedAt.UtcTicks}.{value.Id:N}.{risk}")
            : string.Create(CultureInfo.InvariantCulture, $"{value.QueuedAt.UtcTicks}.{value.Id:N}");

    public static ModerationQueueCursorValue? Read(string cursor)
    {
        var parts = cursor.Split('.');

        if (parts.Length is not (2 or 3)
            || !long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks)
            || ticks < DateTimeOffset.MinValue.UtcTicks || ticks > DateTimeOffset.MaxValue.UtcTicks
            || !Guid.TryParseExact(parts[1], "N", out var id))
        {
            return null;
        }

        if (parts.Length == 2)
        {
            return new ModerationQueueCursorValue(new DateTimeOffset(ticks, TimeSpan.Zero), id, null);
        }

        // A risk-ordered page's third part. Bounded to the figures the order actually uses — the scores the AI
        // service accepts, plus Unscored for a row with no reading — so a hand-written cursor cannot ask the
        // database to seek from a figure no row can hold. Signed, because Unscored is negative.
        if (!int.TryParse(parts[2], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var risk)
            || risk < Unscored || risk > AiContracts.ModerationScoreFlags.MaxScore)
        {
            return null;
        }

        return new ModerationQueueCursorValue(new DateTimeOffset(ticks, TimeSpan.Zero), id, risk);
    }
}

/// <summary>How the queue's rows become what a moderator reads.</summary>
internal static class ModerationMapping
{
    public static ModerationItemServiceModel ToModel(ModerationItem item) => new(
        item.Id,
        item.Kind,
        item.SubjectService,
        item.SubjectId,
        item.SubjectVersion,
        item.Title,
        item.AuthorAccountId,
        item.SubmittedAt,
        item.QueuedAt,
        item.State,
        item.Decision,
        item.Reason,
        item.DecidedByAccountId,
        item.DecidedAt,
        item.Version,
        item.DuplicateOfItemId,
        ToScore(item.Score),
        item.ReportCount);

    /// <summary>
    /// What a model found, as a moderator reads it — with the words its label uses, so no page chooses them.
    /// </summary>
    /// <remarks>
    /// The flags come back in the published list's own order rather than the order the rows happen to be read in, so
    /// two moderators looking at one item see the same row.
    /// </remarks>
    public static ModerationScoreServiceModel? ToScore(ModerationScore? score)
    {
        if (score is null)
        {
            return null;
        }

        var provenance = score is { ModelName: { } model, PromptTemplateId: { } template, PromptTemplateVersion: { } version }
            ? $"{model}, prompt {template} {version}"
            : null;

        return new ModerationScoreServiceModel(
            score.State,
            score.Spam,
            score.Toxicity,
            score.RiskScore,
            [.. AiContracts.ModerationScoreFlags.All.Where(
                flag => score.Flags.Any(row => string.Equals(row.Flag, flag, StringComparison.Ordinal)))],
            score.Note,
            score.FailureReason,

            // "Read by AI": a model read the item and reported on it. The server's word, as the AI service's own
            // provenance carries it (AiGeneratedKind.Read).
            score.State == ModerationScoreStates.Scored ? "read" : null,
            provenance,
            score.ScoredAt);
    }

    /// <summary>
    /// One of the account's own submissions as its author reads it (CM-01, RP.3.5): the decision and its words, and
    /// every decision ever taken on it. No moderator and no model's score — what the author is owed is what was
    /// decided and why (PC-305).
    /// </summary>
    public static AuthorModerationItemServiceModel ToAuthorModel(ModerationItem item) => new(
        item.Kind,
        item.SubjectService,
        item.SubjectId,
        item.SubjectVersion,
        item.State,
        item.Decision,
        item.Reason,
        item.QueuedAt,
        item.DecidedAt,
        [.. item.Decisions
            .OrderBy(decision => decision.DecidedAt)
            .ThenBy(decision => decision.Id)
            .Select(decision => new AuthorModerationDecisionServiceModel(
                decision.Decision, decision.Reason, decision.DecidedAt))]);

    public static ModerationItemDetailServiceModel ToDetail(
        ModerationItem item,
        Reviews.ReviewSubject? review = null,
        MadeIts.MadeItSubject? madeIt = null,
        Profiles.ProfileSubject? profile = null,
        IReadOnlyList<Reports.ContentReport>? reports = null) => new(
        ToModel(item),
        [.. item.Decisions
            .OrderBy(decision => decision.DecidedAt)
            .ThenBy(decision => decision.Id)
            .Select(decision => new ModerationDecisionServiceModel(
                decision.Decision, decision.Reason, decision.DecidedByAccountId, decision.DecidedAt))],

        // A review's own words, in full, for one of Community's own items; nothing for any other kind (RP.3.7).
        review is null
            ? null
            : new ModerationReviewServiceModel(
                review.Stars, review.Body, review.BodyState, review.RecipeId, review.RecipeTitle, review.RecipeSlug),

        // And a check-in's note and every photograph of the reading being judged (CM-04, RP.3.8): a moderator who
        // cannot see a picture cannot decide about it.
        madeIt is null
            ? null
            : new ModerationMadeItServiceModel(
                madeIt.Note,
                madeIt.ContentState,
                madeIt.MadeOn,
                madeIt.RecipeId,
                madeIt.RecipeTitle,
                madeIt.RecipeSlug,
                MadeIts.MadeItMapping.Pictures(
                    [.. madeIt.Photos.Select(picture => picture.AssetId)],
                    madeIt.Photos.ToDictionary(picture => picture.AssetId))),

        // And a profile's name, bio and picture (CM-08, RP.3.9), for the same reason: a moderator deciding whether a
        // stranger may read this name and see this face has to read and see them.
        profile is null
            ? null
            : new ModerationProfileServiceModel(
                profile.Handle,
                profile.DisplayName,
                profile.Bio,
                profile.ContentState,
                profile.Picture is null
                    ? null
                    : MadeIts.MadeItMapping.Pictures(
                        [profile.Picture.AssetId],
                        new Dictionary<Guid, MadeIts.CommunityPictureRecord>
                        {
                            [profile.Picture.AssetId] = profile.Picture,
                        })[0]),

        // And what members said is wrong with it (CM-13, RP.3.10), newest first: a report reopens the thing, and a
        // moderator who could not read why would be looking at an item that came back for no reason they can see.
        [.. (reports ?? []).Select(Reports.ReportMapping.ToModerationModel)]);
}
