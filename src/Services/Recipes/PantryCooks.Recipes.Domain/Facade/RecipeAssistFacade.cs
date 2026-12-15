using PantryCooks.Ai.Contracts;
using PantryCooks.BuildingBlocks.Analytics;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Recipes.Contracts;
using PantryCooks.Recipes.Domain.Business;
using PantryCooks.Recipes.Domain.Managers.Assist;
using PantryCooks.Recipes.Domain.Managers.Recipes;

namespace PantryCooks.Recipes.Domain.Facade;

/// <summary>
/// A member's AI help with their own draft (<c>/api/v1/me/submissions/{id}/ai-help</c>, AI-04, RP.3.6).
/// </summary>
/// <remarks>
/// <para>
/// Every operation acts for the account the gateway's user token names, read from the session and never from a body,
/// a query string or a header (<c>.claude/rules/tenancy.md</c>, "Resolution"). A service token is refused: no service
/// asks for help with a person's recipe on their behalf, and the allowance it would spend is theirs.
/// </para>
/// <para>
/// Nothing here publishes anything and nothing here writes a recipe except an accept, which goes through the same
/// content rules every save does.
/// </para>
/// </remarks>
public interface IRecipeAssistFacade
{
    /// <summary>Every proposal about one of the account's own drafts.</summary>
    Task<OperationResult<RecipeAssistServiceModel>> ReadAsync(Guid recipeId, CancellationToken cancellationToken);

    /// <summary>Asks for the draft to be read over, from the version its author read.</summary>
    Task<OperationResult<RecipeAssistServiceModel>> AskAsync(
        Guid recipeId, AskRecipeAssistViewModel input, CancellationToken cancellationToken);

    /// <summary>Takes one proposal onto the recipe, from the version its author read.</summary>
    Task<OperationResult<RecipeAssistServiceModel>> AcceptAsync(
        Guid recipeId, string kind, AcceptRecipeAssistViewModel input, CancellationToken cancellationToken);

    /// <summary>Puts one proposal aside.</summary>
    Task<OperationResult<RecipeAssistServiceModel>> DismissAsync(
        Guid recipeId, string kind, CancellationToken cancellationToken);
}

/// <summary>
/// One member's own draft as the AI service reads it (<c>/internal/v1/recipes/assist</c>, AI-04, RP.3.6).
/// </summary>
/// <remarks>
/// Service tokens only, never routed from a browser, and only a caller the AppHost declares an edge for is ever
/// minted a token for Recipes' audience. The account is the one the AI service's own task names, written by Recipes'
/// outbox in the first place and revalidated here by resolving the recipe inside it.
/// </remarks>
public interface IRecipeDraftFacade
{
    /// <summary>The draft, or null when there is no draft with that id written by that account.</summary>
    Task<RecipeAssistDraftV1?> DescribeAsync(Guid recipeId, Guid accountId, CancellationToken cancellationToken);
}

/// <summary>
/// What the AI service answered about a draft it was asked to read over (AI-04, RP.3.6), as its events arrive.
/// </summary>
/// <remarks>
/// Each is run inside the consumer host's transaction with the inbox row, so a duplicate delivery never reaches it.
/// An answer Recipes cannot place — the recipe is gone, or has been read again since and is waiting for a newer
/// reading — is completed rather than retried: it is about a reading nobody is waiting on any more.
/// </remarks>
public interface IRecipeAssistAnswerFacade
{
    /// <summary>A model's proposed taxonomy terms.</summary>
    Task TagsProposedAsync(RecipeTagsProposedV1 answer, CancellationToken cancellationToken);

    /// <summary>A model's proposed readings of the lines the parser was unsure of.</summary>
    Task LinesProposedAsync(RecipeLineParsesProposedV1 answer, CancellationToken cancellationToken);

    /// <summary>A model's per-line nutrition estimates.</summary>
    Task NutritionEstimatedAsync(RecipeNutritionEstimatedV1 answer, CancellationToken cancellationToken);

    /// <summary>That the AI service could not do a piece of work this service asked for.</summary>
    Task UnavailableAsync(AiTaskFailedV1 failure, CancellationToken cancellationToken);
}

internal sealed class RecipeAssistFacade(
    IRecipeAssistBusiness assist, ICurrentCaller caller, IAnalyticsLog analytics) : IRecipeAssistFacade
{
    public async Task<OperationResult<RecipeAssistServiceModel>> ReadAsync(
        Guid recipeId, CancellationToken cancellationToken) =>
        CallerAccount() is { } accountId
            ? await assist.ReadAsync(accountId, recipeId, cancellationToken).ConfigureAwait(false)
            : RecipeProblems.NotFound();

    public async Task<OperationResult<RecipeAssistServiceModel>> AskAsync(
        Guid recipeId, AskRecipeAssistViewModel input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);

        if (CallerAccount() is not { } accountId)
        {
            return RecipeProblems.NotFound();
        }

        var result = await assist.AskAsync(accountId, recipeId, input.Version, cancellationToken)
            .ConfigureAwait(false);

        // One recipe read over, and only when it was: a refused request did nothing worth measuring
        // (`.claude/rules/analytics.md`). Which recipe and how many kinds were asked for — never its title, never a
        // word of it, and never what a model answered.
        if (result.Succeeded)
        {
            analytics.Record(AnalyticsEventNames.RecipeAssistRequested, fields => fields
                .Id(RecipeAssistAnalytics.RecipeIdField, result.Value.RecipeId)
                .Count(
                    RecipeAssistAnalytics.KindsField,
                    result.Value.Proposals.Count(proposal => proposal.State == RecipeAssistStates.Requested)));
        }

        return result;
    }

    public async Task<OperationResult<RecipeAssistServiceModel>> AcceptAsync(
        Guid recipeId, string kind, AcceptRecipeAssistViewModel input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);

        if (CallerAccount() is not { } accountId)
        {
            return RecipeProblems.NotFound();
        }

        var result = await assist.AcceptAsync(accountId, recipeId, kind, input.Version, cancellationToken)
            .ConfigureAwait(false);

        if (result.Succeeded)
        {
            analytics.Record(AnalyticsEventNames.RecipeAssistAccepted, fields => fields
                .Id(RecipeAssistAnalytics.RecipeIdField, result.Value.RecipeId)
                .Choice(RecipeAssistAnalytics.KindField, RecipeAssistAnalytics.ChoiceFor(kind)));
        }

        return result;
    }

    public async Task<OperationResult<RecipeAssistServiceModel>> DismissAsync(
        Guid recipeId, string kind, CancellationToken cancellationToken) =>
        CallerAccount() is { } accountId
            ? await assist.DismissAsync(accountId, recipeId, kind, cancellationToken).ConfigureAwait(false)
            : RecipeProblems.NotFound();

    /// <summary>
    /// Only a person asks for help with their own recipe: a user token, never a service acting for one, and never an
    /// id a request supplied.
    /// </summary>
    private Guid? CallerAccount() =>
        caller.IsUser && Guid.TryParse(caller.AccountId, out var accountId) ? accountId : null;
}

internal sealed class RecipeDraftFacade(IRecipeAssistBusiness assist) : IRecipeDraftFacade
{
    public Task<RecipeAssistDraftV1?> DescribeAsync(
        Guid recipeId, Guid accountId, CancellationToken cancellationToken) =>
        assist.DescribeDraftAsync(recipeId, accountId, cancellationToken);
}

internal sealed class RecipeAssistAnswerFacade(IRecipeAssistBusiness assist) : IRecipeAssistAnswerFacade
{
    public Task TagsProposedAsync(RecipeTagsProposedV1 answer, CancellationToken cancellationToken) =>
        assist.ProposeTagsAsync(answer, cancellationToken);

    public Task LinesProposedAsync(RecipeLineParsesProposedV1 answer, CancellationToken cancellationToken) =>
        assist.ProposeLinesAsync(answer, cancellationToken);

    public Task NutritionEstimatedAsync(RecipeNutritionEstimatedV1 answer, CancellationToken cancellationToken) =>
        assist.ProposeNutritionAsync(answer, cancellationToken);

    public Task UnavailableAsync(AiTaskFailedV1 failure, CancellationToken cancellationToken) =>
        assist.UnavailableAsync(failure, cancellationToken);
}
