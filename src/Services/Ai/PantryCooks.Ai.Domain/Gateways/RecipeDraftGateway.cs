using PantryCooks.Recipes.Contracts;

namespace PantryCooks.Ai.Domain.Gateways;

/// <summary>
/// Recipes, as the AI service reads it: one member's own draft, before a model is asked to read it over (AI-04,
/// RP.3.6). Another PantryCooks service is an external system, so this is a Gateway and nothing else calls Recipes
/// (<c>.claude/rules/backend.md</c>, "Repository and Gateway").
/// </summary>
/// <remarks>
/// <b>One hop, shared by three capabilities.</b> Tagging, the parse assist and the nutrition estimate each run as
/// their own task and each make this one read; no run makes a second
/// (<c>.claude/rules/services.md</c>, "Communication").
/// </remarks>
internal interface IRecipeDraftGateway
{
    /// <summary>
    /// The draft Recipes holds with that id for that account, or null when it holds none.
    /// </summary>
    /// <exception cref="HttpRequestException">Recipes could not be reached, or refused.</exception>
    Task<RecipeAssistDraftV1?> FindDraftAsync(Guid recipeId, Guid accountId, CancellationToken cancellationToken);
}

/// <summary>
/// Over Recipes' typed internal client, which carries the service token, the service discovery and the ceiling on
/// the whole call (<c>AddInternalServiceClient</c>). Recipes' types stop here.
/// </summary>
internal sealed class RecipeDraftGateway(RecipesInternalClient recipes) : IRecipeDraftGateway
{
    public Task<RecipeAssistDraftV1?> FindDraftAsync(
        Guid recipeId, Guid accountId, CancellationToken cancellationToken) =>
        recipes.GetAssistDraftAsync(recipeId, accountId, cancellationToken);
}

/// <summary>
/// A host with no route to Recipes: the Api, which runs no task, and any deployment assembled without the client.
/// </summary>
/// <remarks>
/// Unreachable, and deliberately not "no such draft": a host with no route does not know whether the recipe is
/// there, and answering that it is gone would tell Recipes the cook's own draft had vanished — a different and far
/// more alarming thing than a missing client. The same choice <see cref="UnreachableModerationQueueGateway"/> made.
/// </remarks>
internal sealed class UnreachableRecipeDraftGateway : IRecipeDraftGateway
{
    public Task<RecipeAssistDraftV1?> FindDraftAsync(
        Guid recipeId, Guid accountId, CancellationToken cancellationToken) =>
        throw new HttpRequestException("This host has no route to Recipes, so a draft recipe cannot be read.");
}
