using System.Globalization;
using PantryCooks.BuildingBlocks.Messages;

namespace PantryCooks.Media.Contracts;

/// <summary>The Media service's names, as the rest of the platform refers to it.</summary>
public static class MediaService
{
    /// <summary>Its token audience, schema, topic prefix and Aspire resource prefix.</summary>
    public const string Name = "media";

    /// <summary>The queue it accepts commands on (<c>.claude/rules/messaging.md</c>, "Topology").</summary>
    public const string RequestQueue = "media-requests";
}

/// <summary>
/// Render one stored upload: strip its metadata and write the responsive renditions (RP.1.1). Sent to
/// <see cref="MediaService.RequestQueue"/> from the upload's own transaction, so the work survives the request that
/// asked for it, and handled by <c>PantryCooks.Media.Worker</c> exactly once.
/// </summary>
/// <remarks>
/// It carries ids only. The bytes stay in private object storage, where the worker reads them from through Media's
/// own gateway; nothing of the picture travels on the bus.
/// </remarks>
/// <param name="AssetId">The asset.</param>
/// <param name="AssetVersionId">The stored version to render: the original the upload wrote.</param>
/// <param name="AccountId">The account the asset belongs to, revalidated by the handler before anything is read.</param>
[IntegrationCommand("Media.ProcessAsset", 1, MediaService.RequestQueue)]
public sealed record ProcessAssetV1(Guid AssetId, Guid AssetVersionId, string AccountId)
    : IIntegrationCommand, IAccountMessage;

/// <summary>
/// Media has erased everything it held about an account, bytes included (<c>.claude/rules/tenancy.md</c>,
/// "Ownership across services"). Identity's answer to its own <c>AccountDeletionRequested</c>, which completes the
/// deletion once every participating service has answered (PC-53).
/// </summary>
/// <param name="AccountId">The account that was erased.</param>
/// <param name="ErasedAt">When Media finished erasing it.</param>
[IntegrationEvent("Media.AccountDataErased", 1)]
public sealed record AccountDataErasedV1(string AccountId, DateTimeOffset ErasedAt)
    : IIntegrationEvent, IAccountMessage;

/// <summary>
/// What an asset was uploaded for. It decides nothing about the bytes; it is what a later prompt's moderation and
/// retention rules act on, and what tells a recipe photograph from a profile picture.
/// </summary>
/// <remarks>
/// In Media's Contracts because <c>Media.MediaReady.v1</c> carries it: a consumer that keeps a projection of ready
/// pictures decides from it which ones it may show (Recipes shows a <see cref="RecipePhoto"/>, RP.1.2), so the
/// values are published vocabulary rather than Media's private codes.
/// </remarks>
public static class MediaPurposes
{
    public const string RecipePhoto = "recipe-photo";

    public const string ReviewPhoto = "review-photo";

    public const string ProfilePhoto = "profile-photo";

    public static IReadOnlyList<string> All { get; } = [RecipePhoto, ReviewPhoto, ProfilePhoto];
}

/// <summary>
/// Where Media serves a rendition's bytes from. Declared here, in Media's Contracts, because a consumer that holds
/// rendition ids has to build the same URL Media's own responses carry, and a second copy of the path in another
/// service is a copy that drifts.
/// </summary>
/// <remarks>
/// A relative path, so the host is whoever served the page — the gateway in a local run, the CDN in front of it in
/// a deployment.
/// </remarks>
public static class MediaRoutes
{
    /// <summary>The route prefix one rendition's bytes are served under.</summary>
    public const string RenditionRoute = "/api/v1/media/renditions/";

    /// <summary>Where <paramref name="renditionId"/> is fetched from.</summary>
    public static string RenditionUrl(Guid renditionId) =>
        RenditionRoute + renditionId.ToString("N", CultureInfo.InvariantCulture);
}

/// <summary>
/// One responsive rendition, as <see cref="MediaReadyV1"/> names it: a width of a format of the version that was
/// rendered, carrying no metadata at all.
/// </summary>
/// <param name="Id">The rendition, whose bytes are at <see cref="MediaRoutes.RenditionUrl"/>.</param>
/// <param name="Format">One of <c>avif</c>, <c>webp</c>, <c>jpeg</c>.</param>
/// <param name="MediaType">The <c>type</c> of the <c>&lt;source&gt;</c> it belongs in.</param>
/// <param name="Width">Its width in pixels: the <c>srcset</c> width descriptor.</param>
/// <param name="Height">Its height, so a page reserves the space before the bytes arrive (NF-06).</param>
/// <param name="ByteSize">How large it is.</param>
public sealed record MediaRenditionV1(
    Guid Id, string Format, string MediaType, int Width, int Height, long ByteSize);

/// <summary>
/// A picture has been stripped and rendered, so anyone may be shown it (RP.1.1, RP.1.2). Published when the worker
/// finishes a version, in the same transaction as the renditions it wrote.
/// </summary>
/// <remarks>
/// <para>
/// It carries the facts a page needs to write a <c>&lt;picture&gt;</c> — the intrinsic size, the words beside it,
/// and every rendition with its width — so a consumer renders the picture from its own projection and does not call
/// Media on the render path (<c>.claude/rules/services.md</c>, "Communication"). No byte of the picture travels on
/// the bus, and nothing here is private: every field is already what Media serves anonymously once the asset is
/// ready.
/// </para>
/// <para>
/// The owner's account id travels in the envelope (<see cref="IAccountMessage"/>) rather than as something a
/// consumer is expected to keep: it is there so a service that does hold account data can act on a deletion.
/// </para>
/// </remarks>
/// <param name="AssetId">The asset.</param>
/// <param name="AssetVersionId">The version that was rendered: the asset's current one.</param>
/// <param name="AccountId">The account the picture belongs to.</param>
/// <param name="Purpose">What it was uploaded for: <c>recipe-photo</c>, <c>review-photo</c>, <c>profile-photo</c>.</param>
/// <param name="Width">The oriented original's width, which a page lays out against.</param>
/// <param name="Height">The oriented original's height.</param>
/// <param name="AltText">What is visible in it, in the uploader's own words, or null when they said nothing.</param>
/// <param name="RightsHolder">Who holds the copyright, or null.</param>
/// <param name="Attribution">The credit line to show beside it, or null.</param>
/// <param name="ReadyAt">When the renditions were written.</param>
/// <param name="Renditions">Every rendition of this version, narrowest first.</param>
[IntegrationEvent("Media.MediaReady", 1)]
public sealed record MediaReadyV1(
    Guid AssetId,
    Guid AssetVersionId,
    string AccountId,
    string Purpose,
    int Width,
    int Height,
    string? AltText,
    string? RightsHolder,
    string? Attribution,
    DateTimeOffset ReadyAt,
    IReadOnlyList<MediaRenditionV1> Renditions) : IIntegrationEvent, IAccountMessage;
