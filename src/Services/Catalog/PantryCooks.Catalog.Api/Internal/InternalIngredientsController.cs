using Microsoft.AspNetCore.Mvc;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Catalog.Domain.Facade;

namespace PantryCooks.Catalog.Api.Internal;

/// <summary>
/// Catalog's internal ingredient read (<c>/internal/v1/catalog/ingredients</c>): every canonical ingredient in every
/// state, a page at a time in key order, for a service filling its projection of them when it starts (RP.1.8,
/// PC-141; the backfill PC-60 designed). Service tokens only (BuildingBlocks), never routed from a browser, and only a
/// caller the AppHost declares an edge for is ever minted a token for Catalog's audience.
/// </summary>
/// <remarks>
/// Every ingredient is platform reference data, so there is nothing a calling service may not see and nothing to
/// filter by caller. Paged, unlike the taxonomy's read, because the catalogue is expected to grow to thousands.
/// </remarks>
[ApiController]
public sealed class InternalIngredientsController(ICatalogFacade catalog) : ControllerBase
{
    /// <summary>The page after <paramref name="after"/>, or the first page; <c>nextAfter</c> is null on the last.</summary>
    [HttpGet(CatalogInternalRoutes.Ingredients)]
    [ProducesResponseType<IngredientsPageV1>(StatusCodes.Status200OK)]
    public async Task<IngredientsPageV1> Ingredients([FromQuery] string? after, CancellationToken cancellationToken) =>
        await catalog.IngredientsForServicesAsync(after, cancellationToken);
}
