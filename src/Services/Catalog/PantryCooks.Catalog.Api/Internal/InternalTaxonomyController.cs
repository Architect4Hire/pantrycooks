using Microsoft.AspNetCore.Mvc;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Catalog.Domain.Facade;

namespace PantryCooks.Catalog.Api.Internal;

/// <summary>
/// Catalog's internal taxonomy read (<c>/internal/v1/catalog/taxonomy-terms</c>): every term in every state, for a
/// service filling its projection of them when it starts (RP.1.6, PC-60). The route takes only service tokens
/// (BuildingBlocks), the gateway never routes it from a browser, and only a caller the AppHost declares an edge for
/// is ever minted a token for Catalog's audience.
/// </summary>
/// <remarks>
/// Every term is platform reference data, so there is nothing a calling service may not see and nothing to filter
/// by caller.
/// </remarks>
[ApiController]
public sealed class InternalTaxonomyController(ITaxonomyFacade taxonomy) : ControllerBase
{
    [HttpGet(CatalogInternalRoutes.TaxonomyTerms)]
    [ProducesResponseType<TaxonomyTermsV1>(StatusCodes.Status200OK)]
    public async Task<TaxonomyTermsV1> Terms(CancellationToken cancellationToken) =>
        await taxonomy.AllForServicesAsync(cancellationToken);
}
