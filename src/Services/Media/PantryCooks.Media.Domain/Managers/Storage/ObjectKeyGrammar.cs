using System.Text.RegularExpressions;
using PantryCooks.Media.Domain.Managers.FileInspection;

namespace PantryCooks.Media.Domain.Managers.Storage;

/// <summary>
/// Every object key Media uses, built here and nowhere else (<c>.claude/rules/media.md</c>). A key is made from
/// server identifiers only — the asset's id, the version's id, the rendition's format and width — so no part of a
/// key ever comes from a file name, a caller's header or a model's answer.
/// </summary>
/// <remarks>
/// <para>
/// The store refuses a key this grammar did not produce (<see cref="IsWellFormed"/>), which is what makes the rule
/// enforceable rather than a convention: a path built by string concatenation somewhere else cannot be written, so
/// <c>../</c>, a leading slash, a caller's name and a very long name are all impossible rather than merely unlikely.
/// </para>
/// <para>
/// The two containers are separate because they are governed differently: an original is never served to anyone and
/// keeps its camera metadata, and a rendition is what a public page shows and carries none.
/// </para>
/// </remarks>
public static partial class ObjectKeyGrammar
{
    /// <summary>Originals: private, immutable, never served, metadata intact.</summary>
    public const string OriginalsContainer = "media-originals";

    /// <summary>Renditions: what a page is shown, stripped of metadata, served through Media behind the CDN.</summary>
    public const string RenditionsContainer = "media-renditions";

    public static IReadOnlyList<string> Containers { get; } = [OriginalsContainer, RenditionsContainer];

    /// <summary>
    /// The original of one version of one asset. The first two hex characters of the asset id are a prefix, so a
    /// store that lists or shards by prefix spreads evenly rather than by upload order.
    /// </summary>
    public static string Original(Guid assetId, Guid assetVersionId, string format) =>
        $"{Shard(assetId)}/{Key(assetId)}/{Key(assetVersionId)}/original.{Extension(format)}";

    /// <summary>One rendition: a width of a format of one version.</summary>
    public static string Rendition(Guid assetId, Guid assetVersionId, string format, int width) =>
        $"{Shard(assetId)}/{Key(assetId)}/{Key(assetVersionId)}/{width.ToString(System.Globalization.CultureInfo.InvariantCulture)}.{Extension(format)}";

    /// <summary>Every key of one asset, for an erasure or a deletion: the prefix they all share.</summary>
    public static string AssetPrefix(Guid assetId) => $"{Shard(assetId)}/{Key(assetId)}/";

    /// <summary>Whether a key is one this grammar produces. The store checks it before every read and write.</summary>
    public static bool IsWellFormed(string? key) => key is not null && KeyPattern().IsMatch(key);

    /// <summary>Whether a prefix is one <see cref="AssetPrefix"/> produced: one asset's own objects and no others.</summary>
    public static bool IsWellFormedAssetPrefix(string? keyPrefix) =>
        keyPrefix is not null && AssetPrefixPattern().IsMatch(keyPrefix);

    /// <summary>Whether a container is one Media owns. Another service's bytes are not Media's to touch.</summary>
    public static bool IsOwnContainer(string? container) =>
        container is not null && Containers.Contains(container, StringComparer.Ordinal);

    private static string Key(Guid id) => id.ToString("N", System.Globalization.CultureInfo.InvariantCulture);

    private static string Shard(Guid id) => Key(id)[..2];

    /// <summary>The extension a format is stored under: fixed, so a key never carries an uploaded file's name.</summary>
    private static string Extension(string format) => format switch
    {
        ImageFormats.Png => "png",
        ImageFormats.Jpeg => "jpg",
        ImageFormats.WebP => "webp",
        ImageFormats.Gif => "gif",
        ImageFormats.Avif => "avif",
        _ => throw new ArgumentOutOfRangeException(nameof(format), format, "Not a format Media stores."),
    };

    /// <summary>
    /// Two hex characters, two 32-character hex ids, and either <c>original</c> or a width, with one of the five
    /// extensions. Anchored with <c>\A</c> and <c>\z</c> rather than <c>^</c> and <c>$</c>, because <c>$</c> also
    /// matches before a trailing newline — so nothing at all may be appended or prepended.
    /// </summary>
    [GeneratedRegex(
        "\\A[0-9a-f]{2}/[0-9a-f]{32}/[0-9a-f]{32}/(original|[1-9][0-9]{0,4})\\.(png|jpg|webp|gif|avif)\\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex KeyPattern();

    /// <summary>The shard and the asset id, ending in the separator, so it cannot reach a sibling asset.</summary>
    [GeneratedRegex("\\A[0-9a-f]{2}/[0-9a-f]{32}/\\z", RegexOptions.CultureInvariant)]
    private static partial Regex AssetPrefixPattern();
}
