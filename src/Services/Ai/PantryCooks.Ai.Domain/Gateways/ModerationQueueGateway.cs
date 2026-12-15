using PantryCooks.Community.Contracts;

namespace PantryCooks.Ai.Domain.Gateways;

/// <summary>
/// Community, as the AI service reads it: one queued item, before a model is asked to score it (AI-07, RP.3.4).
/// Another PantryCooks service is an external system, so this is a Gateway and nothing else calls Community
/// (<c>.claude/rules/backend.md</c>, "Repository and Gateway").
/// </summary>
/// <remarks>
/// <b>One hop, and the only one this run makes.</b> It is made by a worker rather than inside anybody's request, and
/// nothing downstream of it calls a second service (<c>.claude/rules/services.md</c>, "Communication").
/// </remarks>
internal interface IModerationQueueGateway
{
    /// <summary>What Community holds about one item, or null when it holds none with that id.</summary>
    /// <exception cref="HttpRequestException">Community could not be reached, or refused.</exception>
    Task<ModerationQueueItemV1?> FindAsync(Guid itemId, CancellationToken cancellationToken);
}

/// <summary>
/// Over Community's typed internal client, which carries the service token, the service discovery and the ceiling on
/// the whole call (<c>AddInternalServiceClient</c>). Community's types stop here.
/// </summary>
internal sealed class ModerationQueueGateway(CommunityInternalClient community) : IModerationQueueGateway
{
    public Task<ModerationQueueItemV1?> FindAsync(Guid itemId, CancellationToken cancellationToken) =>
        community.GetQueueItemAsync(itemId, cancellationToken);
}

/// <summary>
/// A host with no route to Community: the Api, which runs no task, and any deployment assembled without the client.
/// </summary>
/// <remarks>
/// <para>
/// It reports the queue as unreachable rather than the host failing to start — the same shape as a model client that
/// reports "not configured" (<c>.claude/rules/aspire.md</c>).
/// </para>
/// <para>
/// Unreachable, and deliberately not "no such item". A host with no route to Community does not know whether the item
/// is there; answering that it is gone would tell the asking service the submission had vanished, which is a
/// different and more alarming thing than a missing client.
/// </para>
/// </remarks>
internal sealed class UnreachableModerationQueueGateway : IModerationQueueGateway
{
    public Task<ModerationQueueItemV1?> FindAsync(Guid itemId, CancellationToken cancellationToken) =>
        throw new HttpRequestException(
            "This host has no route to Community, so a queued item cannot be read.");
}
