using Microsoft.AspNetCore.Mvc;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.Community.Domain.Facade;
using PantryCooks.Community.Domain.Managers.Reports;

namespace PantryCooks.Community.Api.Controllers;

/// <summary>
/// The cooks this account has blocked (<c>/api/v1/me/blocks</c>, routed to Community by the gateway on the account
/// limit; CM-13, RP.3.10).
/// </summary>
/// <remarks>
/// <para>
/// The account is the session's, and the cook is named by their handle: the id is resolved from a published profile
/// and never taken from the request (<c>.claude/rules/tenancy.md</c>, "Resolution").
/// </para>
/// <para>
/// <b>A set, so the writes are idempotent.</b> <c>PUT</c> means "blocked" and <c>DELETE</c> means "not blocked",
/// however many times either arrives, and both answer 204: there is nothing to say back about a set whose one
/// reader is the account itself (<c>.claude/rules/api-contract.md</c>, "Resource conventions").
/// </para>
/// <para>
/// <b>What a block does</b> (<c>.claude/rules/community.md</c>): neither cook is shown the other's reviews, check-ins
/// or profile page. It moves no figure — a recipe's average and its made-it counts are facts about the recipe — and
/// it hides no recipe, so nobody silences a critic by blocking them (PC-359). A cook who should not be on
/// PantryCooks at all is <em>reported</em>; a cook you would rather not read is blocked.
/// </para>
/// <para>
/// A handle nobody has taken, one whose profile is waiting for a moderator, one that was refused and one whose
/// account is gone all answer <c>community.block.cook.not_found</c>, so a block never says whose profile was turned
/// down (PC-348's rule).
/// </para>
/// </remarks>
[ApiController]
[Route("api/v1/me/blocks")]
public sealed class MyBlocksController(IMyBlockFacade blocks) : ControllerBase
{
    /// <summary>One page of the cooks this account blocks, newest first, with the name each chose to show.</summary>
    [HttpGet]
    [ProducesResponseType<MyBlocksPageServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> Read(
        [FromQuery] string? cursor, [FromQuery] int? limit, CancellationToken cancellationToken)
    {
        var result = await blocks.ReadAsync(cursor, limit, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : this.ProblemFor(result.Error);
    }

    /// <summary>Blocks the cook that handle names. Blocking one already blocked changes nothing.</summary>
    [HttpPut("{handle}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ValidationProblemDetails>(
        StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public async Task<IActionResult> Block(string handle, CancellationToken cancellationToken)
    {
        var result = await blocks.BlockAsync(handle, cancellationToken);
        return result.Succeeded ? NoContent() : this.ProblemFor(result.Error);
    }

    /// <summary>
    /// Unblocks them. Unblocking a cook who was not blocked changes nothing, and a cook whose profile a moderator
    /// has since refused can still be unblocked — or a block would outlive the only name that could undo it.
    /// </summary>
    [HttpDelete("{handle}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Unblock(string handle, CancellationToken cancellationToken)
    {
        var result = await blocks.UnblockAsync(handle, cancellationToken);
        return result.Succeeded ? NoContent() : this.ProblemFor(result.Error);
    }
}
