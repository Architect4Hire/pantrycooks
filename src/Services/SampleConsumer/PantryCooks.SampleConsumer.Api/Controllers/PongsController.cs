using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.SampleConsumer.Domain;

namespace PantryCooks.SampleConsumer.Api.Controllers;

/// <summary>
/// THROWAWAY (RP.0.3): the consumer's projection, and the same row beside its owner's current copy read through one
/// internal call with a service token. Anonymous only because there are no sessions until RP.0.5.
/// </summary>
[ApiController]
[Route("api/v1/sample/pongs")]
[AllowAnonymous]
public sealed class PongsController(IPongFacade pongs) : ControllerBase
{
    [HttpGet("{pingId:guid}")]
    public async Task<IActionResult> Get(Guid pingId, CancellationToken cancellationToken)
    {
        var result = await pongs.GetAsync(pingId, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : this.ProblemFor(result.Error);
    }

    [HttpGet("{pingId:guid}/origin")]
    public async Task<IActionResult> GetWithOrigin(Guid pingId, CancellationToken cancellationToken)
    {
        var result = await pongs.GetWithOriginAsync(pingId, cancellationToken);
        return result.Succeeded ? Ok(result.Value) : this.ProblemFor(result.Error);
    }
}
