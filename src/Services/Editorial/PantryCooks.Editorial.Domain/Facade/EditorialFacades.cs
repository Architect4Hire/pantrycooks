using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Editorial.Domain.Business;
using PantryCooks.Editorial.Domain.Managers.Workflow;

namespace PantryCooks.Editorial.Domain.Facade;

/// <summary>
/// The editorial desk (<c>/api/v1/admin/cms</c>, AD-01, RP.4.1): the pieces the desk is working on, and the moves
/// through the workflow.
/// </summary>
/// <remarks>
/// <para>
/// Open to the four editorial roles and to nobody else, which the route's own policy decides
/// (<see cref="EditorialRoles.DeskPolicy"/>). <b>Who the caller is comes from the session</b> and their roles from the
/// gateway-signed token; neither is ever a request field (<c>.claude/rules/tenancy.md</c>, "Resolution"), which is
/// what makes "a writer cannot approve their own piece" a property of the route rather than a rule to remember.
/// </para>
/// <para>
/// Every answer carries what this caller may do next and whether they may change the piece, worked out by the server,
/// so no page reasons about states.
/// </para>
/// </remarks>
public interface IEditorialDeskFacade
{
    /// <summary>
    /// One page of the desk, newest change first. <c>state</c> and <c>kind</c> narrow it; a cursor carries where the
    /// page before ended.
    /// </summary>
    Task<OperationResult<EditorialDeskServiceModel>> ListAsync(
        string? state, string? kind, string? cursor, int? limit, CancellationToken cancellationToken);

    /// <summary>One piece, and the editor's words from the last time it was sent back.</summary>
    Task<OperationResult<EditorialItemDetailServiceModel>> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Creates a draft. Its writer is the session's account and its kind never changes.</summary>
    Task<OperationResult<EditorialItemDetailServiceModel>> CreateAsync(
        CreateEditorialItemViewModel input, CancellationToken cancellationToken);

    /// <summary>Saves a draft's own fields, from the version the caller read.</summary>
    Task<OperationResult<EditorialItemDetailServiceModel>> SaveAsync(
        Guid id, SaveEditorialItemViewModel input, CancellationToken cancellationToken);

    /// <summary>Takes one move through the workflow, from the version the caller read.</summary>
    Task<OperationResult<EditorialItemDetailServiceModel>> TransitionAsync(
        Guid id, TakeEditorialTransitionViewModel input, CancellationToken cancellationToken);
}

/// <summary>
/// Scheduled publishing (AD-01, RP.4.1), which the <b>Worker</b> runs and no request ever does: a schedule is a clock
/// and publishing is a write, and neither belongs on a request thread (the prompt's restriction).
/// </summary>
public interface IEditorialScheduleFacade
{
    /// <summary>
    /// Publishes every scheduled piece whose instant has come, at most one batch of them, each with its own audit
    /// row recorded as the service.
    /// </summary>
    Task<ScheduledPublishPass> PublishDueAsync(int batch, CancellationToken cancellationToken);
}

/// <summary>Editorial's part of an account's deletion (PC-53).</summary>
public interface IEditorialErasureFacade
{
    /// <summary>
    /// Clears the account from every piece it wrote and from Editorial's own transport rows, and publishes
    /// <c>Editorial.AccountDataErased.v1</c> in the same transaction.
    /// </summary>
    /// <returns>How many rows lost the account.</returns>
    Task<int> EraseAccountAsync(string accountId, CancellationToken cancellationToken);
}

internal sealed class EditorialDeskFacade(IEditorialItemBusiness items, ICurrentCaller caller) : IEditorialDeskFacade
{
    public async Task<OperationResult<EditorialDeskServiceModel>> ListAsync(
        string? state, string? kind, string? cursor, int? limit, CancellationToken cancellationToken) =>
        Actor() is { } actor
            ? await items.ListAsync(actor, state, kind, cursor, limit, cancellationToken).ConfigureAwait(false)
            : NoSession();

    public async Task<OperationResult<EditorialItemDetailServiceModel>> GetAsync(
        Guid id, CancellationToken cancellationToken) =>
        Actor() is { } actor
            ? await items.GetAsync(actor, id, cancellationToken).ConfigureAwait(false)
            : NoSession();

    public async Task<OperationResult<EditorialItemDetailServiceModel>> CreateAsync(
        CreateEditorialItemViewModel input, CancellationToken cancellationToken) =>
        Actor() is { } actor
            ? await items.CreateAsync(actor, input, cancellationToken).ConfigureAwait(false)
            : NoSession();

    public async Task<OperationResult<EditorialItemDetailServiceModel>> SaveAsync(
        Guid id, SaveEditorialItemViewModel input, CancellationToken cancellationToken) =>
        Actor() is { } actor
            ? await items.SaveAsync(actor, id, input, cancellationToken).ConfigureAwait(false)
            : NoSession();

    public async Task<OperationResult<EditorialItemDetailServiceModel>> TransitionAsync(
        Guid id, TakeEditorialTransitionViewModel input, CancellationToken cancellationToken) =>
        Actor() is { } actor
            ? await items.TransitionAsync(actor, id, input, cancellationToken).ConfigureAwait(false)
            : NoSession();

    /// <summary>
    /// Who is asking, from the session and the token's roles, or null for an anonymous caller or a service token.
    /// </summary>
    private EditorialActor? Actor() =>
        caller.IsUser && Guid.TryParse(caller.AccountId, out var accountId)
            ? new EditorialActor(accountId, caller.PlatformRoles)
            : null;

    /// <summary>
    /// No session, or a service token — which the route's own policy has already refused, so this is the belt the
    /// facade wears anyway.
    /// </summary>
    private static OperationError NoSession() => OperationError.Of(
        EditorialErrorCodes.NotTheirs, "The editorial desk is for the desk's own roles.");
}

internal sealed class EditorialScheduleFacade(IEditorialItemBusiness items) : IEditorialScheduleFacade
{
    public Task<ScheduledPublishPass> PublishDueAsync(int batch, CancellationToken cancellationToken) =>
        items.PublishDueAsync(batch, cancellationToken);
}

internal sealed class EditorialErasureFacade(IEditorialItemBusiness items) : IEditorialErasureFacade
{
    public Task<int> EraseAccountAsync(string accountId, CancellationToken cancellationToken) =>
        Guid.TryParse(accountId, out var account)
            ? items.EraseAccountAsync(account, cancellationToken)
            : Task.FromResult(0);
}
