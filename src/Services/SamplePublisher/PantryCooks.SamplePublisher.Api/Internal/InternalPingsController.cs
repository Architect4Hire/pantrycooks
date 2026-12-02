using Microsoft.AspNetCore.Mvc;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.SamplePublisher.Contracts;
using PantryCooks.SamplePublisher.Domain;

namespace PantryCooks.SamplePublisher.Api.Internal;

/// <summary>
/// THROWAWAY (RP.0.3): the publisher's internal read. Under <c>/internal/</c>, so the default policy accepts only a
/// service token for this service's audience; a user token is a 403 and no token a 401.
/// </summary>
[ApiController]
[Route("internal/v1/sample/pings")]
public sealed class InternalPingsController(IPingFacade pings) : ControllerBase
{
    [HttpGet("{pingId:guid}")]
    public async Task<IActionResult> Get(Guid pingId, CancellationToken cancellationToken)
    {
        var result = await pings.GetAsync(pingId, cancellationToken);
        return result.Succeeded
            ? Ok(new InternalPingModel(result.Value.PingId, result.Value.Message, result.Value.CreatedAt))
            : this.ProblemFor(result.Error);
    }
}
