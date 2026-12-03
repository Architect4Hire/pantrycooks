using Microsoft.AspNetCore.Mvc;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Identity.Domain.Facade;
using PantryCooks.Identity.Domain.Managers.DataRights;

namespace PantryCooks.Identity.Api.Controllers;

/// <summary>
/// The signed-in account's data exports (<c>/api/v1/me/data-exports</c>, RP.0.8, AC-05): one archive of everything
/// the account holds. Asking for one is an operation (<c>202</c>), so the contract holds when other services add their
/// parts and an export takes time; today it is ready at once.
/// </summary>
[ApiController]
[Route("api/v1/me/data-exports")]
public sealed class DataExportsController(IDataRightsFacade dataRights) : ControllerBase
{
    /// <summary>
    /// Asks for a copy of the account's data. Asking again within the hour answers the same export rather than
    /// making another.
    /// </summary>
    [HttpPost]
    [ProducesResponseType<DataExportServiceModel>(StatusCodes.Status202Accepted)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Start(CancellationToken cancellationToken)
    {
        var result = await dataRights.RequestExportAsync(cancellationToken);
        return result.Succeeded
            ? AcceptedAtAction(nameof(Get), new { exportId = result.Value.Id }, result.Value)
            : this.ProblemFor(result.Error);
    }

    /// <summary>The account's newest exports, newest first, expired ones included until they are cleared.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<DataExportServiceModel>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> List(CancellationToken cancellationToken) =>
        Respond(await dataRights.ListExportsAsync(cancellationToken));

    /// <summary>One export: pending, ready or expired.</summary>
    [HttpGet("{exportId:guid}")]
    [ProducesResponseType<DataExportServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Get(Guid exportId, CancellationToken cancellationToken) =>
        Respond(await dataRights.GetExportAsync(exportId, cancellationToken));

    /// <summary>
    /// The export's archive, a zip built from what the account holds now. Never cached anywhere: it carries diets and
    /// allergens.
    /// </summary>
    [HttpGet("{exportId:guid}/archive")]
    [ProducesResponseType<Stream>(StatusCodes.Status200OK, DataExportArchiveServiceModel.ContentType)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status410Gone, "application/problem+json")]
    public async Task<IActionResult> Archive(Guid exportId, CancellationToken cancellationToken)
    {
        var result = await dataRights.DownloadAsync(exportId, cancellationToken);
        if (!result.Succeeded)
        {
            return this.ProblemFor(result.Error);
        }

        Response.Headers.CacheControl = "no-store";
        return File(result.Value.Content, DataExportArchiveServiceModel.ContentType, result.Value.FileName);
    }

    private IActionResult Respond<T>(OperationResult<T> result) =>
        result.Succeeded ? Ok(result.Value) : this.ProblemFor(result.Error);
}
