using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Identity.Domain.Facade;
using PantryCooks.Identity.Domain.Managers.DataRights;

namespace PantryCooks.Identity.Api.Controllers;

/// <summary>
/// The signed-in account's data exports (<c>/api/v1/me/exports</c>, routed to Identity by the gateway): one
/// archive of everything PantryCooks holds about the account (AC-05).
/// </summary>
/// <remarks>
/// <para>
/// A request is a long-running operation with an operation resource (<c>.claude/rules/api-contract.md</c>,
/// "Resource conventions"), which is why it answers <c>202</c> and a status route rather than the archive. The
/// assembly is immediate today, because Identity is the only service that holds anything; the shape is the one
/// that still works when a second service has to answer first.
/// </para>
/// <para>
/// Every answer is <c>no-store</c>, the archive above all: it is everything about one person in one file.
/// </para>
/// </remarks>
[ApiController]
[Route("api/v1/me/exports")]
public sealed class DataExportsController(IDataRightsFacade dataRights) : ControllerBase
{
    /// <summary>Asks for an export. <c>202</c> with the operation resource; the archive is a separate read.</summary>
    [HttpPost]
    [ProducesResponseType<AccountExportServiceModel>(StatusCodes.Status202Accepted)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
    public async Task<IActionResult> Ask(CancellationToken cancellationToken)
    {
        var result = await dataRights.RequestOwnExportAsync(cancellationToken);
        NoStore();

        return result.Succeeded
            ? AcceptedAtAction(nameof(Get), new { exportId = result.Value.ExportId }, result.Value)
            : this.ProblemFor(result.Error);
    }

    /// <summary>One export of this account's: whether it is ready, when it expires, and what it holds.</summary>
    [HttpGet("{exportId}")]
    [ProducesResponseType<AccountExportServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Get(string exportId, CancellationToken cancellationToken)
    {
        var result = await dataRights.GetOwnExportAsync(exportId, cancellationToken);
        NoStore();
        return result.Succeeded ? Ok(result.Value) : this.ProblemFor(result.Error);
    }

    /// <summary>
    /// The archive itself, built from the account's live rows now. <c>410</c> once the export has expired, which
    /// is the page's cue to offer a new one.
    /// </summary>
    [HttpGet("{exportId}/archive")]
    [Produces("application/zip", "application/problem+json")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status410Gone, "application/problem+json")]
    public async Task<IActionResult> Download(string exportId, CancellationToken cancellationToken)
    {
        var result = await dataRights.DownloadOwnExportAsync(exportId, cancellationToken);
        NoStore();

        return result.Succeeded
            ? File(result.Value.Bytes, AccountExportArchiveServiceModel.MediaType, result.Value.FileName)
            : this.ProblemFor(result.Error);
    }

    private void NoStore() => Response.Headers[HeaderNames.CacheControl] = "no-store";
}
