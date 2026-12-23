using Microsoft.AspNetCore.Mvc;
using PantryCooks.Catalog.Contracts;
using PantryCooks.Catalog.Domain.Facade;

namespace PantryCooks.Catalog.Api.Internal;

/// <summary>
/// Catalog's internal aisle read (<c>/internal/v1/catalog/aisles</c>, RP.5.4): every aisle, with its name and its place
/// in the catalogue's order, for a service whose shopping lists group by aisle and keep a copy of them. Service tokens
/// only, never routed from a browser; platform reference data, so nothing to filter by caller.
/// </summary>
[ApiController]
public sealed class InternalAislesController(ICatalogFacade catalog) : ControllerBase
{
    /// <summary>Every aisle, in order; "other" is last.</summary>
    [HttpGet(CatalogInternalRoutes.Aisles)]
    [ProducesResponseType<AislesV1>(StatusCodes.Status200OK)]
    public AislesV1 Aisles() => catalog.AislesForServices();
}
