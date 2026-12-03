using PantryCooks.Media.Domain.Managers.FileInspection;
using PantryCooks.Media.Tests.Support;

namespace PantryCooks.Media.Tests.Uploads;

/// <summary>
/// The inspector reads every accepted format from its signature to its last byte, and refuses anything else
/// (<c>.claude/rules/media.md</c>). These are the tests that say the "walked end to end" claim is true rather than
/// a comment over a signature sniffer.
/// </summary>
public class InspectionTests
{
    [Fact]
    public void A_png_is_accepted_with_the_dimensions_from_its_own_header()
    {
        var inspection = ImageFileInspector.Inspect(TestImages.Png(640, 480), "image/png");

        Assert.True(inspection.Accepted, inspection.Rejection);
        Assert.Equal(ImageFormats.Png, inspection.Format);
        Assert.Equal((640, 480), (inspection.Width, inspection.Height));
    }

    [Fact]
    public void A_jpeg_is_accepted_with_the_dimensions_from_its_frame_header()
    {
        var inspection = ImageFileInspector.Inspect(TestImages.Jpeg(800, 600), "image/jpeg");

        Assert.True(inspection.Accepted, inspection.Rejection);
        Assert.Equal(ImageFormats.Jpeg, inspection.Format);
        Assert.Equal((800, 600), (inspection.Width, inspection.Height));
    }

    [Fact]
    public void A_webp_is_accepted_with_its_canvas_dimensions()
    {
        var inspection = ImageFileInspector.Inspect(TestImages.WebP(500, 250), "image/webp");

        Assert.True(inspection.Accepted, inspection.Rejection);
        Assert.Equal(ImageFormats.WebP, inspection.Format);
        Assert.Equal((500, 250), (inspection.Width, inspection.Height));
    }

    [Fact]
    public void A_gif_is_accepted_with_its_logical_screen_dimensions()
    {
        var inspection = ImageFileInspector.Inspect(TestImages.Gif(320, 200), "image/gif");

        Assert.True(inspection.Accepted, inspection.Rejection);
        Assert.Equal(ImageFormats.Gif, inspection.Format);
        Assert.Equal((320, 200), (inspection.Width, inspection.Height));
    }

    [Fact]
    public void A_file_that_is_not_a_picture_is_refused_by_its_signature()
    {
        var inspection = ImageFileInspector.Inspect("#!/bin/sh\necho hello\n"u8, "image/png");

        Assert.Equal(ImageRejections.Signature, inspection.Rejection);
    }

    [Fact]
    public void An_empty_file_is_refused()
    {
        Assert.Equal(ImageRejections.Signature, ImageFileInspector.Inspect([], "image/png").Rejection);
    }

    [Theory]
    [InlineData("png")]
    [InlineData("jpeg")]
    [InlineData("webp")]
    [InlineData("gif")]
    public void A_file_cut_short_is_refused_rather_than_read_as_far_as_it_goes(string format)
    {
        var whole = Of(format);
        var inspection = ImageFileInspector.Inspect(TestImages.Truncated(whole, whole.Length / 2));

        // Truncated or malformed, but never accepted: a structure that ends mid-way is not a picture.
        Assert.False(inspection.Accepted);
        Assert.Contains(inspection.Rejection, new[] { ImageRejections.Truncated, ImageRejections.Malformed });
    }

    [Theory]
    [InlineData("png")]
    [InlineData("webp")]
    [InlineData("gif")]
    public void Bytes_after_the_picture_ends_are_refused(string format)
    {
        var appended = TestImages.WithAppended(Of(format), "a hidden payload"u8.ToArray());

        Assert.Equal(ImageRejections.TrailingBytes, ImageFileInspector.Inspect(appended).Rejection);
    }

    [Fact]
    public void A_zip_directory_reachable_from_the_end_is_refused_in_every_format()
    {
        foreach (var format in ImageFormats.Accepted)
        {
            var polyglot = TestImages.WithAppended(Of(format), TestImages.ZipEndOfCentralDirectory());
            var inspection = ImageFileInspector.Inspect(polyglot);

            // Either the walk sees the appended bytes, or the trailer search does; both are refusals, and the
            // archive one is what catches a zip a format's own walk would have accepted.
            Assert.False(inspection.Accepted, format);
            Assert.Contains(inspection.Rejection, new[] { ImageRejections.ArchiveAppended, ImageRejections.TrailingBytes });
        }
    }

    [Fact]
    public void A_zip_directory_inside_a_jpeg_comment_is_still_refused()
    {
        // The walk accepts a comment segment's contents, as it must, and the file ends where the picture does — so
        // nothing about its structure is wrong. The trailer search is what refuses it, which is why
        // .claude/rules/media.md asks for both.
        var hidden = TestImages.JpegWithCommentContaining(TestImages.ZipEndOfCentralDirectory());

        Assert.True(ImageFileInspector.Inspect(TestImages.JpegWithCommentContaining("harmless note"u8.ToArray())).Accepted);
        Assert.Equal(ImageRejections.ArchiveAppended, ImageFileInspector.Inspect(hidden).Rejection);
    }

    [Fact]
    public void A_motion_photos_video_tail_is_refused()
    {
        var motionPhoto = TestImages.WithAppended(TestImages.Jpeg(400, 300), TestImages.Mp4Header());

        Assert.Equal(ImageRejections.TrailingBytes, ImageFileInspector.Inspect(motionPhoto).Rejection);
    }

    [Fact]
    public void A_second_complete_jpeg_after_a_jpeg_is_allowed_and_the_first_ones_dimensions_are_the_assets()
    {
        // A gain map, a depth map and a multi-picture file are all written this way by ordinary phone cameras.
        var multiPicture = TestImages.WithAppended(TestImages.Jpeg(1200, 900), TestImages.Jpeg(300, 225));
        var inspection = ImageFileInspector.Inspect(multiPicture, "image/jpeg");

        Assert.True(inspection.Accepted, inspection.Rejection);
        Assert.Equal((1200, 900), (inspection.Width, inspection.Height));
    }

    [Fact]
    public void A_jpeg_followed_by_something_that_is_not_a_jpeg_is_refused()
    {
        var jpegThenJunk = TestImages.WithAppended(TestImages.Jpeg(400, 300), "RIFFxxxxWEBP"u8.ToArray());

        Assert.Equal(ImageRejections.TrailingBytes, ImageFileInspector.Inspect(jpegThenJunk).Rejection);
    }

    [Fact]
    public void A_jpeg_padded_after_its_last_marker_is_accepted()
    {
        // Encoders pad to a block boundary with 0x00 or 0xFF; those bytes carry nothing.
        var padded = TestImages.WithAppended(TestImages.Jpeg(400, 300), [0x00, 0x00, 0xFF, 0x00]);

        Assert.True(ImageFileInspector.Inspect(padded).Accepted);
    }

    [Fact]
    public void A_picture_that_is_not_the_type_the_request_claimed_is_refused()
    {
        Assert.Equal(
            ImageRejections.TypeMismatch,
            ImageFileInspector.Inspect(TestImages.Png(200, 200), "image/jpeg").Rejection);
    }

    [Fact]
    public void A_declared_type_media_does_not_accept_is_ignored_and_the_bytes_decide()
    {
        // A browser sends an empty or odd content type often enough; what the bytes are is what matters.
        var inspection = ImageFileInspector.Inspect(TestImages.Png(200, 200), "application/octet-stream");

        Assert.True(inspection.Accepted, inspection.Rejection);
        Assert.Equal(ImageFormats.Png, inspection.Format);
    }

    [Fact]
    public void A_png_whose_first_chunk_is_not_the_header_is_refused()
    {
        var png = TestImages.Png(100, 100);

        // "IHDR" becomes "IHDX": the length and CRC still tile the file, so only a real walk catches it.
        png[15] = (byte)'X';

        Assert.Equal(ImageRejections.Malformed, ImageFileInspector.Inspect(png).Rejection);
    }

    [Fact]
    public void A_png_chunk_claiming_an_impossible_length_is_refused()
    {
        var png = TestImages.Png(100, 100);

        // The IHDR length, 13, becomes enormous: the walk would run off the end.
        png[8] = 0x7F;

        Assert.Contains(
            ImageFileInspector.Inspect(png).Rejection,
            new[] { ImageRejections.Truncated, ImageRejections.Malformed });
    }

    [Fact]
    public void A_png_chunk_whose_length_would_overflow_is_refused_rather_than_thrown_on()
    {
        // A length near int.MaxValue wraps negative in int arithmetic: a bounds check passes and the slice throws,
        // which would be a 500 instead of a refusal. The walk compares in long.
        var png = TestImages.Png(200, 200);

        // Past the signature and a complete IHDR, so the walk is mid-file when it reads this length.
        var second = 8 + 8 + 13 + 4;
        png[second] = 0x7F;
        png[second + 1] = 0xFF;
        png[second + 2] = 0xFF;
        png[second + 3] = 0xF3;

        var inspection = ImageFileInspector.Inspect(png);

        Assert.False(inspection.Accepted);
        Assert.Contains(inspection.Rejection, new[] { ImageRejections.Truncated, ImageRejections.Malformed });
    }

    [Fact]
    public void An_animated_gif_is_refused()
    {
        // PantryCooks keeps photographs, and a rendition is one picture: publishing an animation's first frame is
        // not publishing what was uploaded. Video is ED-03's.
        Assert.Equal(ImageRejections.Animated, ImageFileInspector.Inspect(TestImages.AnimatedGif()).Rejection);
    }

    [Fact]
    public void An_animated_webp_is_refused()
    {
        Assert.Equal(ImageRejections.Animated, ImageFileInspector.Inspect(TestImages.AnimatedWebP()).Rejection);
    }

    [Fact]
    public void A_single_frame_gif_is_still_accepted()
    {
        Assert.True(ImageFileInspector.Inspect(TestImages.Gif(200, 150)).Accepted);
    }

    [Fact]
    public void A_webp_whose_declared_size_does_not_match_the_file_is_refused()
    {
        var webp = TestImages.WebP(200, 200);

        // The RIFF size shrinks by sixteen, so sixteen bytes of the file are unaccounted for.
        webp[4] -= 16;

        Assert.Equal(ImageRejections.TrailingBytes, ImageFileInspector.Inspect(webp).Rejection);
    }

    [Fact]
    public void A_gif_without_its_trailer_is_refused()
    {
        var gif = TestImages.Gif(120, 90);

        Assert.Contains(
            ImageFileInspector.Inspect(TestImages.Truncated(gif, gif.Length - 1)).Rejection,
            new[] { ImageRejections.Truncated, ImageRejections.Malformed });
    }

    private static byte[] Of(string format) => format switch
    {
        ImageFormats.Png => TestImages.Png(320, 240),
        ImageFormats.Jpeg => TestImages.Jpeg(320, 240),
        ImageFormats.WebP => TestImages.WebP(320, 240),
        ImageFormats.Gif => TestImages.Gif(320, 240),
        _ => throw new ArgumentOutOfRangeException(nameof(format)),
    };
}
