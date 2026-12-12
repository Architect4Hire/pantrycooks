using Microsoft.AspNetCore.Mvc;
using PantryCooks.Recipes.Contracts;
using PantryCooks.Recipes.Domain.Facade;

namespace PantryCooks.Recipes.Api.Internal;

/// <summary>
/// Recipes' internal read of every published recipe (<c>/internal/v1/recipes/published</c>), a page at a time in id
/// order, for a service filling an empty copy of them (RP.1.13, PC-179): Search's index first. Service tokens only
/// (BuildingBlocks), never routed from a browser, and only a caller the AppHost declares an edge for is ever minted a
/// token for Recipes' audience.
/// </summary>
/// <remarks>
/// Every recipe in it is published and from a public source, which is everything any visitor may read; drafts,
/// imported and AI-adapted recipes are never in it (RC-10, PC-136).
/// </remarks>
[ApiController]
public sealed class InternalPublishedRecipesController(IRecipePublicationFacade publications) : ControllerBase
{
    /// <summary>The page after <paramref name="after"/>, or the first page; <c>nextAfter</c> is null on the last.</summary>
    [HttpGet(RecipesInternalRoutes.PublishedRecipes)]
    [ProducesResponseType<PublishedRecipesPageV1>(StatusCodes.Status200OK)]
    public async Task<PublishedRecipesPageV1> Published([FromQuery] Guid? after, CancellationToken cancellationToken) =>
        await publications.PublishedForServicesAsync(after, cancellationToken);
}
