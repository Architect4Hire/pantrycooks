using Microsoft.AspNetCore.Mvc;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.Household.Domain.Facade;
using PantryCooks.Household.Domain.Managers.Households;

namespace PantryCooks.Household.Api.Controllers;

/// <summary>
/// An invitation, from the side of the person who holds it (<c>/api/v1/me/household-invitations</c>, AC-02, RP.5.1). They
/// are not in the household yet, so there is no household in the route: the token is what admits them, to this one
/// invitation and nothing else. It is always in the body, because a URL is written to logs.
/// </summary>
/// <remarks>
/// A token that was never made, was used, was cancelled or has expired is one answer,
/// <c>household.invitation.not_found</c>, which says nothing about any household.
/// </remarks>
[ApiController]
[Route("api/v1/me/household-invitations")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
public sealed class MyInvitationsController(IInvitationFacade invitations) : ControllerBase
{
    /// <summary>Which household the invitation is to, and who sent it. Changes nothing.</summary>
    [HttpPost("preview")]
    [ProducesResponseType<InvitationPreviewServiceModel>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Preview(InvitationTokenViewModel input, CancellationToken cancellationToken)
    {
        var result = await invitations.PreviewAsync(input, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : this.ProblemFor(result.Error);
    }

    /// <summary>
    /// Joins the household, under the name the caller gives, and answers it. The invitation is used up. A caller who is
    /// already in it is answered the household and uses nothing up.
    /// </summary>
    [HttpPost("accept")]
    [ProducesResponseType<HouseholdServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public async Task<IActionResult> Accept(AcceptInvitationViewModel input, CancellationToken cancellationToken)
    {
        var result = await invitations.AcceptAsync(input, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : this.ProblemFor(result.Error);
    }
}
