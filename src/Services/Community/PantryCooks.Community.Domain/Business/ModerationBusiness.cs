using PantryCooks.BuildingBlocks.Audit;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Community.Contracts;
using PantryCooks.Community.Domain.Data;
using PantryCooks.Community.Domain.Managers.Moderation;

namespace PantryCooks.Community.Domain.Business;

/// <summary>
/// The moderation queue's rules (RP.3.2, AD-02): what a moderator may ask the queue for, what a decision must say,
/// and which of them the audit log records. Nothing here is a model's: AI scoring orders and flags the queue, and a
/// person decides (<c>.claude/rules/community.md</c>, "Moderation").
/// </summary>
internal interface IModerationBusiness
{
    Task<OperationResult<ModerationQueueServiceModel>> ListAsync(
        string? state, string? kind, string? cursor, int? limit, CancellationToken cancellationToken);

    Task<OperationResult<ModerationItemDetailServiceModel>> GetAsync(Guid id, CancellationToken cancellationToken);

    Task<OperationResult<ModerationItemDetailServiceModel>> DecideAsync(
        Guid id, DecideModerationItemViewModel input, CancellationToken cancellationToken);

    /// <summary>
    /// Puts one thing in the queue, as its own service's event describes it. Answers what intake did; a message that
    /// cannot be queued at all answers null, which the consumer dead-letters.
    /// </summary>
    Task<IntakeOutcome?> QueueAsync(ModerationIntake intake, CancellationToken cancellationToken);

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

    public async Task<OperationResult<ModerationQueueServiceModel>> ListAsync(
        string? state, string? kind, string? cursor, int? limit, CancellationToken cancellationToken)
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

        (DateTimeOffset QueuedAt, Guid Id)? after = null;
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
        }

        var take = limit ?? DefaultPageSize;

        // One more than the page, so the next cursor is written only when there really is a next page.
        var (rows, waiting) = await moderation
            .ListAsync(new ModerationQuery(wanted, wantedKind, after, take + 1), cancellationToken)
            .ConfigureAwait(false);

        var page = rows.Count > take ? rows.Take(take).ToList() : [.. rows];
        var next = rows.Count > take ? ModerationQueueCursor.Write(page[^1].QueuedAt, page[^1].Id) : null;

        return new ModerationQueueServiceModel(
            [.. page.Select(ModerationMapping.ToModel)], next, waiting);
    }

    public async Task<OperationResult<ModerationItemDetailServiceModel>> GetAsync(
        Guid id, CancellationToken cancellationToken) =>
        await moderation.FindAsync(id, cancellationToken).ConfigureAwait(false) is { } item
            ? ModerationMapping.ToDetail(item)
            : NotFound();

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

        var written = await moderation
            .DecideAsync(id, version, decision, reason, moderator, recorded, cancellationToken)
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

    public Task<int> EraseAccountAsync(Guid accountId, CancellationToken cancellationToken) =>
        moderation.EraseAccountAsync(accountId, cancellationToken);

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
