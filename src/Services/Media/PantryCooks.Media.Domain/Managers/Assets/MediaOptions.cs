using Microsoft.Extensions.Options;

namespace PantryCooks.Media.Domain.Managers.Assets;

/// <summary>
/// The pipeline's limits and the sizes it writes (<c>.claude/rules/media.md</c>). Configuration, never a literal at
/// a call site, so a deployment can tighten a limit without a code change — and so every limit is in one place a
/// reviewer can read.
/// </summary>
public sealed class MediaOptions
{
    public const string SectionName = "Media";

    /// <summary>
    /// The most bytes one upload may be, as both the API action and the gateway route declare it. A constant because
    /// an attribute needs one, and <see cref="MaxUploadBytes"/> is validated against it as a ceiling: configuration
    /// may hold the application to less, never to more than the edge accepts (<c>UploadRouteLimitDriftTests</c>).
    /// </summary>
    public const long DefaultMaxUploadBytes = 20 * 1024 * 1024;

    /// <summary>
    /// What a multipart form costs beyond the file: the boundaries, the headers and the four text fields. The
    /// request-body limit is the file's limit plus this, so a picture of exactly
    /// <see cref="DefaultMaxUploadBytes"/> is accepted rather than refused at the edge for its envelope.
    /// </summary>
    public const long MultipartOverheadBytes = 64 * 1024;

    /// <summary>The request-body limit the API action and the gateway route both declare.</summary>
    public const long MaxUploadRequestBytes = DefaultMaxUploadBytes + MultipartOverheadBytes;

    /// <summary>
    /// The most bytes one upload may be. Checked by the application over the bytes that actually arrive, not by
    /// trusting <c>Content-Length</c>; the API action's and the gateway route's request-body limits name the same
    /// number, and <c>UploadRouteLimitDriftTests</c> fails when the three disagree.
    /// </summary>
    /// <remarks>
    /// Twenty mebibytes: a generous photograph, and well under any ordinary <c>StreamMaxLength</c> in
    /// <c>clamd.conf</c>. A stream over clamd's own limit is answered with <c>INSTREAM size limit exceeded</c>,
    /// which this service treats as unscanned and so refuses — so the application's limit is deliberately the
    /// tighter of the two.
    /// </remarks>
    public long MaxUploadBytes { get; set; } = DefaultMaxUploadBytes;

    /// <summary>
    /// The most pixels a picture may hold. A decompression bomb is small on disk and enormous decoded, so the
    /// header's dimensions are multiplied and refused before a decoder is ever handed the bytes.
    /// </summary>
    public long MaxPixels { get; set; } = 50_000_000;

    /// <summary>The longest side a picture may have, so one absurd dimension is refused as well as one absurd area.</summary>
    public int MaxDimension { get; set; } = 10_000;

    /// <summary>The shortest side worth keeping: below it there is nothing to make renditions of.</summary>
    public int MinDimension { get; set; } = 64;

    /// <summary>
    /// The widths renditions are written at, for a page's width descriptors. A width above the original's is never
    /// written: upscaling invents detail the photographer did not take.
    /// </summary>
    public IList<int> RenditionWidths { get; } = [320, 480, 640, 960, 1280, 1920];

    /// <summary>AVIF quality: the smallest files, and the format a modern browser is offered first.</summary>
    public int AvifQuality { get; set; } = 50;

    public int WebPQuality { get; set; } = 72;

    /// <summary>JPEG quality: the fallback every browser reads.</summary>
    public int JpegQuality { get; set; } = 78;

    /// <summary>
    /// How long a rendition may be cached. Its bytes never change — a new picture is a new rendition with a new id —
    /// so it is immutable and the CDN in front of Media keeps it.
    /// </summary>
    /// <remarks>
    /// Thirty days rather than a year, because an erasure cannot reach a cache: deleting an account removes the rows
    /// and the bytes, and an edge or a browser that already has a copy keeps it for the lifetime this names. Thirty
    /// days is long enough for the Core Web Vitals budget a recipe page is held to and short enough that "erased"
    /// becomes true everywhere within a month. A deployment with a CDN that can be purged shortens it further and
    /// purges on erasure (<c>rp-1-1-photo-pipeline.md</c>, PC-90).
    /// </remarks>
    public TimeSpan RenditionCacheLifetime { get; set; } = TimeSpan.FromDays(30);

    public MediaScannerOptions Scanner { get; } = new();
}

/// <summary>Where uploads are scanned, and what happens when the scanner cannot be reached.</summary>
public sealed class MediaScannerOptions
{
    /// <summary>
    /// Whether a scanner is expected. Off, every upload is refused with <c>media.upload.scan_unavailable</c> rather
    /// than stored unscanned: nothing is public before its scan, and a pipeline that quietly skipped the scan when
    /// the engine was missing would be worse than one that says so.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>How long one file's scan may take before the upload is refused as unscannable.</summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>The Aspire connection the scanner is reached by, as the AppHost names it.</summary>
    public string ConnectionName { get; set; } = "clamav";
}

internal sealed class MediaOptionsValidator : IValidateOptions<MediaOptions>
{
    public ValidateOptionsResult Validate(string? name, MediaOptions options)
    {
        var problems = new List<string>();

        if (options.MaxUploadBytes < 64 * 1024)
        {
            problems.Add("Media:MaxUploadBytes must be at least 64 KiB.");
        }

        // The application may be stricter than the edge, never looser. A configured limit above what the action and
        // the gateway route accept would be a limit that never applies: the edge would refuse first, with a message
        // naming a size nobody configured.
        if (options.MaxUploadBytes > MediaOptions.DefaultMaxUploadBytes)
        {
            problems.Add(
                $"Media:MaxUploadBytes must be at most {MediaOptions.DefaultMaxUploadBytes} bytes, which is what the "
                + "upload route and the gateway route accept. Raising it means raising all three together.");
        }

        if (options.MaxPixels < 1)
        {
            problems.Add("Media:MaxPixels must be positive.");
        }

        if (options.MinDimension < 1 || options.MaxDimension <= options.MinDimension)
        {
            problems.Add("Media:MinDimension must be positive and below Media:MaxDimension.");
        }

        if (options.RenditionWidths.Count == 0 || options.RenditionWidths.Any(width => width < 1))
        {
            problems.Add("Media:RenditionWidths must name at least one positive width.");
        }

        if (options.RenditionWidths.Distinct().Count() != options.RenditionWidths.Count)
        {
            problems.Add("Media:RenditionWidths must not repeat a width.");
        }

        foreach (var (quality, key) in new[]
        {
            (options.AvifQuality, "AvifQuality"), (options.WebPQuality, "WebPQuality"), (options.JpegQuality, "JpegQuality"),
        })
        {
            if (quality is < 1 or > 100)
            {
                problems.Add($"Media:{key} must be between 1 and 100.");
            }
        }

        if (options.Scanner.Timeout <= TimeSpan.Zero)
        {
            problems.Add("Media:Scanner:Timeout must be positive.");
        }

        return problems.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(problems);
    }
}
