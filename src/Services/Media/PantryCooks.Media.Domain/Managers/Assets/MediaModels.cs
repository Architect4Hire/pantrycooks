namespace PantryCooks.Media.Domain.Managers.Assets;

/// <summary>
/// What an upload says about itself. The bytes travel beside it as <see cref="UploadContent"/>, so nothing of
/// ASP.NET's form handling reaches the domain.
/// </summary>
/// <param name="Purpose">One of <see cref="MediaPurposes"/>: what the picture is for.</param>
/// <param name="AltText">
/// What is visible in it, in the uploader's words. Never filled in from a file name or a recipe title: the system
/// has not looked at the pixels (<c>.claude/rules/media.md</c>).
/// </param>
/// <param name="RightsHolder">Who holds the copyright, when the uploader says so.</param>
/// <param name="Attribution">The credit line to show beside it.</param>
public sealed record UploadMediaViewModel(string? Purpose, string? AltText, string? RightsHolder, string? Attribution);

/// <summary>
/// The bytes of an upload, as the controller took them from the request: a stream nobody has measured and the type
/// the caller claimed. Neither is trusted — the stream is read by <c>BoundedCopy</c> and the type is checked against
/// what the inspector finds.
/// </summary>
/// <param name="Bytes">The request's own stream. Read once.</param>
/// <param name="DeclaredMediaType">What the request said the bytes are, or null.</param>
/// <param name="DeclaredLength">What the request said the length is, or null. A claim, not a measurement.</param>
public sealed record UploadContent(Stream Bytes, string? DeclaredMediaType, long? DeclaredLength);

/// <summary>One rendition a page may ask for.</summary>
/// <param name="Id">Its id, which its URL is built from.</param>
/// <param name="Url">Where to fetch it, relative to the gateway.</param>
/// <param name="Width">Its width in pixels: the <c>srcset</c> width descriptor.</param>
/// <param name="Height">Its height, so the page reserves the space before the bytes arrive.</param>
/// <param name="ByteSize">How large it is.</param>
public sealed record MediaRenditionServiceModel(Guid Id, string Url, int Width, int Height, long ByteSize);

/// <summary>
/// Every rendition of one format, with the <c>srcset</c> attribute value a page writes verbatim. The browser does no
/// arithmetic: the widths, the heights and the string are all the server's (<c>.claude/rules/frontend.md</c>).
/// </summary>
/// <param name="Format">One of <see cref="FileInspection.ImageFormats.Renditions"/>.</param>
/// <param name="MediaType">The <c>type</c> of the <c>&lt;source&gt;</c>.</param>
/// <param name="Srcset">The attribute value: each URL and its width descriptor, narrowest first.</param>
/// <param name="Renditions">The same set, structured, for a client that composes its own markup.</param>
public sealed record MediaSourceServiceModel(
    string Format, string MediaType, string Srcset, IReadOnlyList<MediaRenditionServiceModel> Renditions);

/// <summary>
/// One asset as a caller is told about it. An owner sees it in any state; anyone else sees it only once it is
/// <see cref="MediaAssetStatuses.Ready"/> — and then with the same fields, because every one of them is meant to be
/// shown beside the picture: the description a screen reader says, and the credit the photographer is owed. Nothing
/// here is the owner's private bookkeeping, and nothing here names the account.
/// </summary>
/// <param name="Id">The asset.</param>
/// <param name="Purpose">What it was uploaded for.</param>
/// <param name="Status">Where it is in the pipeline.</param>
/// <param name="Version">The version to name on the next change to it.</param>
/// <param name="AltText">What is visible in it, or null when the uploader said nothing.</param>
/// <param name="RightsHolder">Who holds the copyright, or null.</param>
/// <param name="Attribution">The credit line, or null.</param>
/// <param name="Width">The original's width: the intrinsic size a page lays out against.</param>
/// <param name="Height">The original's height.</param>
/// <param name="Sources">
/// The renditions, grouped by format, widest browser support last, so a <c>&lt;picture&gt;</c> is written in order.
/// Empty until the asset is ready.
/// </param>
/// <param name="RejectionReason">Why it was refused, or null. One of <see cref="MediaRejectionReasons"/>.</param>
/// <param name="CreatedAt">When it was uploaded.</param>
/// <param name="ReadyAt">When its renditions were written, or null.</param>
public sealed record MediaAssetServiceModel(
    Guid Id,
    string Purpose,
    string Status,
    int Version,
    string? AltText,
    string? RightsHolder,
    string? Attribution,
    int Width,
    int Height,
    IReadOnlyList<MediaSourceServiceModel> Sources,
    string? RejectionReason,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ReadyAt);

/// <summary>Media's stable error codes (<c>.claude/rules/api-contract.md</c>, "Shapes").</summary>
public static class MediaErrorCodes
{
    /// <summary>No file, an unknown purpose, or words longer than the columns that hold them.</summary>
    public const string UploadInvalid = "media.upload.invalid";

    /// <summary>
    /// The bytes kept coming past <c>Media:MaxUploadBytes</c>. Nothing was kept, because a part of a file is not a
    /// smaller file.
    /// </summary>
    public const string UploadTooLarge = "media.upload.too_large.payload_too_large";

    /// <summary>
    /// The bytes are not a picture PantryCooks can read all the way through. The <c>imageRejection</c> extension says
    /// which rule they broke (<see cref="FileInspection.ImageRejections"/>), which is the one thing a person can act
    /// on; it says nothing about what else was in the file.
    /// </summary>
    public const string UploadUnreadable = "media.upload.unreadable";

    /// <summary>The picture is larger or smaller than Media will keep. The limits are in the message.</summary>
    public const string UploadDimensions = "media.upload.dimensions";

    /// <summary>The scanner found something. Nothing was written, and no byte of it reached storage.</summary>
    public const string UploadInfected = "media.upload.infected.unprocessable";

    /// <summary>
    /// No scanner answered, so nothing could be stored: nothing is public before its scan
    /// (<c>.claude/rules/media.md</c>). Nothing was written; the same upload may succeed later.
    /// </summary>
    public const string ScanUnavailable = "media.upload.scan_unavailable.unavailable";

    /// <summary>Object storage did not answer. Nothing was written.</summary>
    public const string StorageUnavailable = "media.storage.unavailable";

    /// <summary>No asset with that id, or none this caller may see. The same answer either way.</summary>
    public const string AssetNotFound = "media.asset.not_found";

    /// <summary>No rendition with that id, or its asset is not ready. The same answer either way.</summary>
    public const string RenditionNotFound = "media.rendition.not_found";
}

/// <summary>The extension <see cref="MediaErrorCodes.UploadUnreadable"/> carries.</summary>
public static class MediaProblemExtensions
{
    public const string ImageRejection = "imageRejection";
}
