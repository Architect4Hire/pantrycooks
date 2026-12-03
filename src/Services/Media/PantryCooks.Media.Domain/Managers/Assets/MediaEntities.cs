using PantryCooks.Media.Domain.Managers.FileInspection;

namespace PantryCooks.Media.Domain.Managers.Assets;

/// <summary>What an asset is (<c>.claude/rules/media.md</c>, "Asset types").</summary>
public static class MediaSourceTypes
{
    /// <summary>A person's own upload, immutable. The only kind RP.1.1 makes.</summary>
    public const string Original = "original";

    /// <summary>Obtained through an integration, with its source and rights recorded. Arrives with URL import (BR-05).</summary>
    public const string Imported = "imported";

    /// <summary>A crop or other edit a person made of another asset. Arrives with the cropping prompt.</summary>
    public const string Derived = "derived";

    /// <summary>Generated, with its model and template recorded. Arrives with the AI media prompt.</summary>
    public const string AiGenerated = "ai-generated";

    public static IReadOnlyList<string> All { get; } = [Original, Imported, Derived, AiGenerated];
}

/// <summary>
/// What an asset was uploaded for. It decides nothing about the bytes; it is what a later prompt's moderation and
/// retention rules act on, and what tells a recipe photo from a profile picture in Media's own tables.
/// </summary>
public static class MediaPurposes
{
    public const string RecipePhoto = "recipe-photo";

    public const string ReviewPhoto = "review-photo";

    public const string ProfilePhoto = "profile-photo";

    public static IReadOnlyList<string> All { get; } = [RecipePhoto, ReviewPhoto, ProfilePhoto];
}

/// <summary>Where an asset is in the pipeline. Nothing but <see cref="Ready"/> is ever shown to anyone else.</summary>
public static class MediaAssetStatuses
{
    /// <summary>Inspected, scanned clean and stored. Its renditions have been asked for and not yet written.</summary>
    public const string Scanned = "scanned";

    /// <summary>The worker has it.</summary>
    public const string Processing = "processing";

    /// <summary>Stripped and rendered. Only now may anyone else be shown it.</summary>
    public const string Ready = "ready";

    /// <summary>Refused for good: the reason is on the asset, and the owner is told.</summary>
    public const string Rejected = "rejected";

    public static IReadOnlyList<string> All { get; } = [Scanned, Processing, Ready, Rejected];
}

/// <summary>Why an asset was rejected. Stable: the owner's page shows a sentence for each.</summary>
public static class MediaRejectionReasons
{
    /// <summary>The stored bytes could not be decoded by the renderer, though they walked as a picture.</summary>
    public const string Undecodable = "undecodable";

    /// <summary>The original is no longer in storage: nothing can be made from it.</summary>
    public const string OriginalMissing = "original-missing";

    public static IReadOnlyList<string> All { get; } = [Undecodable, OriginalMissing];
}

/// <summary>
/// One picture in PantryCooks: who it belongs to, what it is for, where it is in the pipeline, and the words a page
/// needs about it. The bytes are not here — they are in private object storage, keyed from the ids of this row and
/// its versions (<c>Managers/Storage/ObjectKeyGrammar</c>).
/// </summary>
/// <remarks>
/// Published content rather than account-owned (<c>.claude/rules/tenancy.md</c>, "Data zones"): a ready rendition is
/// what a public recipe page shows, so the row carries its author rather than a query filter that would hide it from
/// every anonymous read. Reads go through repositories that filter on the owner, for an owner's view, or on
/// <see cref="MediaAssetStatuses.Ready"/>, for anyone's.
/// </remarks>
public sealed class MediaAsset
{
    public Guid Id { get; set; }

    /// <summary>
    /// The account that uploaded it, from the session and never from a request. Editorial ownership — an asset a
    /// publication holds rather than a person — arrives with Editorial (RP.4.1) and is a column added then.
    /// </summary>
    public Guid OwnerAccountId { get; set; }

    /// <summary>One of <see cref="MediaPurposes"/>.</summary>
    public string Purpose { get; set; } = MediaPurposes.RecipePhoto;

    /// <summary>One of <see cref="MediaSourceTypes"/>.</summary>
    public string SourceType { get; set; } = MediaSourceTypes.Original;

    /// <summary>One of <see cref="MediaAssetStatuses"/>.</summary>
    public string Status { get; set; } = MediaAssetStatuses.Scanned;

    /// <summary>One of <see cref="MediaRejectionReasons"/> when <see cref="Status"/> is rejected.</summary>
    public string? RejectionReason { get; set; }

    /// <summary>
    /// What is visible in the picture, in the uploader's own words. Never written from a file name, a recipe title or
    /// anything else the system has not looked at (<c>.claude/rules/media.md</c>).
    /// </summary>
    public string? AltText { get; set; }

    /// <summary>Who holds the copyright, when the uploader said so.</summary>
    public string? RightsHolder { get; set; }

    /// <summary>The credit line to show beside the picture, when there is one.</summary>
    public string? Attribution { get; set; }

    /// <summary>The asset this one was derived from, for a crop or a conversion. Null for an upload.</summary>
    public Guid? ParentAssetId { get; set; }

    /// <summary>The version the pipeline last finished, which a page is shown.</summary>
    public Guid? CurrentVersionId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>When the renditions were written, so the asset became readable by anyone.</summary>
    public DateTimeOffset? ReadyAt { get; set; }

    /// <summary>The optimistic-concurrency token every change names (<c>.claude/rules/api-contract.md</c>).</summary>
    public int Version { get; set; }

    public ICollection<MediaAssetVersion> Versions { get; } = [];
}

/// <summary>
/// The bytes of one asset as they were uploaded: immutable, private, scanned, and never served to anyone. A second
/// upload for the same asset is a second version; the first is kept, because an original is not overwritten.
/// </summary>
public sealed class MediaAssetVersion
{
    public Guid Id { get; set; }

    public Guid AssetId { get; set; }

    /// <summary>1 for the first upload, then up by one. Unique within the asset.</summary>
    public int Number { get; set; }

    /// <summary>The key the original is stored under, from <c>ObjectKeyGrammar</c> alone.</summary>
    public string ObjectKey { get; set; } = string.Empty;

    /// <summary>The format the inspector found in the bytes, never the one the request claimed.</summary>
    public string Format { get; set; } = string.Empty;

    public string MediaType { get; set; } = string.Empty;

    public long ByteSize { get; set; }

    public int Width { get; set; }

    public int Height { get; set; }

    /// <summary>SHA-256 of the exact bytes, lower-case hex: what makes a repeated upload the same version.</summary>
    public string Checksum { get; set; } = string.Empty;

    /// <summary>
    /// Whether the original holds a GPS position or another location tag. Recorded because it is a fact about the
    /// file worth knowing, and never published: a rendition carries no metadata at all
    /// (<c>.claude/rules/media.md</c>).
    /// </summary>
    public bool ContainsLocationMetadata { get; set; }

    /// <summary>Whether the original held any camera or device metadata, location or not.</summary>
    public bool ContainsDeviceMetadata { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>When the scan passed. Never null: bytes are not written before they are scanned.</summary>
    public DateTimeOffset ScannedAt { get; set; }

    /// <summary>The engine and signature version that passed it, for an audit of what "clean" meant that day.</summary>
    public string ScannedBy { get; set; } = string.Empty;

    /// <summary>When the renditions of this version were written.</summary>
    public DateTimeOffset? RenderedAt { get; set; }

    public ICollection<MediaRendition> Renditions { get; } = [];
}

/// <summary>
/// One responsive rendition: a width of a format of one version, stripped of every piece of metadata. This is what
/// a page is served, and the only bytes of an asset anybody but its owner ever receives.
/// </summary>
public sealed class MediaRendition
{
    public Guid Id { get; set; }

    public Guid AssetVersionId { get; set; }

    /// <summary>Denormalised from the version so a rendition is served and authorised in one read.</summary>
    public Guid AssetId { get; set; }

    /// <summary>One of <see cref="ImageFormats.Renditions"/>.</summary>
    public string Format { get; set; } = string.Empty;

    public string MediaType { get; set; } = string.Empty;

    /// <summary>The width descriptor a page writes in its <c>srcset</c>.</summary>
    public int Width { get; set; }

    /// <summary>Written out so a page can reserve the space before the bytes arrive (NF-06).</summary>
    public int Height { get; set; }

    public long ByteSize { get; set; }

    public string ObjectKey { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>
/// That an account's pictures have been erased (PC-53). Written when Identity's <c>AccountDeletionRequested</c>
/// arrives, kept afterwards, and read by every path that would write something of that account's.
/// </summary>
/// <remarks>
/// <para>
/// Without it, an erasure races the requests already in flight. A session stays valid until the gateway revalidates
/// it, so an upload can be authorised before the deletion and commit after it: its row would survive, Identity would
/// already have been told Media was finished, and nothing would ever list that asset again. The scan alone may take
/// thirty seconds, and a render takes longer.
/// </para>
/// <para>
/// So this row is the answer to "may anything of this account still be written?", and it is never removed. An
/// account id is never reused, so a tombstone cannot wrongly refuse a later account.
/// </para>
/// <para>
/// It holds the opaque account id and an instant: nothing about the person, and nothing about the pictures.
/// </para>
/// </remarks>
public sealed class MediaAccountErasure
{
    public Guid AccountId { get; set; }

    public DateTimeOffset ErasedAt { get; set; }
}
