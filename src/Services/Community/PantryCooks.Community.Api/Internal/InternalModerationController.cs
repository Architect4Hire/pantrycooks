using Microsoft.AspNetCore.Mvc;
using PantryCooks.Community.Contracts;
using PantryCooks.Community.Domain.Facade;

namespace PantryCooks.Community.Api.Internal;

/// <summary>
/// Community's internal read of one queued item (<c>/internal/v1/moderation/items/{id}</c>, AI-07, RP.3.4): what the
/// AI service reads before it scores it. Service tokens only (BuildingBlocks), never routed from a browser, and only
/// a caller the AppHost declares an edge for is ever minted a token for Community's audience.
/// </summary>
/// <remarks>
/// <para>
/// It answers exactly what the queue holds — the kind, the title as its author wrote it, which service owns the thing
/// and which version was submitted — and no part of the thing itself (PC-259). It does not answer who wrote it: the
/// run that reads this is paid for by a platform allowance rather than the author's, and the AI service has no use
/// for an account id (<c>.claude/rules/tenancy.md</c>).
/// </para>
/// <para>
/// Every item, in every state. An item that has been decided is still readable, because an answer to a question asked
/// before a moderator got to it arrives after one, and a 404 then would read as a worker's error rather than as the
/// ordinary race it is.
/// </para>
/// </remarks>
[ApiController]
public sealed class InternalModerationController(IModerationQueueReadFacade queue) : ControllerBase
{
    /// <summary>One queued item, or 404 when Community holds none with that id.</summary>
    [HttpGet(CommunityInternalRoutes.QueueItem + "/{id:guid}")]
    [ProducesResponseType<ModerationQueueItemV1>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Item(Guid id, CancellationToken cancellationToken) =>
        await queue.FindForServiceAsync(id, cancellationToken) is { } item ? Ok(item) : NotFound();
}
