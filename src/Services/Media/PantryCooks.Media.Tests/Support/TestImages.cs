using ImageMagick;

namespace PantryCooks.Media.Tests.Support;

/// <summary>
/// Real picture files, encoded by ImageMagick, and the malformed ones the inspector has to refuse. Real files
/// rather than hand-written byte arrays: a fixture that only the inspector agrees is a PNG would prove nothing
/// about a PNG.
/// </summary>
public static class TestImages
{
    public static byte[] Png(int width = 800, int height = 600) => Encode(MagickFormat.Png, width, height);

    public static byte[] Jpeg(int width = 800, int height = 600) => Encode(MagickFormat.Jpeg, width, height);

    public static byte[] WebP(int width = 800, int height = 600) => Encode(MagickFormat.WebP, width, height);

    public static byte[] Gif(int width = 800, int height = 600) => Encode(MagickFormat.Gif, width, height);

    /// <summary>
    /// A PNG of random pixels, so it really is large: stripes and flat colour compress to almost nothing, and a test
    /// about a size limit needs a file whose size is its own.
    /// </summary>
    public static byte[] NoisyPng(int width = 1200, int height = 900)
    {
        var pixels = new byte[width * height * 3];
        System.Security.Cryptography.RandomNumberGenerator.Fill(pixels);

        using var image = new MagickImage(
            pixels,
            new MagickReadSettings
            {
                Format = MagickFormat.Rgb,
                Width = (uint)width,
                Height = (uint)height,
                Depth = 8,
            });

        image.Format = MagickFormat.Png;
        return image.ToByteArray();
    }

    /// <summary>Two frames: what a photograph never is.</summary>
    public static byte[] AnimatedGif(int width = 200, int height = 150)
    {
        using var frames = new MagickImageCollection
        {
            Frame(width, height, MagickColors.Wheat),
            Frame(width, height, MagickColors.Tomato),
        };

        foreach (var frame in frames)
        {
            frame.AnimationDelay = 20;
        }

        return frames.ToByteArray(MagickFormat.Gif);
    }

    /// <summary>An animated WebP, which carries ANIM and one ANMF per frame.</summary>
    public static byte[] AnimatedWebP(int width = 200, int height = 150)
    {
        using var frames = new MagickImageCollection
        {
            Frame(width, height, MagickColors.Wheat),
            Frame(width, height, MagickColors.Tomato),
        };

        foreach (var frame in frames)
        {
            frame.AnimationDelay = 20;
        }

        return frames.ToByteArray(MagickFormat.WebP);
    }

    /// <summary>A transparent PNG, so a JPEG rendition of it has to decide what to do with the alpha.</summary>
    public static byte[] TransparentPng(int width = 400, int height = 400)
    {
        using var image = new MagickImage(MagickColors.Transparent, (uint)width, (uint)height);
        using var blob = new MagickImage(MagickColors.Tomato, (uint)width / 2, (uint)height / 2);
        image.Composite(blob, Gravity.Center, CompositeOperator.Over);
        image.Format = MagickFormat.Png;
        return image.ToByteArray();
    }

    /// <summary>
    /// A JPEG carrying a GPS position and a camera make, as a phone writes one, so a test can prove the position is
    /// recorded and never published.
    /// </summary>
    public static byte[] JpegWithLocation(int width = 800, int height = 600)
    {
        using var image = Draw(width, height);

        var exif = new ExifProfile();
        exif.SetValue(ExifTag.Make, "PantryCooks Test Camera");
        exif.SetValue(ExifTag.GPSVersionID, new byte[] { 2, 3, 0, 0 });
        exif.SetValue(ExifTag.GPSLatitudeRef, "N");
        exif.SetValue(ExifTag.GPSLatitude, [new Rational(51), new Rational(30), new Rational(0)]);
        exif.SetValue(ExifTag.GPSLongitudeRef, "W");
        exif.SetValue(ExifTag.GPSLongitude, [new Rational(0), new Rational(7), new Rational(0)]);
        image.SetProfile(exif);

        image.Format = MagickFormat.Jpeg;
        return image.ToByteArray();
    }

    /// <summary>A JPEG whose EXIF says it is rotated a quarter turn, which stripping must not lose.</summary>
    public static byte[] JpegRotatedByExif(int width = 800, int height = 600)
    {
        using var image = Draw(width, height);

        var exif = new ExifProfile();

        // 6: the camera was held on its side, so the picture is displayed turned a quarter turn clockwise.
        exif.SetValue(ExifTag.Orientation, (ushort)6);
        exif.SetValue(ExifTag.Make, "PantryCooks Test Camera");
        image.SetProfile(exif);

        // Both: ImageMagick writes the tag from the image's own orientation, so the profile alone comes back as 0.
        image.Orientation = Orientation.RightTop;

        image.Format = MagickFormat.Jpeg;
        return image.ToByteArray();
    }

    /// <summary>
    /// A valid JPEG carrying <paramref name="payload"/> inside a comment segment. The walk accepts a comment's
    /// contents, as it must, so this is the polyglot only the trailer search catches.
    /// </summary>
    public static byte[] JpegWithCommentContaining(byte[] payload, int width = 320, int height = 240)
    {
        var jpeg = Encode(MagickFormat.Jpeg, width, height);

        // A comment segment: 0xFF 0xFE, then its length including the two length bytes, then the payload.
        var length = payload.Length + 2;
        byte[] segment = [0xFF, 0xFE, (byte)(length >> 8), (byte)(length & 0xFF), .. payload];

        // Right after SOI, where a JPEG's first segment goes.
        return [.. jpeg[..2], .. segment, .. jpeg[2..]];
    }

    /// <summary>The bytes with something appended: a polyglot's shape, whatever the appended bytes are.</summary>
    public static byte[] WithAppended(byte[] original, byte[] appended) => [.. original, .. appended];

    /// <summary>
    /// A minimal ZIP end-of-central-directory record: no members, but what an archive tool looks backwards for.
    /// </summary>
    public static byte[] ZipEndOfCentralDirectory() =>
    [
        0x50, 0x4B, 0x05, 0x06,
        0x00, 0x00, 0x00, 0x00,
        0x00, 0x00, 0x00, 0x00,
        0x00, 0x00, 0x00, 0x00,
        0x00, 0x00, 0x00, 0x00,
        0x00, 0x00,
    ];

    /// <summary>The start of an MP4 box, as a motion photo's video tail begins.</summary>
    public static byte[] Mp4Header() =>
    [
        0x00, 0x00, 0x00, 0x18, 0x66, 0x74, 0x79, 0x70, 0x6D, 0x70, 0x34, 0x32,
        0x00, 0x00, 0x00, 0x00, 0x6D, 0x70, 0x34, 0x32, 0x69, 0x73, 0x6F, 0x6D,
    ];

    /// <summary>The first <paramref name="keep"/> bytes: a file that stops in the middle of itself.</summary>
    public static byte[] Truncated(byte[] original, int keep) => original[..keep];

    private static MagickImage Frame(int width, int height, MagickColor colour)
    {
        var frame = new MagickImage(colour, (uint)width, (uint)height);
        using var stripe = new MagickImage(MagickColors.DarkSlateGray, (uint)width / 4, (uint)height);
        frame.Composite(stripe, Gravity.West, CompositeOperator.Over);
        return frame;
    }

    private static byte[] Encode(MagickFormat format, int width, int height)
    {
        using var image = Draw(width, height);
        image.Format = format;
        return image.ToByteArray();
    }

    /// <summary>
    /// Something with edges in it rather than one flat colour: a flat picture compresses to almost nothing, and a
    /// test that asserts a rendition has bytes should be looking at a real one.
    /// </summary>
    private static MagickImage Draw(int width, int height)
    {
        var image = new MagickImage(MagickColors.Wheat, (uint)width, (uint)height);
        using var stripe = new MagickImage(MagickColors.DarkSlateGray, (uint)width / 3, (uint)height);
        image.Composite(stripe, Gravity.West, CompositeOperator.Over);
        using var dot = new MagickImage(MagickColors.OrangeRed, (uint)width / 5, (uint)height / 5);
        image.Composite(dot, Gravity.Southeast, CompositeOperator.Over);
        return image;
    }
}
