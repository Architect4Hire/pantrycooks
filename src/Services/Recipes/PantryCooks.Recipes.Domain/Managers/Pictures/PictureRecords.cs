using PantryCooks.Media.Contracts;

namespace PantryCooks.Recipes.Domain.Managers.Pictures;

/// <summary>One projected picture as a repository reads it, with its renditions narrowest first.</summary>
/// <param name="AssetId">Media's asset id.</param>
/// <param name="Width">The intrinsic width.</param>
/// <param name="Height">The intrinsic height.</param>
/// <param name="AltText">The uploader's words, or null.</param>
/// <param name="RightsHolder">Who holds the copyright, or null.</param>
/// <param name="Attribution">The credit line, or null.</param>
/// <param name="Renditions">Its renditions.</param>
internal sealed record PictureRecord(
    Guid AssetId,
    int Width,
    int Height,
    string? AltText,
    string? RightsHolder,
    string? Attribution,
    IReadOnlyList<RenditionRecord> Renditions);

/// <summary>One rendition as a repository reads it.</summary>
internal sealed record RenditionRecord(
    Guid Id, string Format, string MediaType, int Width, int Height, long ByteSize);

/// <summary>
/// What Media said about one ready picture, as the projection applies it: the event's own fields and the instant it
/// was published, so an older delivery is ignored (<c>.claude/rules/messaging.md</c>, "Consuming").
/// </summary>
internal sealed record PictureUpdate(MediaReadyV1 Picture, Guid OwnerAccountId, DateTimeOffset OccurredAt);
