using System.Net;
using System.Net.Http.Json;

namespace PantryCooks.Community.Contracts;

/// <summary>
/// One queued item, as a service that was asked to read it sees it (AI-07, RP.3.4).
/// </summary>
/// <remarks>
/// <para>
/// <b>Exactly what Community holds and no more.</b> The queue carries what a row shows and no part of the thing
/// itself (PC-259), so this is the same: the kind, the title as its author wrote it, which service owns the thing
/// and which version was submitted. Community makes no call of its own to read another service's content and does
/// not pass off anything it has not got.
/// </para>
/// <para>
/// <b>No author.</b> Who wrote it is the one thing in the <c>community</c> schema that is about a person, and the
/// AI service does not need it to score the words: the run is paid for by a platform allowance rather than the
/// author's, and an id sent to a service that has no use for it is an id in one more place
/// (<c>.claude/rules/tenancy.md</c>).
/// </para>
/// </remarks>
/// <param name="Id">Community's id for the item, which is what the task named.</param>
/// <param name="Kind">One of <see cref="ModerationKinds"/>.</param>
/// <param name="SubjectService">The service that owns the thing judged, as that service names itself.</param>
/// <param name="SubjectId">That service's id for it.</param>
/// <param name="SubjectVersion">The version submitted.</param>
/// <param name="Title">Its title as the author wrote it. Untrusted text, wherever it is read.</param>
/// <param name="State">Where the item is: <c>pending</c> while it waits, or a decided state.</param>
public sealed record ModerationQueueItemV1(
    Guid Id,
    string Kind,
    string SubjectService,
    Guid SubjectId,
    int SubjectVersion,
    string Title,
    string State);

/// <summary>Community's internal routes (<c>/internal/v1/...</c>): service tokens only, never routed from a browser.</summary>
public static class CommunityInternalRoutes
{
    /// <summary>
    /// One queued item by Community's own id (AI-07, RP.3.4): what the AI service reads before it scores it. One
    /// synchronous read, made by a worker rather than inside anybody's request, and the only hop that run makes.
    /// </summary>
    public const string QueueItem = "internal/v1/moderation/items";

    /// <summary>That route for one item.</summary>
    public static string QueueItemFor(Guid itemId) =>
        $"{QueueItem}/{itemId:D}";
}

/// <summary>
/// The typed client for Community's internal API. Registered by the caller's host with
/// <c>AddInternalServiceClient&lt;CommunityInternalClient&gt;</c> — service discovery, a service token for
/// Community's audience and the ceiling on the whole call — and used only from a Gateway class
/// (<c>.claude/rules/backend.md</c>, "Repository and Gateway").
/// </summary>
public sealed class CommunityInternalClient(HttpClient http)
{
    /// <summary>The Aspire resource the client is pointed at.</summary>
    public const string Resource = CommunityService.Name + "-api";

    /// <summary>
    /// One queued item, or null when Community holds none with that id — which an erasure, a purge or a task that
    /// outlived its item all look like, and none of which is an error worth retrying.
    /// </summary>
    /// <exception cref="HttpRequestException">Community could not be reached, or refused.</exception>
    public async Task<ModerationQueueItemV1?> GetQueueItemAsync(Guid itemId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(http);

        using var answer = await http
            .GetAsync(new Uri(CommunityInternalRoutes.QueueItemFor(itemId), UriKind.Relative), cancellationToken)
            .ConfigureAwait(false);

        if (answer.StatusCode is HttpStatusCode.NotFound)
        {
            return null;
        }

        answer.EnsureSuccessStatusCode();

        return await answer.Content
            .ReadFromJsonAsync<ModerationQueueItemV1>(cancellationToken)
            .ConfigureAwait(false);
    }
}
