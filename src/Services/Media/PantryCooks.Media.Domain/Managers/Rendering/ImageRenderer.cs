using ImageMagick;
using Microsoft.Extensions.Options;
using PantryCooks.Media.Domain.Managers.Assets;
using PantryCooks.Media.Domain.Managers.FileInspection;

namespace PantryCooks.Media.Domain.Managers.Rendering;

/// <summary>An original that no decoder will read, though the inspector walked it as a picture.</summary>
public sealed class UndecodableImageException(string message, Exception innerException)
    : Exception(message, innerException);

/// <summary>
/// Turns one stored original into the responsive renditions a page is served, and says what metadata the original
/// held (<c>.claude/rules/media.md</c>). No I/O: it is handed bytes and gives bytes back, so the worker owns when
/// the work happens and this owns what it produces.
/// </summary>
internal interface IImageRenderer
{
    /// <summary>
    /// Everything one original yields: its oriented dimensions, what metadata it held, and a rendition at each
    /// configured width up to its own in each rendition format — oriented as the camera meant it and stripped of
    /// every profile and tag. One decode, because decoding is the expensive part.
    /// </summary>
    RenderOutput Render(ReadOnlyMemory<byte> original, CancellationToken cancellationToken);
}

/// <summary>What rendering one original produced.</summary>
/// <param name="Width">The original's width once its orientation tag has been applied.</param>
/// <param name="Height">The original's height once oriented.</param>
/// <param name="Metadata">What the original held that no rendition carries.</param>
/// <param name="Images">The renditions, narrowest first.</param>
internal sealed record RenderOutput(int Width, int Height, MetadataFindings Metadata, IReadOnlyList<RenderedImage> Images);

/// <summary>
/// ImageMagick, through Magick.NET: the one decoder in PantryCooks that writes AVIF as well as WebP and JPEG.
/// </summary>
/// <remarks>
/// <para>
/// Orientation is applied before anything is stripped. An EXIF orientation tag is metadata, so stripping it without
/// first rotating the pixels would publish every phone photograph on its side — the dimensions the renditions report
/// are therefore the oriented ones, which is also what a page lays out against.
/// </para>
/// <para>
/// A colour profile is stripped too, so a wide-gamut photograph is converted to sRGB first rather than having its
/// profile removed and its colours silently shifted.
/// </para>
/// <para>
/// Nothing is ever scaled up. A width above the original's would invent detail the photographer did not take, and
/// the largest rendition is the original's own width when that is narrower than the widest configured size.
/// </para>
/// </remarks>
internal sealed class MagickImageRenderer(IOptions<MediaOptions> options) : IImageRenderer
{
    /// <summary>
    /// Bounds what one decode may spend, set once per process. The pixel limit at upload is read from the header a
    /// file declares; this is what holds a file whose header understates it, and it is ImageMagick's own check rather
    /// than ours, so it fires inside the decoder before the memory is taken.
    /// </summary>
    static MagickImageRenderer()
    {
        var limits = new MediaOptions();

        ResourceLimits.Width = (ulong)limits.MaxDimension;
        ResourceLimits.Height = (ulong)limits.MaxDimension;

        // Four bytes a pixel at the pixel ceiling, which is the one decoded copy the renderer holds.
        ResourceLimits.Memory = (ulong)limits.MaxPixels * 4;
        ResourceLimits.LimitMemory(new Percentage(50));
    }

    public RenderOutput Render(ReadOnlyMemory<byte> original, CancellationToken cancellationToken)
    {
        var settings = options.Value;

        using var source = Read(original);
        var metadata = FindMetadata(source);

        source.AutoOrient();

        if (source.GetProfile("icc") is not null)
        {
            source.TransformColorSpace(ColorProfiles.SRGB);
        }

        source.Strip();

        var sourceWidth = (int)source.Width;
        var sourceHeight = (int)source.Height;
        var rendered = new List<RenderedImage>();

        foreach (var width in WidthsFor(sourceWidth, settings))
        {
            cancellationToken.ThrowIfCancellationRequested();

            using var scaled = source.Clone();
            if (width != sourceWidth)
            {
                // Proportional: the height follows from the width, so no rendition is distorted.
                scaled.Resize(new MagickGeometry((uint)width, 0) { IgnoreAspectRatio = false });
            }

            // A clone carries the source's profiles, so strip again before encoding.
            scaled.Strip();

            foreach (var format in ImageFormats.Renditions)
            {
                cancellationToken.ThrowIfCancellationRequested();

                using var encoded = scaled.Clone();
                encoded.Format = MagickFormatOf(format);
                encoded.Quality = (uint)QualityOf(format, settings);

                // A JPEG has no alpha: a transparent PNG would otherwise render its background black.
                if (format == ImageFormats.Jpeg && encoded.HasAlpha)
                {
                    encoded.BackgroundColor = MagickColors.White;
                    encoded.Alpha(AlphaAction.Remove);
                }

                rendered.Add(new RenderedImage(format, (int)encoded.Width, (int)encoded.Height, encoded.ToByteArray()));
            }
        }

        return new RenderOutput(sourceWidth, sourceHeight, metadata, rendered);
    }

    private static MetadataFindings FindMetadata(IMagickImage<byte> image)
    {
        var exif = image.GetExifProfile();
        var hasLocation = exif is not null
            && (exif.GetValue(ExifTag.GPSLatitude) is not null
                || exif.GetValue(ExifTag.GPSLongitude) is not null
                || exif.GetValue(ExifTag.GPSVersionID) is not null);

        // A phone that writes no EXIF GPS may still write the position into its XMP packet, so the packet is read
        // for one too. Every rendition is stripped either way; what this decides is whether the recorded fact about
        // the original is true.
        if (!hasLocation && image.GetXmpProfile()?.ToByteArray() is { } xmp)
        {
            var text = System.Text.Encoding.UTF8.GetString(xmp);
            hasLocation = text.Contains("GPSLatitude", StringComparison.OrdinalIgnoreCase)
                || text.Contains("GPSLongitude", StringComparison.OrdinalIgnoreCase)
                || text.Contains("exif:GPS", StringComparison.OrdinalIgnoreCase);
        }

        var hasDevice = exif is not null
            || image.GetProfile("xmp") is not null
            || image.GetProfile("iptc") is not null
            || image.GetProfile("8bim") is not null
            || image.GetProfile("icc") is not null;

        return new MetadataFindings(hasLocation, hasDevice);
    }

    /// <summary>
    /// The widths to write: every configured one the original can fill, plus the original's own width when it is
    /// narrower than the widest configured size, so a 1:1 rendition always exists. Narrowest first.
    /// </summary>
    internal static IReadOnlyList<int> WidthsFor(int sourceWidth, MediaOptions settings)
    {
        var widths = settings.RenditionWidths.Where(width => width < sourceWidth).ToList();

        if (sourceWidth <= settings.RenditionWidths.Max())
        {
            widths.Add(sourceWidth);
        }
        else
        {
            widths.Add(settings.RenditionWidths.Max());
        }

        return [.. widths.Distinct().Order()];
    }

    private static MagickImage Read(ReadOnlyMemory<byte> bytes)
    {
        try
        {
            return new MagickImage(bytes.Span);
        }
        catch (MagickException exception)
        {
            // A resource limit reached while decoding arrives as a MagickException too, which is right: a file this
            // decoder will not read is the file's problem, and retrying it would spend the same memory again.
            throw new UndecodableImageException("The stored original could not be decoded.", exception);
        }
        catch (OutOfMemoryException exception)
        {
            throw new UndecodableImageException("The stored original could not be decoded within its limits.", exception);
        }
    }

    private static int QualityOf(string format, MediaOptions settings) => format switch
    {
        ImageFormats.Avif => settings.AvifQuality,
        ImageFormats.WebP => settings.WebPQuality,
        ImageFormats.Jpeg => settings.JpegQuality,
        _ => throw new ArgumentOutOfRangeException(nameof(format), format, "Not a rendition format."),
    };

    private static MagickFormat MagickFormatOf(string format) => format switch
    {
        ImageFormats.Avif => MagickFormat.Avif,
        ImageFormats.WebP => MagickFormat.WebP,
        ImageFormats.Jpeg => MagickFormat.Jpeg,
        _ => throw new ArgumentOutOfRangeException(nameof(format), format, "Not a rendition format."),
    };
}
