using PantryCooks.Media.Contracts;

namespace PantryCooks.Recipes.Tests.Support;

/// <summary>
/// The <c>Media.MediaReady.v1</c> events a test hands the projection: the shape Media really publishes, with the
/// six responsive widths in three formats the pipeline writes (RP.1.1).
/// </summary>
internal static class TestPictures
{
    /// <summary>The widths Media renders, narrowest first.</summary>
    public static readonly int[] Widths = [320, 480, 640, 960, 1280, 1920];

    /// <summary>The formats it writes, in the order a <c>&lt;picture&gt;</c> offers them.</summary>
    public static readonly string[] Formats = ["avif", "webp", "jpeg"];

    public static MediaReadyV1 Ready(
        Guid assetId,
        string? altText = "A bowl of soup on a wooden table.",
        string purpose = MediaPurposes.RecipePhoto,
        int width = 2400,
        int height = 1800,
        IReadOnlyList<MediaRenditionV1>? renditions = null,
        Guid? ownerAccountId = null,
        string? accountId = null) => new(
            assetId,
            Guid.CreateVersion7(),
            accountId ?? (ownerAccountId ?? Guid.NewGuid()).ToString(),
            purpose,
            width,
            height,
            altText,
            "Ada Cook",
            "Photograph by Ada Cook",
            new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero),
            renditions ?? Renditions(width, height));

    /// <summary>
    /// Every rendition of one picture: each format at each width up to the original's own, because Media never
    /// scales a picture up.
    /// </summary>
    public static IReadOnlyList<MediaRenditionV1> Renditions(int width, int height) =>
    [
        .. from format in Formats
           from renditionWidth in Widths
           where renditionWidth <= width
           select new MediaRenditionV1(
               Guid.CreateVersion7(),
               format,
               $"image/{format}",
               renditionWidth,
               (int)Math.Round(renditionWidth * (double)height / width),
               renditionWidth * 400L),
    ];
}
