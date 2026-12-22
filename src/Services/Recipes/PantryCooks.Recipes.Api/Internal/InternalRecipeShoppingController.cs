using Microsoft.AspNetCore.Mvc;
using PantryCooks.Recipes.Contracts;
using PantryCooks.Recipes.Domain.Facade;
using PantryCooks.Recipes.Domain.Managers.Recipes;

namespace PantryCooks.Recipes.Api.Internal;

/// <summary>
/// A published recipe's lines as a shopping list takes them (<c>/internal/v1/recipes/shopping/{id}</c>, SL-01, RP.5.2):
/// at the serving count and in the system the cook's page showed. Household's one hop when a cook adds the recipe to a
/// list. Service tokens only (BuildingBlocks), never routed from a browser, and only a caller the AppHost declares an edge
/// for is ever minted a token for Recipes' audience.
/// </summary>
/// <remarks>
/// Published recipes only, which is what any visitor may read: a draft, a hidden recipe and an account's own private copy
/// all answer 404, as one that does not exist does.
/// </remarks>
[ApiController]
public sealed class InternalRecipeShoppingController(IRecipeShoppingFacade shopping) : ControllerBase
{
    [HttpGet(RecipeShoppingRoutes.Shopping + "/{recipeId:guid}")]
    [ProducesResponseType<RecipeShoppingV1>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ForShopping(
        Guid recipeId, [FromQuery] int? servings, [FromQuery] string? units, CancellationToken cancellationToken)
    {
        var read = await shopping.ForShoppingAsync(recipeId, servings, units, cancellationToken);
        return read.Succeeded ? Ok(read.Value)
            : read.Error.Code == RecipeErrorCodes.RecipeNotFound ? NotFound()
            : BadRequest();
    }
}
