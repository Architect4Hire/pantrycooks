using Microsoft.AspNetCore.Mvc;
using PantryCooks.Recipes.Contracts;
using PantryCooks.Recipes.Domain.Facade;

namespace PantryCooks.Recipes.Api.Internal;

/// <summary>
/// One member's own draft, as the service asked to read it over sees it
/// (<c>/internal/v1/recipes/assist/{recipeId}?account=</c>, AI-04, RP.3.6). Service tokens only (BuildingBlocks),
/// never routed from a browser, and only a caller the AppHost declares an edge for is ever minted a token for
/// Recipes' audience.
/// </summary>
/// <remarks>
/// <para>
/// <b>A draft and nothing else.</b> A recipe with the moderators, a published one, a private copy and one that
/// account did not write all answer 404, the same answer either way, so no caller can tell an inaccessible recipe
/// from a missing one (<c>.claude/rules/tenancy.md</c>, "Resolution").
/// </para>
/// <para>
/// The account is a query parameter and is <b>not trusted</b>: the recipe is resolved inside it, so naming somebody
/// else's account answers nothing. It reached the caller on <c>Ai.RunAiTask</c>, which Recipes' own outbox wrote, and
/// it is revalidated here rather than believed (<c>.claude/rules/messaging.md</c>, "Consuming").
/// </para>
/// </remarks>
[ApiController]
public sealed class InternalRecipeAssistController(IRecipeDraftFacade drafts) : ControllerBase
{
    /// <summary>The draft, with the candidates Recipes' own matcher found for every line it was unsure of.</summary>
    [HttpGet(RecipesInternalRoutes.AssistDraft + "/{recipeId:guid}")]
    [ProducesResponseType<RecipeAssistDraftV1>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Draft(
        Guid recipeId, [FromQuery] Guid account, CancellationToken cancellationToken) =>
        await drafts.DescribeAsync(recipeId, account, cancellationToken) is { } draft
            ? Ok(draft)
            : NotFound();
}
