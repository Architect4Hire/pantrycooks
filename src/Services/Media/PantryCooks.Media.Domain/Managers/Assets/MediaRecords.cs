namespace PantryCooks.Media.Domain.Managers.Assets;

/// <summary>
/// An inspected, scanned upload, ready to be stored: everything the pipeline knows about the bytes before a row
/// exists. Built by Business from the inspection and the scan, never from the request.
/// </summary>
/// <param name="AssetId">The id the asset will have, chosen by the server.</param>
/// <param name="VersionId">The id the stored original will have.</param>
/// <param name="Format">What the inspector found, not what the request claimed.</param>
/// <param name="MediaType">The media type of <paramref name="Format"/>.</param>
/// <param name="Width">From the picture's own header.</param>
/// <param name="Height">From the picture's own header.</param>
/// <param name="ByteSize">The bytes actually read.</param>
/// <param name="Checksum">SHA-256, lower-case hex.</param>
/// <param name="ScannedBy">The engine and signature version that passed it.</param>
/// <param name="ObjectKey">Where the original goes, from <c>ObjectKeyGrammar</c>.</param>
internal sealed record StoredUpload(
    Guid AssetId,
    Guid VersionId,
    string Format,
    string MediaType,
    int Width,
    int Height,
    long ByteSize,
    string Checksum,
    string ScannedBy,
    string ObjectKey);

/// <summary>One asset, its current version and that version's renditions, as a repository reads them.</summary>
/// <param name="Id">The asset.</param>
/// <param name="OwnerAccountId">Whose it is.</param>
/// <param name="Purpose">What it was uploaded for.</param>
/// <param name="Status">Where it is in the pipeline.</param>
/// <param name="Version">The concurrency token.</param>
/// <param name="AltText">The uploader's words, or null.</param>
/// <param name="RightsHolder">Who holds the copyright, or null.</param>
/// <param name="Attribution">The credit line, or null.</param>
/// <param name="Width">The original's width.</param>
/// <param name="Height">The original's height.</param>
/// <param name="RejectionReason">Why it was refused, or null.</param>
/// <param name="CreatedAt">When it was uploaded.</param>
/// <param name="ReadyAt">When its renditions were written, or null.</param>
/// <param name="Renditions">Its current version's renditions, narrowest first.</param>
internal sealed record AssetRecord(
    Guid Id,
    Guid OwnerAccountId,
    string Purpose,
    string Status,
    int Version,
    string? AltText,
    string? RightsHolder,
    string? Attribution,
    int Width,
    int Height,
    string? RejectionReason,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ReadyAt,
    IReadOnlyList<RenditionRecord> Renditions);

/// <summary>One rendition as a repository reads it.</summary>
internal sealed record RenditionRecord(Guid Id, string Format, string MediaType, int Width, int Height, long ByteSize);

/// <summary>
/// What the worker needs to render one version: the ids it was told, the key to read, and the original's own
/// dimensions, so no width above them is written — plus the words the asset carries, which go into
/// <c>Media.MediaReady.v1</c> when the renditions are written (RP.1.2).
/// </summary>
internal sealed record RenderTarget(
    Guid AssetId,
    Guid VersionId,
    Guid OwnerAccountId,
    string Status,
    string Purpose,
    string? AltText,
    string? RightsHolder,
    string? Attribution,
    string ObjectKey,
    string Format,
    int Width,
    int Height,
    IReadOnlyList<string> ExistingRenditionKeys);

/// <summary>One rendition the renderer produced, before it is stored.</summary>
/// <param name="Format">One of <c>ImageFormats.Renditions</c>.</param>
/// <param name="Width">Its width.</param>
/// <param name="Height">Its height, from scaling the original.</param>
/// <param name="Bytes">The encoded file, carrying no metadata.</param>
internal sealed record RenderedImage(string Format, int Width, int Height, byte[] Bytes);

/// <summary>What one rendition became once stored: the row to write.</summary>
internal sealed record RenditionToWrite(
    Guid Id, string Format, string MediaType, int Width, int Height, long ByteSize, string ObjectKey);

/// <summary>What the original held that a rendition must not: enough to record, never enough to publish.</summary>
/// <param name="HasLocation">A GPS position or another location tag.</param>
/// <param name="HasDeviceMetadata">Any camera, device or editing metadata at all.</param>
internal sealed record MetadataFindings(bool HasLocation, bool HasDeviceMetadata);
