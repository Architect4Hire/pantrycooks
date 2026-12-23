using Microsoft.AspNetCore.Mvc;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Household.Api.Tenancy;
using PantryCooks.Household.Domain.Facade;
using PantryCooks.Household.Domain.Managers.Stores;

namespace PantryCooks.Household.Api.Controllers;

/// <summary>
/// A household's stores (<c>/api/v1/households/{householdSlug}/stores</c>, SL-04, RP.5.4): the shops it goes to, each with
/// the order its aisles are walked in, which a shopping list being shopped there is read in. Everybody in the household
/// reads and changes them; nobody else is told they exist.
/// </summary>
/// <remarks>No <c>[OperationLimit]</c>, as every prompt since RP.0.8 has recorded; a household keeps at most 20 stores.</remarks>
[ApiController]
[HouseholdRoute]
[Route(HouseholdRouteAttribute.Prefix + "/stores")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
public sealed class StoresController(IStoreFacade stores) : ControllerBase
{
    /// <summary>Every store, by name, with its aisle order; and Catalog's own order, which a new store starts from.</summary>
    [HttpGet]
    [ProducesResponseType<StoresServiceModel>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(CancellationToken cancellationToken) => Respond(await stores.ListAsync(cancellationToken));

    /// <summary>A new store, walked in Catalog's order until somebody changes it.</summary>
    [HttpPost]
    [ProducesResponseType<StoreServiceModel>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public async Task<IActionResult> Create(CreateStoreViewModel input, CancellationToken cancellationToken)
    {
        var created = await stores.CreateAsync(input, cancellationToken);
        return created.Succeeded ? StatusCode(StatusCodes.Status201Created, created.Value) : this.ProblemFor(created.Error);
    }

    /// <summary>
    /// A store's name and its aisle order, replaced whole: <c>aisles</c> first to last, by Catalog's key, any left out
    /// following in Catalog's order. Against the <c>version</c> the page read; a store changed since is refused with
    /// <c>household.store.changed.conflict</c>.
    /// </summary>
    [HttpPut("{storeId:guid}")]
    [ProducesResponseType<StoreServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> Update(Guid storeId, UpdateStoreViewModel input, CancellationToken cancellationToken) =>
        Respond(await stores.UpdateAsync(storeId, input, cancellationToken));

    /// <summary>Takes a store away; a list being shopped at it goes back to Catalog's order.</summary>
    [HttpDelete("{storeId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid storeId, CancellationToken cancellationToken)
    {
        var deleted = await stores.DeleteAsync(storeId, cancellationToken);
        return deleted.Succeeded ? NoContent() : this.ProblemFor(deleted.Error);
    }

    private IActionResult Respond<T>(OperationResult<T> result) =>
        result.Succeeded ? Ok(result.Value) : this.ProblemFor(result.Error);
}
