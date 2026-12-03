using ImageMagick;
using PantryCooks.Media.Contracts;
using PantryCooks.Media.Domain.Business;
using PantryCooks.Media.Domain.Managers.Assets;
using PantryCooks.Media.Domain.Managers.FileInspection;
using PantryCooks.Media.Domain.Managers.Storage;
using PantryCooks.Media.Tests.Support;

namespace PantryCooks.Media.Tests.Processing;

/// <summary>
/// The rendering half: metadata stripped, orientation applied, responsive widths in each format, and nothing public
/// until it is done (<c>.claude/rules/media.md</c>).
/// </summary>
public class RenditionTests
{
    private static readonly Guid Sam = Guid.Parse("0193a6c0-0000-7000-8000-00000000aaaa");

    [Fact]
    public async Task Every_width_up_to_the_originals_is_written_in_every_format()
    {
        await using var media = await MediaHost.CreateAsync();

        var ready = await media.UploadedAndRenderedAsync(Sam, TestImages.Png(1000, 750));

        Assert.Equal(MediaAssetStatuses.Ready, ready.Status);
        Assert.Equal(ImageFormats.Renditions, [.. ready.Sources.Select(source => source.Format)]);

        foreach (var source in ready.Sources)
        {
            // 320, 480, 640 and 960 fit inside 1000; 1920 does not, and 1000 itself is added so a 1:1 exists.
            Assert.Equal([320, 480, 640, 960, 1000], [.. source.Renditions.Select(rendition => rendition.Width)]);
            Assert.All(source.Renditions, rendition => Assert.True(rendition.ByteSize > 0));
            Assert.All(source.Renditions, rendition => Assert.True(rendition.Height > 0));
        }

        // Five widths in three formats.
        Assert.Equal(15, media.Store.CountIn(ObjectKeyGrammar.RenditionsContainer));
        Assert.Equal(15, await media.RenditionCountAsync());
    }

    [Fact]
    public async Task Nothing_is_scaled_up_past_the_original()
    {
        await using var media = await MediaHost.CreateAsync();

        var ready = await media.UploadedAndRenderedAsync(Sam, TestImages.Png(400, 300));

        foreach (var source in ready.Sources)
        {
            Assert.All(source.Renditions, rendition => Assert.True(rendition.Width <= 400));
            Assert.Equal(400, source.Renditions[^1].Width);
        }
    }

    [Fact]
    public async Task A_picture_wider_than_the_widest_size_stops_at_that_size()
    {
        await using var media = await MediaHost.CreateAsync();

        var ready = await media.UploadedAndRenderedAsync(Sam, TestImages.Png(4000, 3000));

        foreach (var source in ready.Sources)
        {
            Assert.Equal([320, 480, 640, 960, 1280, 1920], [.. source.Renditions.Select(rendition => rendition.Width)]);
        }
    }

    [Fact]
    public async Task The_srcset_names_each_rendition_with_its_width_descriptor()
    {
        await using var media = await MediaHost.CreateAsync();

        var ready = await media.UploadedAndRenderedAsync(Sam, TestImages.Png(800, 600));
        var avif = Assert.Single(ready.Sources, source => source.Format == ImageFormats.Avif);

        Assert.Equal("image/avif", avif.MediaType);

        // The attribute value a page writes verbatim: the browser does no arithmetic of its own.
        var expected = string.Join(", ", avif.Renditions.Select(rendition => $"{rendition.Url} {rendition.Width}w"));
        Assert.Equal(expected, avif.Srcset);
        Assert.Contains("320w", avif.Srcset, StringComparison.Ordinal);
        Assert.StartsWith("/api/v1/media/renditions/", avif.Renditions[0].Url, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Every_rendition_carries_no_metadata_at_all()
    {
        await using var media = await MediaHost.CreateAsync();

        var ready = await media.UploadedAndRenderedAsync(Sam, TestImages.JpegWithLocation(1200, 900), declaredMediaType: "image/jpeg");

        foreach (var source in ready.Sources)
        {
            foreach (var rendition in source.Renditions)
            {
                var bytes = Assert.IsType<byte[]>(await media.ReadRenditionBytesAsync(rendition.Id));
                using var image = new MagickImage(bytes);

                Assert.Null(image.GetExifProfile());
                Assert.Null(image.GetProfile("xmp"));
                Assert.Null(image.GetProfile("iptc"));
                Assert.Null(image.GetProfile("8bim"));
            }
        }
    }

    [Fact]
    public async Task A_location_in_the_original_is_recorded_and_never_published()
    {
        await using var media = await MediaHost.CreateAsync();

        var ready = await media.UploadedAndRenderedAsync(Sam, TestImages.JpegWithLocation(1200, 900), declaredMediaType: "image/jpeg");

        var version = await media.VersionOfAsync(ready.Id);
        Assert.True(version.ContainsLocationMetadata);
        Assert.True(version.ContainsDeviceMetadata);

        // The original keeps it, privately; it is never served, and no rendition carries it.
        var original = media.Store.Read(ObjectKeyGrammar.OriginalsContainer, version.ObjectKey);
        using var kept = new MagickImage(Assert.IsType<byte[]>(original));
        Assert.NotNull(kept.GetExifProfile()!.GetValue(ExifTag.GPSLatitude));
    }

    [Fact]
    public async Task A_picture_with_no_metadata_says_so()
    {
        await using var media = await MediaHost.CreateAsync();

        var ready = await media.UploadedAndRenderedAsync(Sam, TestImages.Png(600, 400));
        var version = await media.VersionOfAsync(ready.Id);

        Assert.False(version.ContainsLocationMetadata);
    }

    [Fact]
    public async Task A_cameras_rotation_is_applied_before_it_is_stripped()
    {
        await using var media = await MediaHost.CreateAsync();

        // Taken 800 wide and 600 tall, with an orientation tag that says to turn it a quarter turn.
        var ready = await media.UploadedAndRenderedAsync(Sam, TestImages.JpegRotatedByExif(800, 600), declaredMediaType: "image/jpeg");

        // The tag is gone from every rendition, so the pixels themselves have to be the right way round.
        Assert.Equal((600, 800), (ready.Width, ready.Height));

        foreach (var source in ready.Sources)
        {
            Assert.All(source.Renditions, rendition => Assert.True(
                rendition.Height > rendition.Width,
                $"a {rendition.Width}x{rendition.Height} rendition is not the portrait the camera took"));
        }
    }

    [Fact]
    public async Task A_transparent_picture_becomes_a_jpeg_without_a_black_background()
    {
        await using var media = await MediaHost.CreateAsync();

        var ready = await media.UploadedAndRenderedAsync(Sam, TestImages.TransparentPng(600, 600));
        var jpeg = Assert.Single(ready.Sources, source => source.Format == ImageFormats.Jpeg);

        var bytes = Assert.IsType<byte[]>(await media.ReadRenditionBytesAsync(jpeg.Renditions[^1].Id));
        using var image = new MagickImage(bytes);

        Assert.False(image.HasAlpha);

        // The corner was transparent; it is white, not the black a dropped alpha channel leaves.
        var corner = image.GetPixels().GetPixel(1, 1).ToColor()!;
        Assert.True(corner.R > 200 && corner.G > 200 && corner.B > 200, $"the corner is {corner}");
    }

    [Fact]
    public async Task The_asset_is_not_readable_by_anyone_else_until_it_is_rendered()
    {
        await using var media = await MediaHost.CreateAsync();
        var alex = Guid.Parse("0193a6c0-0000-7000-8000-00000000bbbb");

        var uploaded = await media.UploadAsync(Sam, TestImages.Png(600, 450));

        // Nothing is public before its scan and its rendering: a stranger is told it is not there.
        media.Caller.AccountId = alex.ToString();
        var stranger = await media.Media(facade => facade.GetAsync(uploaded.Value!.Id, CancellationToken.None));
        Assert.Equal(MediaErrorCodes.AssetNotFound, stranger.Error!.Code);

        var command = await media.DispatchedCommandAsync();
        await media.RenderAsync(command.AssetId, command.AssetVersionId, Sam);

        media.Caller.AccountId = alex.ToString();
        var afterwards = await media.Media(facade => facade.GetAsync(uploaded.Value!.Id, CancellationToken.None));
        Assert.True(afterwards.Succeeded, afterwards.Error?.Code);
        Assert.Equal(MediaAssetStatuses.Ready, afterwards.Value!.Status);
    }

    [Fact]
    public async Task A_second_delivery_of_the_same_command_writes_nothing_more()
    {
        await using var media = await MediaHost.CreateAsync();

        await media.UploadAsync(Sam, TestImages.Png(800, 600));
        var command = await media.DispatchedCommandAsync();

        Assert.Equal(RenderResult.Rendered, await media.RenderAsync(command.AssetId, command.AssetVersionId, Sam));
        var after = await media.RenditionCountAsync();

        Assert.Equal(RenderResult.AlreadySettled, await media.RenderAsync(command.AssetId, command.AssetVersionId, Sam));
        Assert.Equal(after, await media.RenditionCountAsync());
    }

    [Fact]
    public async Task A_command_naming_another_account_renders_nothing()
    {
        await using var media = await MediaHost.CreateAsync();
        var alex = Guid.Parse("0193a6c0-0000-7000-8000-00000000bbbb");

        await media.UploadAsync(Sam, TestImages.Png(600, 450));
        var command = await media.DispatchedCommandAsync();

        // An account id in a message is revalidated against the row before anything is read
        // (.claude/rules/messaging.md, "Consuming").
        Assert.Equal(RenderResult.Unknown, await media.RenderAsync(command.AssetId, command.AssetVersionId, alex));
        Assert.Equal(0, await media.RenditionCountAsync());
    }

    [Fact]
    public async Task A_command_naming_an_asset_media_does_not_have_renders_nothing()
    {
        await using var media = await MediaHost.CreateAsync();

        Assert.Equal(RenderResult.Unknown, await media.RenderAsync(Guid.NewGuid(), Guid.NewGuid(), Sam));
    }

    [Fact]
    public async Task An_original_that_has_gone_from_storage_rejects_the_asset_with_the_reason()
    {
        await using var media = await MediaHost.CreateAsync();

        var uploaded = await media.UploadAsync(Sam, TestImages.Png(600, 450));
        var command = await media.DispatchedCommandAsync();
        var version = await media.VersionOfAsync(command.AssetId);

        media.Store.Forget(ObjectKeyGrammar.OriginalsContainer, version.ObjectKey);

        Assert.Equal(RenderResult.Rejected, await media.RenderAsync(command.AssetId, command.AssetVersionId, Sam));

        media.Caller.AccountId = Sam.ToString();
        var asset = await media.Media(facade => facade.GetAsync(uploaded.Value!.Id, CancellationToken.None));

        // Its owner is told why; a stranger is told it is not there.
        Assert.Equal(MediaAssetStatuses.Rejected, asset.Value!.Status);
        Assert.Equal(MediaRejectionReasons.OriginalMissing, asset.Value.RejectionReason);
    }

    [Fact]
    public async Task A_stored_original_no_decoder_reads_rejects_the_asset_rather_than_retrying_for_ever()
    {
        await using var media = await MediaHost.CreateAsync();

        var uploaded = await media.UploadAsync(Sam, TestImages.Png(600, 450));
        var command = await media.DispatchedCommandAsync();
        var version = await media.VersionOfAsync(command.AssetId);

        // The structure walked as a PNG; the pixels are another matter. A decoder disagreeing with the walk is the
        // file's problem, not a transient failure.
        await media.ReplaceStoredOriginalAsync(version.ObjectKey, CorruptPngPixels(TestImages.Png(600, 450)));

        Assert.Equal(RenderResult.Rejected, await media.RenderAsync(command.AssetId, command.AssetVersionId, Sam));

        media.Caller.AccountId = Sam.ToString();
        var asset = await media.Media(facade => facade.GetAsync(uploaded.Value!.Id, CancellationToken.None));
        Assert.Equal(MediaRejectionReasons.Undecodable, asset.Value!.RejectionReason);
    }

    /// <summary>
    /// A PNG whose IDAT payload is nonsense: the chunk lengths and the IEND still tile the file, so it walks, and
    /// the compressed stream inside is unreadable.
    /// </summary>
    private static byte[] CorruptPngPixels(byte[] png)
    {
        var copy = png[..];
        var idat = "IDAT"u8;

        for (var at = 8; at + 8 < copy.Length; at++)
        {
            if (copy.AsSpan(at, 4).SequenceEqual(idat))
            {
                for (var payload = at + 4; payload < Math.Min(at + 64, copy.Length - 4); payload++)
                {
                    copy[payload] = 0x7F;
                }

                return copy;
            }
        }

        throw new InvalidOperationException("The fixture has no IDAT chunk.");
    }
}

/// <summary>
/// <c>Media.MediaReady.v1</c>, the event Recipes keeps its picture projection from (RP.1.2): written to the outbox
/// with the renditions, carrying the facts a page writes a <c>&lt;picture&gt;</c> from and nothing private.
/// </summary>
public class MediaReadyEventTests
{
    private static readonly Guid Sam = Guid.Parse("0193a6c0-0000-7000-8000-00000000aaaa");

    [Fact]
    public async Task A_finished_picture_is_published_with_every_rendition_it_has()
    {
        await using var media = await MediaHost.CreateAsync();
        var ready = await media.UploadedAndRenderedAsync(Sam, TestImages.Png(1000, 750));

        var published = await media.PublishedReadyAsync(ready.Id);

        Assert.Equal(ready.Id, published.AssetId);
        Assert.Equal(Sam.ToString(), published.AccountId);
        Assert.Equal(MediaPurposes.RecipePhoto, published.Purpose);

        // The oriented original's own size, which a page lays out against (NF-06).
        Assert.Equal(1000, published.Width);
        Assert.Equal(750, published.Height);
        Assert.Equal("A bowl of soup on a wooden table.", published.AltText);

        // Every rendition of the version, narrowest first, exactly as the asset's own answer lists them.
        Assert.Equal(15, published.Renditions.Count);
        Assert.Equal(
            [.. ready.Sources.SelectMany(source => source.Renditions).Select(rendition => rendition.Id).Order()],
            [.. published.Renditions.Select(rendition => rendition.Id).Order()]);
        Assert.Equal(
            [.. published.Renditions.Select(rendition => rendition.Width)],
            [.. published.Renditions.Select(rendition => rendition.Width).Order()]);
        Assert.All(published.Renditions, rendition => Assert.StartsWith("image/", rendition.MediaType, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Nothing_is_published_for_a_picture_that_was_refused()
    {
        await using var media = await MediaHost.CreateAsync();

        var uploaded = await media.UploadAsync(Sam, TestImages.Png(600, 450));
        Assert.True(uploaded.Succeeded, uploaded.Error?.Code);
        var command = await media.DispatchedCommandAsync(uploaded.Value!.Id);

        // The stored original replaced with bytes no decoder will read: the worker refuses the asset for good.
        var version = await media.VersionOfAsync(uploaded.Value.Id);
        await media.ReplaceStoredOriginalAsync(version.ObjectKey, [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);

        Assert.Equal(RenderResult.Rejected, await media.RenderAsync(command.AssetId, command.AssetVersionId, Sam));

        // MediaRejected has no subscriber yet, so it is not published; a page learns of a refusal by reading the
        // asset (rp-1-1-photo-pipeline.md, PC-93).
        await media.Host.DispatchAsync();
        Assert.DoesNotContain(
            media.Host.Published,
            message => message.EventType.StartsWith("Media.Media", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Nothing_is_published_for_an_account_whose_pictures_have_been_erased()
    {
        await using var media = await MediaHost.CreateAsync();

        var uploaded = await media.UploadAsync(Sam, TestImages.Png(600, 450));
        Assert.True(uploaded.Succeeded, uploaded.Error?.Code);
        var command = await media.DispatchedCommandAsync(uploaded.Value!.Id);

        Assert.True(await media.ClaimAsync(command.AssetId, Sam));

        // The account's deletion sweeps between the claim and the render. The rows are gone with the bytes, so the
        // render finds nothing to do — and a consumer is never told a picture is ready that no longer exists.
        Assert.Equal(1, await media.EraseAsync(Sam));
        Assert.Equal(RenderResult.Unknown, await media.RenderAsync(command.AssetId, command.AssetVersionId, Sam));

        await media.Host.DispatchAsync();
        Assert.DoesNotContain(
            media.Host.Published,
            message => message.EventType == "Media.MediaReady.v1");
    }
}
