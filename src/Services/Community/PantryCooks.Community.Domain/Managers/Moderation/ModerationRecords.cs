using System.Globalization;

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
/// <param name="After">The row the page starts after, or null at the start.</param>
/// <param name="Take">How many rows to read.</param>
internal sealed record ModerationQuery(
    string? State, string? Kind, (DateTimeOffset QueuedAt, Guid Id)? After, int Take);

/// <summary>
/// The queue's cursor: the last row's instant and id, opaque to the caller. Ticks rather than a formatted time, so it
/// reads back to exactly the instant it was written from, as the admin audit log's cursor does.
/// </summary>
internal static class ModerationQueueCursor
{
    public static string Write(DateTimeOffset queuedAt, Guid id) =>
        string.Create(CultureInfo.InvariantCulture, $"{queuedAt.UtcTicks}.{id:N}");

    public static (DateTimeOffset QueuedAt, Guid Id)? Read(string cursor)
    {
        var parts = cursor.Split('.');

        return parts.Length == 2
            && long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks)
            && ticks >= DateTimeOffset.MinValue.UtcTicks && ticks <= DateTimeOffset.MaxValue.UtcTicks
            && Guid.TryParseExact(parts[1], "N", out var id)
                ? (new DateTimeOffset(ticks, TimeSpan.Zero), id)
                : null;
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
        item.Version);

    public static ModerationItemDetailServiceModel ToDetail(ModerationItem item) => new(
        ToModel(item),
        [.. item.Decisions
            .OrderBy(decision => decision.DecidedAt)
            .ThenBy(decision => decision.Id)
            .Select(decision => new ModerationDecisionServiceModel(
                decision.Decision, decision.Reason, decision.DecidedByAccountId, decision.DecidedAt))]);
}
