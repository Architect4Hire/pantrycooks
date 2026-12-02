using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.Identity.Domain.Facade;
using PantryCooks.Identity.Domain.Managers.DataRights;

namespace PantryCooks.Identity.Api.Controllers;

/// <summary>
/// Deleting one's own account (<c>/api/v1/account/deletions</c>, routed to Identity by the gateway) — AC-05.
/// </summary>
/// <remarks>
/// <para>
/// An action resource rather than <c>DELETE /api/v1/account</c>, because the request carries the current password
/// as proof the person at the keyboard owns the account, and it sits beside the other whole-account operations
/// (<c>password-changes</c>, <c>password-resets</c>). It needs a session: the route is anonymous for nobody.
/// </para>
/// <para>
/// It answers with what was erased, from the server's own list (<c>AccountDataMap</c>), so the list the person
/// was shown before they confirmed is the list the server acted on. Nothing can be undone afterwards: the
/// account's rows are gone and its <c>Accounts</c> row holds only its id.
/// </para>
/// </remarks>
[ApiController]
[Route("api/v1/account/deletions")]
public sealed class AccountDeletionsController(IDataRightsFacade dataRights) : ControllerBase
{
    [HttpPost]
    [ProducesResponseType<AccountDeletedServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Delete(DeleteAccountViewModel input, CancellationToken cancellationToken)
    {
        var result = await dataRights.DeleteOwnAccountAsync(input, cancellationToken);
        Response.Headers[HeaderNames.CacheControl] = "no-store";
        return result.Succeeded ? Ok(result.Value) : this.ProblemFor(result.Error);
    }
}
