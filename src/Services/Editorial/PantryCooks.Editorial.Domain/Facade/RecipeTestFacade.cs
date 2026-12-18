using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Editorial.Domain.Business;
using PantryCooks.Editorial.Domain.Managers.TestKitchen;
using PantryCooks.Editorial.Domain.Managers.Workflow;

namespace PantryCooks.Editorial.Domain.Facade;

/// <summary>
/// The test kitchen's verdicts (<c>/api/v1/admin/cms/recipe-tests</c>, ED-01, RP.4.2): which recipes PantryCooks'
/// own kitchen has cooked, when, and what it found.
/// </summary>
/// <remarks>
/// <para>
/// Readable to the four editorial roles, as the rest of the desk is, and <b>writable by the test kitchen alone</b> —
/// the work RP.4.1 left the fourth role without. Who the caller is comes from the session and their roles from the
/// gateway-signed token; neither is ever a request field (<c>.claude/rules/tenancy.md</c>, "Resolution").
/// </para>
/// <para>
/// Every answer carries <c>editable</c>, worked out by the server, so no page reasons about roles.
/// </para>
/// </remarks>
public interface IRecipeTestFacade
{
    /// <summary>One page of the kitchen's verdicts, newest change first. <c>state</c> narrows it.</summary>
    Task<OperationResult<RecipeTestDeskServiceModel>> ListAsync(
        string? state, string? cursor, int? limit, CancellationToken cancellationToken);

    /// <summary>One recipe's verdict.</summary>
    Task<OperationResult<RecipeTestServiceModel>> GetAsync(Guid recipeId, CancellationToken cancellationToken);

    /// <summary>
    /// Which recipe the slug on a page names, and the verdict the kitchen has already recorded about it: how a
    /// tester finds the recipe they have just cooked.
    /// </summary>
    Task<OperationResult<RecipeTestSubjectServiceModel>> FindRecipeAsync(
        string slug, CancellationToken cancellationToken);

    /// <summary>Records the kitchen's verdict, from the version the caller read (0 for a recipe with none).</summary>
    Task<OperationResult<RecipeTestServiceModel>> RecordAsync(
        Guid recipeId, RecordRecipeTestViewModel input, CancellationToken cancellationToken);

    /// <summary>Withdraws it, from the version the caller read.</summary>
    Task<OperationResult<RecipeTestServiceModel>> WithdrawAsync(
        Guid recipeId, int version, CancellationToken cancellationToken);
}

internal sealed class RecipeTestFacade(IRecipeTestBusiness tests, ICurrentCaller caller) : IRecipeTestFacade
{
    public async Task<OperationResult<RecipeTestDeskServiceModel>> ListAsync(
        string? state, string? cursor, int? limit, CancellationToken cancellationToken) =>
        Actor() is { } actor
            ? await tests.ListAsync(actor, state, cursor, limit, cancellationToken).ConfigureAwait(false)
            : NoSession();

    public async Task<OperationResult<RecipeTestServiceModel>> GetAsync(
        Guid recipeId, CancellationToken cancellationToken) =>
        Actor() is { } actor
            ? await tests.GetAsync(actor, recipeId, cancellationToken).ConfigureAwait(false)
            : NoSession();

    public async Task<OperationResult<RecipeTestSubjectServiceModel>> FindRecipeAsync(
        string slug, CancellationToken cancellationToken) =>
        Actor() is { } actor
            ? await tests.FindRecipeAsync(actor, slug, cancellationToken).ConfigureAwait(false)
            : NoSession();

    public async Task<OperationResult<RecipeTestServiceModel>> RecordAsync(
        Guid recipeId, RecordRecipeTestViewModel input, CancellationToken cancellationToken) =>
        Actor() is { } actor
            ? await tests.RecordAsync(actor, recipeId, input, cancellationToken).ConfigureAwait(false)
            : NoSession();

    public async Task<OperationResult<RecipeTestServiceModel>> WithdrawAsync(
        Guid recipeId, int version, CancellationToken cancellationToken) =>
        Actor() is { } actor
            ? await tests.WithdrawAsync(actor, recipeId, version, cancellationToken).ConfigureAwait(false)
            : NoSession();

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
