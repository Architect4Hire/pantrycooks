using Microsoft.AspNetCore.Mvc;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Community.Domain.Facade;
using PantryCooks.Community.Domain.Managers.Profiles;

namespace PantryCooks.Community.Api.Controllers;

/// <summary>
/// The signed-in account's own public profile (<c>/api/v1/me/profile</c>, routed to Community by the gateway on the
/// account limit; CM-08, RP.3.9).
/// </summary>
/// <remarks>
/// <para>
/// The account is the session's. It is never a field, a query parameter or a header, and a service token is refused:
/// no service is a cook (<c>.claude/rules/tenancy.md</c>, "Resolution").
/// </para>
/// <para>
/// <b>One profile per account, and the replace is the operation.</b> There is no <c>POST</c>: sending the <c>PUT</c>
/// twice leaves the same state, so a retry whose first answer was lost costs nothing
/// (<c>.claude/rules/api-contract.md</c>). The database holds the rule as well as the code does — one row per
/// account, by a unique index.
/// </para>
/// <para>
/// <b>Nothing here makes anything public.</b> The name, the sentence and the picture go to a moderator as one
/// reading, and until one has been passed there is no public page at all; what a moderator already passed stays on
/// the page while a new reading waits (RC-11's rule, PC-325). There is no operation on this route that writes
/// <c>published</c>.
/// </para>
/// <para>
/// <b>The handle is chosen once.</b> It is read on the first write and fixed afterwards (the owner's decision for
/// RP.3.9): a later request that sends a different one answers
/// <c>community.profile.handle_fixed.conflict</c> rather than quietly keeping the old one. One another account
/// already holds answers <c>community.profile.handle_taken.conflict</c>.
/// </para>
/// <para>
/// <b>A cook shows their own picture.</b> It must be one this account uploaded as a <c>profile-photo</c> and that
/// Media has finished; anything else is <c>community.profile.picture_not_ready.conflict</c>, with the same words
/// whether it is someone else's, was never there, or is still rendering (PC-310's rule).
/// </para>
/// <para>
/// No <c>[OperationLimit]</c>: <c>LimitedOperation</c> does not exist yet, as every prompt since RP.0.8 has recorded
/// (<c>.claude/rules/backend.md</c>, "Limits"). The allowance is <c>Community:Profiles:MaxEditsADay</c>, counted
/// from the account's own queue rows, over the gateway's <c>account</c> policy at the edge.
/// </para>
/// </remarks>
[ApiController]
[Route("api/v1/me/profile")]
public sealed class MyProfileController(IMyProfileFacade profiles) : ControllerBase
{
    /// <summary>
    /// This account's profile: what it last wrote, where that is and why, and the name the public page shows now.
    /// </summary>
    /// <remarks>
    /// An account with no profile answers <c>handle: null</c> rather than a 404, with <c>handleEditable</c> true:
    /// a read of your own profile is a question with an answer either way, and the editor draws its first use from
    /// it.
    /// </remarks>
    [HttpGet]
    [ProducesResponseType<MyProfileServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Read(CancellationToken cancellationToken) =>
        Respond(await profiles.ReadAsync(cancellationToken));

    /// <summary>Replaces this account's profile: the name, the sentence under it and the picture beside it.</summary>
    /// <remarks>
    /// A changed name, sentence or picture is sent to a moderator and answers <c>pending</c>; a write that changes
    /// none of them changes nothing and costs nothing. An account that has changed its profile as many times today
    /// as PantryCooks takes answers <c>community.profile.too_many.unprocessable</c>, with its own figures and
    /// nobody else's.
    /// </remarks>
    [HttpPut]
    [ProducesResponseType<MyProfileServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public async Task<IActionResult> Write(WriteProfileViewModel input, CancellationToken cancellationToken) =>
        Respond(await profiles.WriteAsync(input, cancellationToken));

    private IActionResult Respond(OperationResult<MyProfileServiceModel> result) =>
        result.Succeeded ? Ok(result.Value) : this.ProblemFor(result.Error);
}
