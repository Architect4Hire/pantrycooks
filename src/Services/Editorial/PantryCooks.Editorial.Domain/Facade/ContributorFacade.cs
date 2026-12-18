using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Editorial.Domain.Business;
using PantryCooks.Editorial.Domain.Managers.Contributors;
using PantryCooks.Editorial.Domain.Managers.Workflow;

namespace PantryCooks.Editorial.Domain.Facade;

/// <summary>
/// The desk's contributors (<c>/api/v1/admin/cms/contributors</c>, ED-09, RP.4.3): the pages whose names go under a
/// piece's title.
/// </summary>
/// <remarks>
/// Open to the four editorial roles and to nobody else, which the route's own policy decides. Which of them may
/// <em>do</em> anything to a given page is the workflow's, because it depends on the page — the state it is in and
/// whose it is. A profile goes public the way everything else on this desk does: an editor passes it and a publisher
/// publishes it, and <c>approve</c> is refused to its own writer, so nobody publishes their own bio.
/// </remarks>
public interface IContributorDeskFacade
{
    /// <summary>One page of the desk's contributors, newest change first.</summary>
    Task<OperationResult<ContributorDeskServiceModel>> ListAsync(
        string? state, string? cursor, int? limit, CancellationToken cancellationToken);

    /// <summary>One contributor, whatever state their page is in.</summary>
    Task<OperationResult<ContributorServiceModel>> GetAsync(Guid itemId, CancellationToken cancellationToken);

    /// <summary>Creates a contributor's page as a draft. Its writer is the session's account.</summary>
    Task<OperationResult<ContributorServiceModel>> CreateAsync(
        CreateContributorViewModel input, CancellationToken cancellationToken);

    /// <summary>Saves a contributor's page, from the version the caller read.</summary>
    Task<OperationResult<ContributorServiceModel>> SaveAsync(
        Guid itemId, SaveContributorViewModel input, CancellationToken cancellationToken);
}

/// <summary>
/// A contributor's public page (<c>/api/v1/contributors/{slug}</c>, ED-09, RP.4.3) — Editorial's first anonymous
/// read.
/// </summary>
/// <remarks>
/// It answers only a page the desk has published, and the same 404 for everything else: a draft, one in review, one
/// approved, one archived, and an address nobody has taken. That is the whole of the prompt's restriction on the
/// server's side — a byline links to a profile only when it is public, and when it is not, there is no page for it
/// to link to.
/// </remarks>
public interface IContributorPageFacade
{
    /// <summary>The contributor whose published page is read at that address.</summary>
    Task<OperationResult<ContributorPageServiceModel>> ReadAsync(
        string? slug, CancellationToken cancellationToken);
}

internal sealed class ContributorDeskFacade(IContributorBusiness contributors, ICurrentCaller caller)
    : IContributorDeskFacade
{
    public async Task<OperationResult<ContributorDeskServiceModel>> ListAsync(
        string? state, string? cursor, int? limit, CancellationToken cancellationToken) =>
        Actor() is { } actor
            ? await contributors.ListAsync(actor, state, cursor, limit, cancellationToken).ConfigureAwait(false)
            : NoSession();

    public async Task<OperationResult<ContributorServiceModel>> GetAsync(
        Guid itemId, CancellationToken cancellationToken) =>
        Actor() is { } actor
            ? await contributors.GetAsync(actor, itemId, cancellationToken).ConfigureAwait(false)
            : NoSession();

    public async Task<OperationResult<ContributorServiceModel>> CreateAsync(
        CreateContributorViewModel input, CancellationToken cancellationToken) =>
        Actor() is { } actor
            ? await contributors.CreateAsync(actor, input, cancellationToken).ConfigureAwait(false)
            : NoSession();

    public async Task<OperationResult<ContributorServiceModel>> SaveAsync(
        Guid itemId, SaveContributorViewModel input, CancellationToken cancellationToken) =>
        Actor() is { } actor
            ? await contributors.SaveAsync(actor, itemId, input, cancellationToken).ConfigureAwait(false)
            : NoSession();

    private EditorialActor? Actor() =>
        caller.IsUser && Guid.TryParse(caller.AccountId, out var accountId)
            ? new EditorialActor(accountId, caller.PlatformRoles)
            : null;

    private static OperationError NoSession() => OperationError.Of(
        EditorialErrorCodes.NotTheirs, "The editorial desk is for the desk's own roles.");
}

internal sealed class ContributorPageFacade(IContributorBusiness contributors) : IContributorPageFacade
{
    public Task<OperationResult<ContributorPageServiceModel>> ReadAsync(
        string? slug, CancellationToken cancellationToken) =>
        contributors.PublicAsync(slug, cancellationToken);
}
