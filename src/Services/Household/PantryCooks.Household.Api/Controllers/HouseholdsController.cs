using Microsoft.AspNetCore.Mvc;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.Household.Domain.Facade;
using PantryCooks.Household.Domain.Managers.Households;

namespace PantryCooks.Household.Api.Controllers;

/// <summary>
/// The households the signed-in account is in (<c>/api/v1/households</c>, AC-02, RP.5.1). The account is the session's
/// and never a field, a query parameter or a header (<c>.claude/rules/tenancy.md</c>, "Resolution").
/// </summary>
/// <remarks>
/// No <c>[OperationLimit]</c>: <c>LimitedOperation</c> does not exist yet, as every prompt since RP.0.8 has recorded. How
/// many households an account may be in is counted from its own rows.
/// </remarks>
[ApiController]
[Route("api/v1/households")]
public sealed class HouseholdsController(IHouseholdFacade households) : ControllerBase
{
    /// <summary>
    /// The caller's personal household and every shared one they are in. An account that has no personal household yet is
    /// given it by this read.
    /// </summary>
    [HttpGet]
    [ProducesResponseType<HouseholdsServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> List(CancellationToken cancellationToken)
    {
        var result = await households.ListAsync(cancellationToken);
        return result.Succeeded ? Ok(result.Value) : this.ProblemFor(result.Error);
    }

    /// <summary>A new household to share, with the caller as its owner.</summary>
    [HttpPost]
    [ProducesResponseType<HouseholdServiceModel>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public async Task<IActionResult> Create(CreateHouseholdViewModel input, CancellationToken cancellationToken)
    {
        var result = await households.CreateAsync(input, cancellationToken);
        return result.Succeeded
            ? CreatedAtAction(
                nameof(HouseholdController.Get), "Household", new { householdSlug = result.Value.Slug }, result.Value)
            : this.ProblemFor(result.Error);
    }
}
