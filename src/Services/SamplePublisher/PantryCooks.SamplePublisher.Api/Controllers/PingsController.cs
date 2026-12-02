using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.SamplePublisher.Domain;
using PantryCooks.SamplePublisher.Domain.Managers.Pings;

namespace PantryCooks.SamplePublisher.Api.Controllers;

/// <summary>
/// THROWAWAY (RP.0.3): records a ping, which publishes <c>SamplePublisher.Pinged.v1</c> through the outbox.
/// </summary>
/// <remarks>
/// Anonymous only because there are no sessions until RP.0.5 and the end-to-end journey reaches it through the
/// gateway; a real product route never writes anonymously.
/// </remarks>
[ApiController]
[Route("api/v1/sample/pings")]
[AllowAnonymous]
public sealed class PingsController(IPingFacade pings) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Create(CreatePingViewModel input, CancellationToken cancellationToken)
    {
        var result = await pings.CreateAsync(input, cancellationToken);
        return result.Succeeded
            ? CreatedAtAction(nameof(Get), new { pingId = result.Value.PingId }, result.Value)
            : this.ProblemFor(result.Error);
    }

    [HttpGet("{pingId:guid}")]
    public async Task<IActionResult> Get(Guid pingId, CancellationToken cancellationToken)
    {
        var result = await pings.GetAsync(pingId, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : this.ProblemFor(result.Error);
    }
}
