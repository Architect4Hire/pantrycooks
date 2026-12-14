using Microsoft.AspNetCore.Mvc;
using PantryCooks.Ai.Domain.Facade;
using PantryCooks.Ai.Domain.Managers.Metering;
using PantryCooks.BuildingBlocks.Problems;

namespace PantryCooks.Ai.Api.Controllers;

/// <summary>
/// An account's own AI allowance (RP.3.3): what it was given this period, what it has spent, and when it resets.
/// </summary>
/// <remarks>
/// <para>
/// The account comes from the session only (<c>.claude/rules/tenancy.md</c>, "Resolution"); there is no route here
/// that takes one. The figures are the caller's own and nobody else's — not the deployment's default, not the
/// platform's spend, not another account's balance.
/// </para>
/// <para>
/// <b>Why this is the AI service's only route.</b> RP.3.3 builds no capability, so there is nothing to ask for yet:
/// work arrives as a command on <c>ai-requests</c> and never as an HTTP request, so nothing can ask for AI in another
/// account's name. The kitchen assistant's interactive route (AI-01, RP.7.1) is the first one that will take a
/// request.
/// </para>
/// <para>
/// No <c>[OperationLimit]</c>: <c>LimitedOperation</c> does not exist yet, as every prompt since RP.0.8 has recorded
/// (<c>.claude/rules/backend.md</c>, "Limits"). The gateway's <c>account</c> rate-limit policy is what bounds this
/// route today — and the allowance itself is the real limit on anything that spends a provider call.
/// </para>
/// </remarks>
[ApiController]
[Route("api/v1/me/ai")]
public sealed class AiAllowanceController(IAiAllowanceFacade allowance) : ControllerBase
{
    /// <summary>
    /// What is left of this period's AI allowance.
    /// </summary>
    /// <remarks>
    /// Reading it opens the period if it is the first thing the account has done in it, so a cook who has never used
    /// AI gets a figure rather than an empty answer. <c>isNearlySpent</c> is the server's judgement, not a fraction
    /// the page works out: the line is drawn once, in configuration.
    /// </remarks>
    [HttpGet("allowance")]
    [ProducesResponseType<AiAllowanceServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> Allowance(CancellationToken cancellationToken)
    {
        var result = await allowance.GetAsync(cancellationToken);

        return result.Succeeded ? Ok(result.Value) : this.ProblemFor(result.Error);
    }
}
