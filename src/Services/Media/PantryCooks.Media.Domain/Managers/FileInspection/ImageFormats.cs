namespace PantryCooks.Media.Domain.Managers.FileInspection;

/// <summary>
/// The picture formats PantryCooks accepts from people, and the ones it writes. A format is here only when
/// <see cref="ImageFileInspector"/> can walk it end to end: an upload nobody can read completely is not accepted
/// on the strength of its first eight bytes.
/// </summary>
public static class ImageFormats
{
    public const string Png = "png";

    public const string Jpeg = "jpeg";

    public const string WebP = "webp";

    public const string Gif = "gif";

    /// <summary>Written, never accepted: no inspector walks AVIF, and nobody uploads one here.</summary>
    public const string Avif = "avif";

    /// <summary>What an upload may be.</summary>
    public static IReadOnlyList<string> Accepted { get; } = [Png, Jpeg, WebP, Gif];

    /// <summary>What renditions are written in, widest support last (<c>.claude/rules/media.md</c>).</summary>
    public static IReadOnlyList<string> Renditions { get; } = [Avif, WebP, Jpeg];

    private static readonly Dictionary<string, string> MediaTypes = new(StringComparer.Ordinal)
    {
        [Png] = "image/png",
        [Jpeg] = "image/jpeg",
        [WebP] = "image/webp",
        [Gif] = "image/gif",
        [Avif] = "image/avif",
    };

    /// <summary>The media type a format is served as.</summary>
    public static string MediaTypeOf(string format) => MediaTypes[format];

    /// <summary>The format a media type names, or null for one PantryCooks does not accept.</summary>
    public static string? FormatOf(string? mediaType)
    {
        if (string.IsNullOrWhiteSpace(mediaType))
        {
            return null;
        }

        // A browser sends `image/jpeg; charset=…` now and then, and `image/pjpeg` from older Windows.
        var type = mediaType.Split(';')[0].Trim().ToLowerInvariant();
        return type switch
        {
            "image/png" => Png,
            "image/jpeg" or "image/pjpeg" or "image/jpg" => Jpeg,
            "image/webp" => WebP,
            "image/gif" => Gif,
            _ => null,
        };
    }
}
