namespace PantryCooks.BuildingBlocks.Persistence.Projections;

/// <summary>
/// The rule every projection applies before it changes a row: only an event newer than what it holds
/// (<c>.claude/rules/messaging.md</c>, "Consuming"). Messages arrive out of order — a retry, a second instance, a
/// redelivery — and the inbox catches only duplicates, not stale ones.
/// </summary>
/// <remarks>
/// A projection row records the source's version (or, where the producer has none, its <c>OccurredAt</c>) and
/// passes it here with the incoming event's. Equal is not newer: the same version again changes nothing.
/// </remarks>
public static class ProjectionGuard
{
    /// <summary>Whether an event at <paramref name="incoming"/> should replace a row held at <paramref name="held"/>.</summary>
    /// <param name="held">The version the row was last written from, or null when there is no row yet.</param>
    /// <param name="incoming">The incoming event's version.</param>
    public static bool IsNewer(long? held, long incoming) => held is null || incoming > held.Value;

    /// <summary>The same rule by the source's <c>OccurredAt</c>.</summary>
    public static bool IsNewer(DateTimeOffset? held, DateTimeOffset incoming) => held is null || incoming > held.Value;
}
