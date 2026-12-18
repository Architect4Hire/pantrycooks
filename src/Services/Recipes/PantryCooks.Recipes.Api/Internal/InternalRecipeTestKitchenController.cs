using Microsoft.AspNetCore.Mvc;
using PantryCooks.Recipes.Contracts;
using PantryCooks.Recipes.Domain.Facade;

namespace PantryCooks.Recipes.Api.Internal;

/// <summary>
/// Which recipe the test kitchen's desk is looking at (<c>/internal/v1/recipes/test-kitchen/…</c>, ED-01, RP.4.2).
/// Service tokens only (BuildingBlocks), never routed from a browser, and only a caller the AppHost declares an edge
/// for is ever minted a token for Recipes' audience.
/// </summary>
/// <remarks>
/// <para>
/// <b>Any state, public sources only.</b> The kitchen cooks a recipe before it is published as well as after, so a
/// draft answers here; an account's own imported or AI-adapted copy does not, exactly as it does not to an editor
/// (PC-136), and a recipe nobody has looks the same — so no caller can tell an inaccessible recipe from a missing
/// one (<c>.claude/rules/tenancy.md</c>, "Resolution").
/// </para>
/// <para>
/// It answers facts and does not judge them: whether a recipe is one the kitchen tests at all is decided from its
/// <c>source</c>, by the desk that is recording the verdict and again by this service when the verdict arrives.
/// </para>
/// </remarks>
[ApiController]
public sealed class InternalRecipeTestKitchenController(IRecipeTestKitchenFacade kitchen) : ControllerBase
{
    /// <summary>The recipe that id names.</summary>
    [HttpGet(RecipesInternalRoutes.TestSubject + "/{recipeId:guid}")]
    [ProducesResponseType<RecipeTestSubjectV1>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ById(Guid recipeId, CancellationToken cancellationToken) =>
        await kitchen.DescribeAsync(recipeId, cancellationToken) is { } subject
            ? Ok(subject)
            : NotFound();

    /// <summary>
    /// The recipe that slug names, current or retired — so a tester who copied an address the recipe has since left
    /// still finds it (PC-98). The answer carries the slug the recipe is read at now.
    /// </summary>
    [HttpGet(RecipesInternalRoutes.TestSubject + "/slugs/{slug}")]
    [ProducesResponseType<RecipeTestSubjectV1>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> BySlug(string slug, CancellationToken cancellationToken) =>
        await kitchen.DescribeBySlugAsync(slug, cancellationToken) is { } subject
            ? Ok(subject)
            : NotFound();
}
