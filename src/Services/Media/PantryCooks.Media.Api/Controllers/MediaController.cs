using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.BuildingBlocks.Results;
using PantryCooks.Media.Domain.Facade;
using PantryCooks.Media.Domain.Managers.Assets;

namespace PantryCooks.Media.Api.Controllers;

/// <summary>
/// Media's routes (<c>/api/v1/media</c>, routed to Media by the gateway). Uploading needs a session; reading an
/// asset or a rendition does not, because a ready rendition is what a public recipe page shows.
/// </summary>
[ApiController]
[Route("api/v1/media")]
public sealed class MediaController(IMediaFacade media, IOptions<MediaOptions> options) : ControllerBase
{
    /// <summary>
    /// The request-body limit for the upload route: the file's own limit plus what a multipart envelope costs, so a
    /// picture of exactly <c>Media:MaxUploadBytes</c> is accepted rather than refused for its boundaries. The
    /// gateway route declares the same number, and <c>UploadRouteLimitDriftTests</c> fails when they drift apart
    /// (<c>.claude/rules/media.md</c>).
    /// </summary>
    public const int MaxUploadRequestBytes = (int)MediaOptions.MaxUploadRequestBytes;

    /// <summary>
    /// How much of a form part ASP.NET may hold in memory. Raised to the whole request, because the default spools a
    /// large part to a temporary file on disk — which would put unscanned bytes on the host before the scanner has
    /// seen them. Nothing of an upload touches a disk until it has passed the scan
    /// (<c>rp-1-1-photo-pipeline.md</c>, PC-86).
    /// </summary>
    public const int MaxFormBufferBytes = MaxUploadRequestBytes;

    /// <summary>
    /// Takes one picture: a PNG, JPEG, WebP or GIF, read bounded, walked end to end, scanned, and stored privately.
    /// </summary>
    /// <remarks>
    /// 202, not 201: the renditions a page is shown are written by the worker afterwards, so the asset comes back
    /// with no sources and <c>status</c> <c>scanned</c>, and the page reads it again
    /// (<c>.claude/rules/api-contract.md</c>, "Resource conventions"). Uploading the same file twice answers with the
    /// same asset rather than a second copy.
    /// </remarks>
    [HttpPost("uploads")]
    [RequestSizeLimit(MaxUploadRequestBytes)]
    [RequestFormLimits(MemoryBufferThreshold = MaxFormBufferBytes, MultipartBodyLengthLimit = MaxUploadRequestBytes)]
    [ProducesResponseType<MediaAssetServiceModel>(StatusCodes.Status202Accepted)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status413PayloadTooLarge, "application/problem+json")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    public async Task<IActionResult> Upload(
        [FromForm] UploadRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.File is null)
        {
            return this.ProblemFor(OperationError.ForField(
                MediaErrorCodes.UploadInvalid, "There was no file in the upload.", "file", "Choose a picture to upload."));
        }

        await using var bytes = request.File.OpenReadStream();

        // Neither the declared type nor the declared length is trusted: the first is checked against what the
        // inspector finds in the bytes, and the second only ever refuses early.
        var content = new UploadContent(bytes, request.File.ContentType, request.File.Length);
        var input = new UploadMediaViewModel(request.Purpose, request.AltText, request.RightsHolder, request.Attribution);

        var result = await media.UploadAsync(input, content, cancellationToken).ConfigureAwait(false);

        return result.Succeeded
            ? AcceptedAtAction(nameof(Get), new { assetId = result.Value.Id }, result.Value)
            : this.ProblemFor(result.Error);
    }

    /// <summary>
    /// One asset, with the renditions a <c>&lt;picture&gt;</c> is written from. Its owner sees it in any state;
    /// anyone else sees it only once it is ready, and otherwise gets the same answer as for one that is not there.
    /// </summary>
    [HttpGet("assets/{assetId:guid}")]
    [AllowAnonymous]
    [ProducesResponseType<MediaAssetServiceModel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Get(Guid assetId, CancellationToken cancellationToken)
    {
        var result = await media.GetAsync(assetId, cancellationToken).ConfigureAwait(false);
        return result.Succeeded ? Ok(result.Value) : this.ProblemFor(result.Error);
    }

    /// <summary>
    /// One rendition's bytes, streamed from private storage. This is the only way any picture leaves Media: an
    /// original is never served, and no storage credential or container URL is ever handed out
    /// (<c>.claude/rules/media.md</c>).
    /// </summary>
    /// <remarks>
    /// A rendition's bytes never change — a new picture is a new rendition with a new id — so the response is
    /// immutable and carries the rendition's id as its entity tag. That is what lets the CDN in front of Media keep
    /// it, and what makes a conditional request answer 304 without reading storage.
    /// </remarks>
    [HttpGet("renditions/{renditionId:guid}")]
    [AllowAnonymous]
    [Produces("image/avif", "image/webp", "image/jpeg", "application/problem+json")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status304NotModified)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> GetRendition(Guid renditionId, CancellationToken cancellationToken)
    {
        var tag = new EntityTagHeaderValue($"\"{renditionId:N}\"");

        // Answered before storage is read: a rendition's bytes never change, so a caller that already has them needs
        // no transfer and Media needs no read.
        if (Request.GetTypedHeaders().IfNoneMatch.Any(candidate => candidate.Compare(tag, useStrongComparison: false)))
        {
            Cache();
            return StatusCode(StatusCodes.Status304NotModified);
        }

        var result = await media.GetRenditionAsync(renditionId, cancellationToken).ConfigureAwait(false);
        if (!result.Succeeded)
        {
            return this.ProblemFor(result.Error);
        }

        Cache();
        return File(result.Value.Bytes, result.Value.MediaType, fileDownloadName: null, lastModified: null, entityTag: tag);
    }

    private void Cache()
    {
        var lifetime = (int)options.Value.RenditionCacheLifetime.TotalSeconds;
        Response.Headers.CacheControl = $"public, max-age={lifetime}, immutable";
    }
}

/// <summary>
/// The multipart form the upload route binds. It is the only place <c>IFormFile</c> appears: the domain is handed a
/// stream and a declared type, so nothing of ASP.NET's form handling reaches it
/// (<c>.claude/rules/backend.md</c>).
/// </summary>
public sealed class UploadRequest
{
    /// <summary>The picture.</summary>
    public IFormFile? File { get; init; }

    /// <summary>What it is for: one of <c>recipe-photo</c>, <c>review-photo</c>, <c>profile-photo</c>.</summary>
    public string? Purpose { get; init; }

    /// <summary>What is visible in it, in the uploader's own words.</summary>
    public string? AltText { get; init; }

    public string? RightsHolder { get; init; }

    public string? Attribution { get; init; }
}
