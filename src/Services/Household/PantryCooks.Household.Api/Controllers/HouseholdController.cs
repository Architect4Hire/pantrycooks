using Microsoft.AspNetCore.Mvc;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Household.Api.Tenancy;
using PantryCooks.Household.Domain.Facade;
using PantryCooks.Household.Domain.Managers.Households;

namespace PantryCooks.Household.Api.Controllers;

/// <summary>
/// One household and the people in it (<c>/api/v1/households/{householdSlug}</c>, AC-02, RP.5.1). Everybody in it reads
/// it; only its owner invites, removes, renames or hands it over, which is refused with
/// <c>household.owner_only.forbidden</c>. Nobody else is told it exists.
/// </summary>
[ApiController]
[HouseholdRoute]
[Route(HouseholdRouteAttribute.Prefix)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
public sealed class HouseholdController(IHouseholdFacade households, IInvitationFacade invitations) : ControllerBase
{
    /// <summary>The household: its people, and for its owner the invitations still waiting.</summary>
    [HttpGet]
    [ProducesResponseType<HouseholdServiceModel>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(CancellationToken cancellationToken) =>
        Respond(await households.GetAsync(cancellationToken));

    /// <summary>Renames the household, from the version it was read at. Its address does not change.</summary>
    [HttpPut]
    [ProducesResponseType<HouseholdServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> Rename(RenameHouseholdViewModel input, CancellationToken cancellationToken) =>
        Respond(await households.RenameAsync(input, cancellationToken));

    /// <summary>Changes what the caller is called in this household.</summary>
    [HttpPut("members/me")]
    [ProducesResponseType<HouseholdServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> RenameYourself(RenameYourselfViewModel input, CancellationToken cancellationToken) =>
        Respond(await households.RenameYourselfAsync(input, cancellationToken));

    /// <summary>Takes somebody out of the household. The owner's alone.</summary>
    [HttpDelete("members/{memberId:guid}")]
    [ProducesResponseType<HouseholdServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> RemoveMember(Guid memberId, CancellationToken cancellationToken) =>
        Respond(await households.RemoveMemberAsync(memberId, cancellationToken));

    /// <summary>
    /// Makes another member the owner, and the caller an ordinary member. Whatever the caller had invited is cancelled.
    /// </summary>
    [HttpPost("members/{memberId:guid}/make-owner")]
    [ProducesResponseType<HouseholdServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    public async Task<IActionResult> MakeOwner(Guid memberId, CancellationToken cancellationToken) =>
        Respond(await households.HandOverAsync(memberId, cancellationToken));

    /// <summary>
    /// Leaves the household. The last person out closes it, with everything in it; an owner with other people in the
    /// household is refused with <c>household.owner_must_hand_over.conflict</c>.
    /// </summary>
    [HttpPost("leave")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public async Task<IActionResult> Leave(CancellationToken cancellationToken) =>
        Respond(await households.LeaveAsync(cancellationToken));

    /// <summary>
    /// Invites one person. With an address it is emailed; without one, or when the email could not be sent, the answer
    /// carries the link to pass on, which is never said again.
    /// </summary>
    [HttpPost("invitations")]
    [ProducesResponseType<InvitationMadeServiceModel>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
    public async Task<IActionResult> Invite(CreateInvitationViewModel input, CancellationToken cancellationToken)
    {
        var result = await invitations.CreateAsync(input, cancellationToken);

        // 201 with no Location: an invitation has no address of its own to read.
        return result.Succeeded ? StatusCode(StatusCodes.Status201Created, result.Value) : this.ProblemFor(result.Error);
    }

    /// <summary>Cancels an invitation nobody has used. Its link stops working at once.</summary>
    [HttpDelete("invitations/{invitationId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    public async Task<IActionResult> CancelInvitation(Guid invitationId, CancellationToken cancellationToken) =>
        Respond(await invitations.CancelAsync(invitationId, cancellationToken));

    private IActionResult Respond<T>(OperationResult<T> result) =>
        result.Succeeded ? Ok(result.Value) : this.ProblemFor(result.Error);

    private IActionResult Respond(OperationResult result) =>
        result.Succeeded ? NoContent() : this.ProblemFor(result.Error);
}
