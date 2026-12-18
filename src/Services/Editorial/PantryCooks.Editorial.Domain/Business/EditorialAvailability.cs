using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Editorial.Contracts;
using PantryCooks.Editorial.Domain.Managers.Contributors;
using PantryCooks.Editorial.Domain.Managers.Workflow;

namespace PantryCooks.Editorial.Domain.Business;

/// <summary>
/// What a given caller may do to a given piece, and how a piece is described to them (AD-01, RP.4.1).
/// </summary>
/// <remarks>
/// <para>
/// <b>One answer, read by everything.</b> The transition itself, the <c>available</c> every read carries, the
/// desk's generic routes and a contributor's own routes (ED-09, RP.4.3) all ask these: a desk that offered a move
/// the next request would refuse would be a button that does nothing, and one that hid a move the caller may take
/// would be a workflow nobody could get through.
/// </para>
/// <para>
/// A shared helper rather than a second Business, because it needs no data of its own: it reads the workflow table,
/// the piece in hand and the caller's roles, which is what makes it safe for two Businesses to ask
/// (<c>.claude/rules/backend.md</c>).
/// </para>
/// </remarks>
internal static class EditorialAvailability
{
    /// <summary>
    /// Whether this caller may take <paramref name="move"/> on this piece, or the refusal.
    /// </summary>
    /// <remarks>
    /// <b>One answer, read twice</b>: by the transition itself, and by the <c>available</c> every read carries. A
    /// desk that offered a move the next request would refuse would be a button that does nothing, and one that
    /// hid a move the caller may take would be a workflow nobody could get through.
    /// </remarks>
    public static OperationError? MayTake(EditorialItem item, EditorialActor actor, EditorialTransition move)
    {
        if (!actor.HoldsAny(move.Roles))
        {
            return NotTheirs($"That move is {string.Join(" or ", move.Roles)}'s.");
        }

        // A writer moves their own piece and nobody else's. An editor and a publisher act on the desk's work,
        // whoever wrote it — that is what the separation of the four roles is for.
        if (move.Roles.Contains(EditorialRoles.Writer, StringComparer.Ordinal)
            && !actor.Holds(EditorialRoles.Editor)
            && item.WriterAccountId != actor.AccountId)
        {
            return NotTheirs("That piece is somebody else's to send.");
        }

        // And the other way round: a move that needs another person is refused to the piece's own writer, whatever
        // roles they hold. "A writer cannot approve their own piece" is the separation the four roles exist for, and
        // it would mean nothing if one account holding Writer and Editor could pass its own work.
        return move.RequiresAnotherPerson && item.WriterAccountId == actor.AccountId
            ? NotTheirs("A piece is read by somebody other than the person who wrote it.")
            : null;
    }

    /// <summary>
    /// Whether this caller may change the piece's own fields, or the refusal. A writer's own piece, or any piece if
    /// they are an editor.
    /// </summary>
    public static OperationError? MayWrite(EditorialItem item, EditorialActor actor)
    {
        if (actor.Holds(EditorialRoles.Editor))
        {
            return null;
        }

        if (!actor.Holds(EditorialRoles.Writer))
        {
            return NotTheirs("Changing a piece is a writer's or an editor's.");
        }

        return item.WriterAccountId == actor.AccountId
            ? null
            : NotTheirs("That piece is somebody else's to change.");
    }
    /// <summary>
    /// The names under one piece's title. <b>A name links only where the desk has published that contributor's
    /// page</b> (the prompt's restriction): the server answers whether it is a link, so no page works it out from a
    /// state (<c>.claude/rules/frontend.md</c>).
    /// </summary>
    public static IReadOnlyList<ContributorBylineServiceModel> Named(ILookup<Guid, BylineRow> bylines, Guid itemId) =>
        [.. bylines[itemId]
            .OrderBy(row => row.Position)
            .Select(row => new ContributorBylineServiceModel(
                row.ContributorItemId,
                row.Slug,
                row.Name,
                Linked: string.Equals(row.State, EditorialStates.Published, StringComparison.Ordinal)))];
    /// <summary>
    /// One piece as the desk reads it, with what this caller may do to it next. <b>The server works that out</b>,
    /// from the workflow table and the caller's own roles, so no page reasons about states
    /// (<c>.claude/rules/frontend.md</c>).
    /// </summary>
    public static EditorialItemServiceModel Describe(
        EditorialItem item, EditorialActor actor, IReadOnlyList<ContributorBylineServiceModel> byline) => new(
        item.Id,
        item.Kind,
        item.State,
        item.Title,
        item.Slug,
        item.Summary,
        item.WriterAccountId,
        byline,
        item.CreatedAt,
        item.UpdatedAt,
        item.ScheduledFor,
        item.PublishedAt,
        item.Version,
        [.. EditorialTransitions.From(item.State)
            .Where(move => MayTake(item, actor, move) is null)
            .Select(move => new EditorialMoveServiceModel(move.Verb, move.RequiresNote, move.RequiresInstant))],
        Editable: string.Equals(item.State, EditorialStates.Draft, StringComparison.Ordinal)
            && MayWrite(item, actor) is null);

    /// <summary>
    /// A 403: the desk is open to this caller, this move is not. Never a 404 — every member of the desk may read
    /// every piece, so hiding one from them would hide the thing they are there to read (PC-367).
    /// </summary>
    public static OperationError NotTheirs(string message) => OperationError.Of(
        EditorialErrorCodes.NotTheirs, message);
}
