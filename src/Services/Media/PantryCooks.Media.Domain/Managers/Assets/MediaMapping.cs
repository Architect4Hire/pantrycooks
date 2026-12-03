using System.Globalization;
using PantryCooks.Media.Contracts;
using PantryCooks.Media.Domain.Managers.FileInspection;

namespace PantryCooks.Media.Domain.Managers.Assets;

/// <summary>
/// One asset as a caller is told about it. The <c>srcset</c> is written here, on the server: a page renders the
/// server's figures and computes none of its own (<c>.claude/rules/frontend.md</c>).
/// </summary>
internal static class MediaMapping
{
    /// <summary>
    /// Where a rendition is fetched from: <c>MediaRoutes</c> in Media's own Contracts, which is also what a
    /// consumer of <c>Media.MediaReady.v1</c> builds its URLs with, so there is one copy of the path.
    /// </summary>
    internal const string RenditionRoute = MediaRoutes.RenditionRoute;

    public static MediaAssetServiceModel ToServiceModel(AssetRecord asset) => new(
        asset.Id,
        asset.Purpose,
        asset.Status,
        asset.Version,
        asset.AltText,
        asset.RightsHolder,
        asset.Attribution,
        asset.Width,
        asset.Height,
        Sources(asset.Renditions),
        asset.RejectionReason,
        asset.CreatedAt,
        asset.ReadyAt);

    public static string UrlOf(Guid renditionId) => MediaRoutes.RenditionUrl(renditionId);

    /// <summary>
    /// One source per format, in <see cref="ImageFormats.Renditions"/> order — AVIF first, JPEG last — so a
    /// <c>&lt;picture&gt;</c> written in that order offers each browser the best it reads. A format with no
    /// renditions is left out rather than offered empty.
    /// </summary>
    private static IReadOnlyList<MediaSourceServiceModel> Sources(IReadOnlyList<RenditionRecord> renditions)
    {
        var sources = new List<MediaSourceServiceModel>();

        foreach (var format in ImageFormats.Renditions)
        {
            var ofFormat = renditions
                .Where(rendition => rendition.Format == format)
                .OrderBy(rendition => rendition.Width)
                .Select(rendition => new MediaRenditionServiceModel(
                    rendition.Id, UrlOf(rendition.Id), rendition.Width, rendition.Height, rendition.ByteSize))
                .ToList();

            if (ofFormat.Count == 0)
            {
                continue;
            }

            // Each URL with its width descriptor, narrowest first: the attribute value a page writes verbatim.
            var srcset = string.Join(
                ", ",
                ofFormat.Select(rendition => $"{rendition.Url} {rendition.Width.ToString(CultureInfo.InvariantCulture)}w"));

            sources.Add(new MediaSourceServiceModel(format, ImageFormats.MediaTypeOf(format), srcset, ofFormat));
        }

        return sources;
    }
}
