using PantryCooks.BuildingBlocks.Analytics;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Recipes.Domain.Business;
using PantryCooks.Recipes.Domain.Managers.Recipes;
using PantryCooks.Recipes.Domain.Managers.Views;

namespace PantryCooks.Recipes.Domain.Facade;

/// <summary>
/// A member's own recipes (<c>/api/v1/me/submissions</c>, CM-01, RP.3.5): the guided form's reads and writes, and
/// sending one for moderation.
/// </summary>
/// <remarks>
/// <para>
/// Every operation acts for the account the gateway's user token names, read from the session and never from a
/// body, a query string or a header (<c>.claude/rules/tenancy.md</c>, "Resolution"). A service token is refused:
/// only a person writes their own recipe, and no service writes one for them.
/// </para>
/// <para>
/// Nothing here makes anything public. A submission reaches <c>published</c> on Community's
/// <c>ModerationDecided</c> and nowhere else (RP.3.2), so there is no operation on this facade that could.
/// </para>
/// </remarks>
public interface IRecipeSubmissionFacade
{
    /// <summary>The account's own submissions, newest change first, with what it has left to send.</summary>
    Task<OperationResult<SubmissionPageServiceModel>> ListAsync(
        string? cursor, int? limit, CancellationToken cancellationToken);

    /// <summary>One of them, in any state.</summary>
    Task<OperationResult<SubmissionServiceModel>> GetAsync(Guid recipeId, CancellationToken cancellationToken);

    /// <summary>A new draft, written by this account and sourced <c>community</c>.</summary>
    Task<OperationResult<SubmissionServiceModel>> CreateAsync(
        CreateSubmissionViewModel input, CancellationToken cancellationToken);

    /// <summary>The draft as its author saves it, from the version they read.</summary>
    Task<OperationResult<SubmissionServiceModel>> SaveAsync(
        Guid recipeId, SaveSubmissionViewModel input, CancellationToken cancellationToken);

    /// <summary>Sends the draft for moderation, from the version its author read.</summary>
    Task<OperationResult<SubmissionServiceModel>> SubmitAsync(
        Guid recipeId, SubmitRecipeViewModel input, CancellationToken cancellationToken);

    /// <summary>What the parser makes of lines as their author types them. Writes nothing.</summary>
    Task<OperationResult<IngredientLinePreviewPageServiceModel>> PreviewLinesAsync(
        PreviewIngredientLinesViewModel input, CancellationToken cancellationToken);
}

internal sealed class RecipeSubmissionFacade(
    IRecipeSubmissionBusiness submissions, ICurrentCaller caller, IAnalyticsLog analytics) : IRecipeSubmissionFacade
{
    public async Task<OperationResult<SubmissionPageServiceModel>> ListAsync(
        string? cursor, int? limit, CancellationToken cancellationToken) =>
        CallerAccount() is { } accountId
            ? await submissions.ListAsync(accountId, cursor, limit, cancellationToken).ConfigureAwait(false)
            : NoAccount<SubmissionPageServiceModel>();

    public async Task<OperationResult<SubmissionServiceModel>> GetAsync(
        Guid recipeId, CancellationToken cancellationToken) =>
        CallerAccount() is { } accountId
            ? await submissions.GetAsync(accountId, recipeId, cancellationToken).ConfigureAwait(false)
            : NoAccount<SubmissionServiceModel>();

    public async Task<OperationResult<SubmissionServiceModel>> CreateAsync(
        CreateSubmissionViewModel input, CancellationToken cancellationToken) =>
        CallerAccount() is { } accountId
            ? await submissions.CreateAsync(accountId, input, cancellationToken).ConfigureAwait(false)
            : NoAccount<SubmissionServiceModel>();

    public async Task<OperationResult<SubmissionServiceModel>> SaveAsync(
        Guid recipeId, SaveSubmissionViewModel input, CancellationToken cancellationToken) =>
        CallerAccount() is { } accountId
            ? await submissions.SaveAsync(accountId, recipeId, input, cancellationToken).ConfigureAwait(false)
            : NoAccount<SubmissionServiceModel>();

    public async Task<OperationResult<SubmissionServiceModel>> SubmitAsync(
        Guid recipeId, SubmitRecipeViewModel input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);

        if (CallerAccount() is not { } accountId)
        {
            return NoAccount<SubmissionServiceModel>();
        }

        var result = await submissions.SubmitAsync(accountId, recipeId, input.Version, cancellationToken)
            .ConfigureAwait(false);

        // One recipe sent for review, and only when it was: a refused request did nothing worth measuring
        // (`.claude/rules/analytics.md`). Which recipe and where, never its title and never what is in it — there is
        // no text field a funnel row can hold.
        if (result.Succeeded && result.Value.Status == RecipeStatuses.Submitted)
        {
            analytics.Record(AnalyticsEventNames.RecipeSubmitted, fields => fields
                .Id(RecipeSubmissionAnalytics.RecipeIdField, result.Value.Id)
                .Choice(RecipeSubmissionAnalytics.SurfaceField, RecipeSubmissionAnalytics.Surface));
        }

        return result;
    }

    public async Task<OperationResult<IngredientLinePreviewPageServiceModel>> PreviewLinesAsync(
        PreviewIngredientLinesViewModel input, CancellationToken cancellationToken) =>
        CallerAccount() is not null
            ? await submissions.PreviewLinesAsync(input, cancellationToken).ConfigureAwait(false)
            : NoAccount<IngredientLinePreviewPageServiceModel>();

    /// <summary>
    /// Only a person writes their own recipe: a user token, never a service acting for one, and never an id a
    /// request supplied.
    /// </summary>
    private Guid? CallerAccount() =>
        caller.IsUser && Guid.TryParse(caller.AccountId, out var accountId) ? accountId : null;

    private static OperationResult<T> NoAccount<T>() => OperationResult<T>.Failure(NoAccountError());

    /// <summary>
    /// No session, or a service token: answered exactly as a recipe this account did not write, because saying
    /// anything else would be saying something about someone else's recipe.
    /// </summary>
    private static OperationError NoAccountError() => RecipeProblems.NotFound();
}
