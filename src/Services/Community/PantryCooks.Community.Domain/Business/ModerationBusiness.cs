using PantryCooks.BuildingBlocks.Audit;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Community.Contracts;
using PantryCooks.Community.Domain.Data;
using PantryCooks.Community.Domain.Managers.MadeIts;
using PantryCooks.Community.Domain.Managers.Moderation;
using PantryCooks.Community.Domain.Managers.Profiles;
using PantryCooks.Community.Domain.Managers.Reports;
using PantryCooks.Community.Domain.Managers.Reviews;
using AiContracts = PantryCooks.Ai.Contracts;

namespace PantryCooks.Community.Domain.Business;

/// <summary>
/// The moderation queue's rules (RP.3.2, AD-02): what a moderator may ask the queue for, what a decision must say,
/// and which of them the audit log records. Nothing here is a model's: AI scoring orders and flags the queue, and a
/// person decides (<c>.claude/rules/community.md</c>, "Moderation").
/// </summary>
internal interface IModerationBusiness
{
    Task<OperationResult<ModerationQueueServiceModel>> ListAsync(
        string? state, string? kind, string? sort, string? cursor, int? limit, CancellationToken cancellationToken);

    Task<OperationResult<ModerationItemDetailServiceModel>> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// What moderation has decided about this account's own submissions, newest in the queue first (CM-01, RP.3.5).
    /// </summary>
    Task<OperationResult<AuthorModerationPageServiceModel>> ListForAuthorAsync(
        Guid accountId, string? subjectService, Guid? subjectId, string? cursor, int? limit,
        CancellationToken cancellationToken);

    Task<OperationResult<ModerationItemDetailServiceModel>> DecideAsync(
        Guid id, DecideModerationItemViewModel input, CancellationToken cancellationToken);

    /// <summary>
    /// Puts one thing in the queue, as its own service's event describes it. Answers what intake did; a message that
    /// cannot be queued at all answers null, which the consumer dead-letters.
    /// </summary>
    Task<IntakeOutcome?> QueueAsync(ModerationIntake intake, CancellationToken cancellationToken);

    /// <summary>
    /// One queued item as another service reads it back (AI-07, RP.3.4): exactly what Community holds, with no
    /// author on it. Null when there is no such item.
    /// </summary>
    Task<ModerationQueueItemV1?> FindForServiceAsync(Guid itemId, CancellationToken cancellationToken);

    /// <summary>
    /// Records what a model found in one item (AI-07, RP.3.4). Answers false where nothing was written, which a
    /// consumer completes rather than retries.
    /// </summary>
    Task<bool> ScoreAsync(ModerationScoredIntake scored, CancellationToken cancellationToken);

    /// <summary>Records that the AI service could not answer about one task it was asked.</summary>
    Task<bool> ScoreUnavailableAsync(Guid taskId, string reason, CancellationToken cancellationToken);

    /// <summary>
    /// Clears an account from the queue and publishes Community's answer (PC-53). No rule of its own today, and here
    /// all the same: the seam is facade to business to data layer, so the rule that one day decides what an erasure
    /// keeps has somewhere to live (PC-269).
    /// </summary>
    Task<int> EraseAccountAsync(Guid accountId, CancellationToken cancellationToken);
}

internal sealed class ModerationBusiness(IModerationDataLayer moderation, ICurrentCaller caller) : IModerationBusiness
{
    /// <summary>How many rows one page of the queue holds by default.</summary>
    public const int DefaultPageSize = 50;

    /// <summary>The most rows one page may hold.</summary>
    public const int MaxPageSize = 100;

    /// <summary>What a moderator asks for to read every state at once.</summary>
    public const string AnyState = "all";

    public async Task<OperationResult<AuthorModerationPageServiceModel>> ListForAuthorAsync(
        Guid accountId, string? subjectService, Guid? subjectId, string? cursor, int? limit,
        CancellationToken cancellationToken)
    {
        if (limit is { } size && (size < 1 || size > MaxPageSize))
        {
            return OperationError.ForField(
                CommunityErrorCodes.QueueInvalid,
                "That is not a page size.",
                "limit",
                $"Ask for between 1 and {MaxPageSize}.");
        }

        string? service = null;
        if (!string.IsNullOrWhiteSpace(subjectService))
        {
            service = subjectService.Trim();

            // A service nothing in the queue belongs to is a question about nothing, not an empty page: a filter
            // that quietly matches nothing hides a typo in a client.
            if (!ModerationSubjectServices.All.Contains(service, StringComparer.Ordinal))
            {
                return OperationError.ForField(
                    CommunityErrorCodes.QueueInvalid,
                    "That is not a service the queue holds anything from.",
                    "service",
                    $"Ask for one of {string.Join(", ", ModerationSubjectServices.All)}.");
            }
        }

        (DateTimeOffset QueuedAt, Guid Id)? after = null;
        if (!string.IsNullOrWhiteSpace(cursor))
        {
            // The author's page is always newest first, so its cursor is the queue-ordered pair and never a risk
            // figure, which an author is not shown at all.
            if (ModerationQueueCursor.Read(cursor) is not { Risk: null } read)
            {
                return OperationError.ForField(
                    CommunityErrorCodes.CursorInvalid,
                    "That is not a cursor this page wrote.",
                    "cursor",
                    "Leave it out to read from the start.");
            }

            after = (read.QueuedAt, read.Id);
        }

        var take = limit ?? DefaultPageSize;

        var found = await moderation
            .ListForAuthorAsync(accountId, service, subjectId, after, take + 1, cancellationToken)
            .ConfigureAwait(false);

        var page = found.Take(take).ToList();

        return new AuthorModerationPageServiceModel(
            [.. page.Select(ModerationMapping.ToAuthorModel)],
            found.Count > take
                ? ModerationQueueCursor.Write(new ModerationQueueCursorValue(page[^1].QueuedAt, page[^1].Id, null))
                : null);
    }

    public async Task<OperationResult<ModerationQueueServiceModel>> ListAsync(
        string? state, string? kind, string? sort, string? cursor, int? limit, CancellationToken cancellationToken)
    {
        // The queue's own view is what is waiting; a moderator asks for a decided state, or for every state, by name.
        var asked = string.IsNullOrWhiteSpace(state) ? ModerationStates.Pending : state.Trim();
        string? wanted = asked == AnyState ? null : asked;

        if (wanted is not null && !ModerationStates.All.Contains(wanted, StringComparer.Ordinal))
        {
            return OperationError.ForField(
                CommunityErrorCodes.QueueInvalid,
                "That is not a state the queue holds.",
                "state",
                $"Ask for one of {string.Join(", ", ModerationStates.All)}, or '{AnyState}'.");
        }

        string? wantedKind = null;
        if (!string.IsNullOrWhiteSpace(kind))
        {
            wantedKind = kind.Trim();
            if (!ModerationKinds.All.Contains(wantedKind, StringComparer.Ordinal))
            {
                return OperationError.ForField(
                    CommunityErrorCodes.QueueInvalid,
                    "That is not a kind of thing the queue holds.",
                    "kind",
                    $"Ask for one of {string.Join(", ", ModerationKinds.All)}.");
            }
        }

        if (limit is { } size && (size < 1 || size > MaxPageSize))
        {
            return OperationError.ForField(
                CommunityErrorCodes.QueueInvalid,
                "That is not a page size the queue answers.",
                "limit",
                $"Ask for between 1 and {MaxPageSize} items.");
        }

        // Oldest first unless the moderator asks for the riskiest: a score orders the queue when somebody asks it to,
        // never on its own (RP.3.4).
        var wantedSort = string.IsNullOrWhiteSpace(sort) ? ModerationQueueSorts.Queued : sort.Trim();

        if (!ModerationQueueSorts.All.Contains(wantedSort, StringComparer.Ordinal))
        {
            return OperationError.ForField(
                CommunityErrorCodes.QueueInvalid,
                "That is not an order the queue answers in.",
                "sort",
                $"Ask for one of {string.Join(", ", ModerationQueueSorts.All)}.");
        }

        ModerationQueueCursorValue? after = null;
        if (!string.IsNullOrWhiteSpace(cursor))
        {
            after = ModerationQueueCursor.Read(cursor);
            if (after is null)
            {
                return OperationError.ForField(
                    CommunityErrorCodes.CursorInvalid,
                    "That is not a cursor this queue wrote.",
                    "cursor",
                    "Leave it out to read from the start.");
            }

            // A cursor carries the order it was written in. Resuming a risk-ordered page from a queue-ordered cursor
            // would read from the wrong place in a different order and quietly skip rows, which is worse than saying
            // so (.claude/rules/api-contract.md: changing pagination semantics is breaking).
            if ((after.Value.Risk is not null) != (wantedSort == ModerationQueueSorts.Risk))
            {
                return OperationError.ForField(
                    CommunityErrorCodes.CursorInvalid,
                    "That cursor was written for a different order.",
                    "cursor",
                    "Read the first page again in the order you want.");
            }
        }

        var take = limit ?? DefaultPageSize;

        // One more than the page, so the next cursor is written only when there really is a next page.
        var (rows, waiting) = await moderation
            .ListAsync(new ModerationQuery(wanted, wantedKind, wantedSort, after, take + 1), cancellationToken)
            .ConfigureAwait(false);

        var page = rows.Count > take ? rows.Take(take).ToList() : [.. rows];
        var next = rows.Count > take ? ModerationQueueCursor.Write(CursorOf(page[^1], wantedSort)) : null;

        return new ModerationQueueServiceModel(
            [.. page.Select(ModerationMapping.ToModel)], next, waiting);
    }

    /// <summary>Where a page ended, in the order it was read in.</summary>
    private static ModerationQueueCursorValue CursorOf(ModerationItem last, string sort) => new(
        last.QueuedAt,
        last.Id,
        sort == ModerationQueueSorts.Risk
            ? last.Score?.RiskScore ?? ModerationQueueCursor.Unscored
            : null);

    public async Task<OperationResult<ModerationItemDetailServiceModel>> GetAsync(
        Guid id, CancellationToken cancellationToken)
    {
        if (await moderation.FindAsync(id, cancellationToken).ConfigureAwait(false) is not { } item)
        {
            return NotFound();
        }

        // A review's own words, in full, for an item that is one of Community's (CM-03, RP.3.7). Nothing is read for
        // any other kind: a submitted recipe is Recipes' content, and the page links to it (PC-259).
        var review = ReviewModeration.IsOwnReview(item.Kind, item.SubjectService)
            ? await moderation.FindReviewSubjectAsync(item.SubjectId, cancellationToken).ConfigureAwait(false)
            : null;

        // And a check-in's note and photographs, likewise Community's own (CM-04, RP.3.8): "photos go through
        // moderation" means nothing unless the moderator sees them.
        var madeIt = MadeItModeration.IsOwnMadeIt(item.Kind, item.SubjectService)
            ? await moderation.FindMadeItSubjectAsync(item.SubjectId, cancellationToken).ConfigureAwait(false)
            : null;

        // And a profile's name, bio and picture, likewise Community's own (CM-08, RP.3.9): a moderator decides
        // whether a stranger may read this name and see this face, which they cannot do without seeing them.
        var profile = ProfileModeration.IsOwnProfile(item.Kind, item.SubjectService)
            ? await moderation.FindProfileSubjectAsync(item.SubjectId, cancellationToken).ConfigureAwait(false)
            : null;

        // And what members said is wrong with it (CM-13, RP.3.10). A report reopens an item a moderator had passed,
        // so the words that brought it back are beside it when they read it again.
        var reports = await moderation
            .ReportsForAsync(item.Kind, item.SubjectId, cancellationToken)
            .ConfigureAwait(false);

        return ModerationMapping.ToDetail(item, review, madeIt, profile, [.. reports]);
    }

    public async Task<OperationResult<ModerationItemDetailServiceModel>> DecideAsync(
        Guid id, DecideModerationItemViewModel input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);

        if (input.Version is not { } version)
        {
            return OperationError.ForField(
                CommunityErrorCodes.DecisionInvalid,
                "Say which version of the item you read.",
                "version",
                "Send the version the item was read at.");
        }

        var decision = input.Decision?.Trim();
        if (string.IsNullOrEmpty(decision) || !ModerationDecisions.All.Contains(decision, StringComparer.Ordinal))
        {
            return OperationError.ForField(
                CommunityErrorCodes.DecisionInvalid,
                "That is not a decision a moderator may take.",
                "decision",
                $"Send one of {string.Join(", ", ModerationDecisions.All)}.");
        }

        var reason = string.IsNullOrWhiteSpace(input.Reason) ? null : input.Reason.Trim();

        // A refusal and a request for changes are shown to the author, so each says why in the moderator's own words
        // (PC-258). An approval needs no justifying.
        if (reason is null && ModerationRules.RequiresReason(decision))
        {
            return OperationError.ForField(
                CommunityErrorCodes.DecisionInvalid,
                "Say why, in your own words: the author is shown it.",
                "reason",
                decision == ModerationDecisions.ChangesRequested
                    ? "Say what the author should change."
                    : "Say why it was refused.");
        }

        if (reason is { Length: > ModerationLengths.Reason })
        {
            return OperationError.ForField(
                CommunityErrorCodes.DecisionInvalid,
                "That reason is too long.",
                "reason",
                $"Use at most {ModerationLengths.Reason} characters.");
        }

        var existing = await moderation.FindAsync(id, cancellationToken).ConfigureAwait(false);
        if (existing is null)
        {
            return NotFound();
        }

        if (existing.State != ModerationStates.Pending)
        {
            return OperationError.Of(
                CommunityErrorCodes.AlreadyDecided,
                "This item has already been decided. Read it again to see what was decided and by whom.");
        }

        if (existing.Version != version)
        {
            return Stale();
        }

        var recorded = new AdminAuditEntryDraft(
            ModerationRules.AuditAction(decision),
            AdminAuditSubject.Of(id, existing.Kind),
            Reason: reason,
            From: existing.State,
            To: ModerationStates.For(decision));

        var moderator = Guid.TryParse(caller.AccountId, out var account) ? account : (Guid?)null;

        // What this decision does to one of Community's own reviews, worked out here and carried down, as the audit
        // entry is: the rule is Business's and the write is the data layer's (CM-03, RP.3.7).
        var review = ReviewModeration.DecisionFor(
            existing.Kind, existing.SubjectService, existing.SubjectId, existing.SubjectVersion, decision, reason);

        // And to one of its own check-ins (CM-04, RP.3.8). At most one of the two is ever set: an item is one kind of
        // thing.
        var madeIt = MadeItModeration.DecisionFor(
            existing.Kind, existing.SubjectService, existing.SubjectId, existing.SubjectVersion, decision, reason);

        // And to one of its own profiles (CM-08, RP.3.9). At most one of the three is ever set.
        var profile = ProfileModeration.DecisionFor(
            existing.Kind, existing.SubjectService, existing.SubjectId, existing.SubjectVersion, decision, reason);

        var written = await moderation
            .DecideAsync(
                id, version, decision, reason, moderator, recorded, review, madeIt, profile, cancellationToken)
            .ConfigureAwait(false);

        return written switch
        {
            DecisionWrite.Written => await GetAsync(id, cancellationToken).ConfigureAwait(false),
            DecisionWrite.Unknown => NotFound(),
            DecisionWrite.AlreadyDecided => OperationError.Of(
                CommunityErrorCodes.AlreadyDecided,
                "This item has already been decided. Read it again to see what was decided and by whom."),
            _ => Stale(),
        };
    }

    public async Task<IntakeOutcome?> QueueAsync(ModerationIntake intake, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(intake);

        if (!ModerationKinds.All.Contains(intake.Kind, StringComparer.Ordinal)
            || intake.SubjectId == Guid.Empty

            // A recipe's version starts at 0, so 0 is a version like any other; a negative one is not.
            || intake.SubjectVersion < 0
            || string.IsNullOrWhiteSpace(intake.SubjectService)
            || string.IsNullOrWhiteSpace(intake.Title))
        {
            return null;
        }

        return await moderation.QueueAsync(
            intake with { Title = Truncated(intake.Title, ModerationLengths.Title) },
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<ModerationQueueItemV1?> FindForServiceAsync(Guid itemId, CancellationToken cancellationToken) =>
        await moderation.FindAsync(itemId, cancellationToken).ConfigureAwait(false) is { } item
            ? new ModerationQueueItemV1(
                item.Id, item.Kind, item.SubjectService, item.SubjectId, item.SubjectVersion, item.Title, item.State)
            : null;

    public async Task<bool> ScoreAsync(ModerationScoredIntake scored, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(scored);

        // The AI service holds its own answer to its own schema, and this is the second check — because a message is
        // trusted only because a producer's outbox wrote it, and is still checked (.claude/rules/messaging.md,
        // "Consuming"). A figure or a flag outside what the platform publishes is a producer defect; the score is
        // dropped rather than stored, because a queue ordered by a number nobody can explain is worse than one with
        // no score at all.
        if (scored.ItemId == Guid.Empty
            || scored.TaskId == Guid.Empty
            || !InRange(scored.Spam)
            || !InRange(scored.Toxicity)
            || scored.Flags.Count > AiContracts.ModerationScoreFlags.MaxPerScore
            || scored.Flags.Any(flag => !AiContracts.ModerationScoreFlags.All.Contains(flag, StringComparer.Ordinal))
            || scored.Note is { Length: > ModerationLengths.ScoreNote }
            || string.IsNullOrWhiteSpace(scored.ModelName))
        {
            return false;
        }

        var written = await moderation.ScoreAsync(
            new ModerationScoreUpdate(
                scored.ItemId,
                scored.TaskId,
                scored.Spam,
                scored.Toxicity,
                scored.Flags,
                string.IsNullOrWhiteSpace(scored.Note) ? null : scored.Note.Trim(),
                Truncated(scored.ModelName, ModerationLengths.ModelName),
                Truncated(scored.PromptTemplateId, ModerationLengths.ModelName),
                Truncated(scored.PromptTemplateVersion, ModerationLengths.Code),
                scored.ScoredAt),
            cancellationToken).ConfigureAwait(false);

        return written is ScoreWrite.Written;
    }

    public async Task<bool> ScoreUnavailableAsync(Guid taskId, string reason, CancellationToken cancellationToken)
    {
        if (taskId == Guid.Empty || string.IsNullOrWhiteSpace(reason))
        {
            return false;
        }

        var written = await moderation
            .ScoreUnavailableAsync(taskId, Truncated(reason, ModerationLengths.Code), cancellationToken)
            .ConfigureAwait(false);

        return written is ScoreWrite.Written;
    }

    public Task<int> EraseAccountAsync(Guid accountId, CancellationToken cancellationToken) =>
        moderation.EraseAccountAsync(accountId, cancellationToken);

    private static bool InRange(int score) =>
        score >= 0 && score <= AiContracts.ModerationScoreFlags.MaxScore;

    private static string Truncated(string value, int max) =>
        value.Length <= max ? value : value[..max];

    private static OperationError NotFound() => OperationError.Of(
        CommunityErrorCodes.ItemNotFound, "There is no such item in the moderation queue.");

    private static OperationError Stale() => OperationError.Of(
        CommunityErrorCodes.Stale,
        "The item has changed since it was read. Read it again before deciding.");
}

/// <summary>
/// What a decision means for the record (RP.3.2): which of them demands the moderator's words, and which action the
/// admin audit log records it under. Here rather than at a call site, so the three decisions and the three audited
/// actions cannot drift apart.
/// </summary>
internal static class ModerationRules
{
    /// <summary>Whether <paramref name="decision"/> is refused without a reason (PC-258).</summary>
    public static bool RequiresReason(string decision) =>
        decision is ModerationDecisions.Rejected or ModerationDecisions.ChangesRequested;

    /// <summary>The declared audit action <paramref name="decision"/> is recorded under.</summary>
    public static string AuditAction(string decision) => decision switch
    {
        ModerationDecisions.Approved => AdminAuditActions.ModerationApproved,
        ModerationDecisions.Rejected => AdminAuditActions.ModerationRejected,
        ModerationDecisions.ChangesRequested => AdminAuditActions.ModerationChangesRequested,
        _ => throw new ArgumentOutOfRangeException(nameof(decision), decision, "That is not a decision."),
    };
}
