using PantryCooks.Media.Domain.Business;
using PantryCooks.Media.Domain.Managers.Assets;
using PantryCooks.Media.Domain.Managers.Storage;
using PantryCooks.Media.Tests.Support;

namespace PantryCooks.Media.Tests.DataRights;

/// <summary>
/// An erasure against the requests already in flight (PC-53). A session outlives a deletion until the gateway
/// revalidates it, and a scan may take half a minute, so an upload can be authorised before the deletion and reach
/// its write after it. Media must not keep that picture, and must not tell Identity it has finished while one is on
/// its way.
/// </summary>
public class ErasureRaceTests
{
    private static readonly Guid Sam = Guid.Parse("0193a6c0-0000-7000-8000-00000000aaaa");

    [Fact]
    public async Task An_upload_that_arrives_after_the_erasure_is_refused_and_writes_nothing()
    {
        await using var media = await MediaHost.CreateAsync();

        await media.EraseAsync(Sam);

        var refused = await media.UploadAsync(Sam, TestImages.Png(600, 450));

        // The same answer as for a picture that is not there: the account is gone, and so is its session shortly.
        Assert.Equal(MediaErrorCodes.AssetNotFound, refused.Error!.Code);
        Assert.Equal(0, await media.AssetCountAsync());
        Assert.Empty(media.Store.Keys);
    }

    [Fact]
    public async Task The_check_is_after_the_scan_so_a_slow_scan_cannot_outlive_the_erasure()
    {
        await using var media = await MediaHost.CreateAsync();

        // The tombstone is written while the scanner has the file, which is where the long window really is.
        media.Scanner.OnScan = () => media.TombstoneAsync(Sam).GetAwaiter().GetResult();

        var refused = await media.UploadAsync(Sam, TestImages.Png(600, 450));

        Assert.Equal(1, media.Scanner.Scans);
        Assert.Equal(MediaErrorCodes.AssetNotFound, refused.Error!.Code);
        Assert.Equal(0, await media.AssetCountAsync());
        Assert.Empty(media.Store.Keys);
    }

    [Fact]
    public async Task A_render_that_starts_after_the_erasure_writes_no_renditions()
    {
        await using var media = await MediaHost.CreateAsync();

        await media.UploadAsync(Sam, TestImages.Png(800, 600));
        var command = await media.DispatchedCommandAsync();

        // The deletion runs while the command waits on the queue.
        await media.EraseAsync(Sam);

        // Unknown, not AlreadySettled: the rows are gone, so there is nothing to render and never will be.
        Assert.Equal(RenderResult.Unknown, await media.RenderAsync(command.AssetId, command.AssetVersionId, Sam));
        Assert.Equal(0, await media.RenditionCountAsync());
        Assert.Empty(media.Store.Keys);
    }

    [Fact]
    public async Task An_erasure_that_runs_while_a_picture_arrives_sweeps_it_too()
    {
        await using var media = await MediaHost.CreateAsync();

        // Sam already has one picture, and a second request slips past its own tombstone check and commits while the
        // erasure's first pass is running — the window the second sweep exists for.
        await media.UploadedAndRenderedAsync(Sam, TestImages.Png(600, 450));

        media.Store.OnDeletePrefix = once =>
        {
            if (once)
            {
                media.UploadAsync(Sam, TestImages.Png(500, 400), ignoreTombstone: true).GetAwaiter().GetResult();
            }
        };

        await media.EraseAsync(Sam);

        // Both are gone, rows and bytes, before Media answered.
        Assert.Equal(0, await media.AssetCountAsync());
        Assert.Equal(0, await media.RenditionCountAsync());
        Assert.Empty(media.Store.Keys);
        Assert.Single(await media.Host.OutboxAsync(), row => row.EventType == "Media.AccountDataErased.v1");
    }

    [Fact]
    public async Task The_tombstone_is_written_once_and_kept()
    {
        await using var media = await MediaHost.CreateAsync();

        await media.EraseAsync(Sam);
        await media.EraseAsync(Sam);

        // Never removed: it is what refuses a write for ever, and an account id is never reused.
        Assert.Equal(1, await media.TombstoneCountAsync());
    }

    [Fact]
    public async Task A_rendition_stored_by_a_render_the_erasure_overtook_is_not_left_behind()
    {
        await using var media = await MediaHost.CreateAsync();

        await media.UploadAsync(Sam, TestImages.Png(600, 450));
        var command = await media.DispatchedCommandAsync();

        // Claimed before the deletion, so the render runs; the rows go while it is encoding.
        Assert.True(await media.ClaimAsync(command.AssetId, Sam));
        await media.EraseAsync(Sam);

        // Nothing is written, because the asset it would belong to has gone.
        Assert.Equal(RenderResult.Unknown, await media.RenderAsync(command.AssetId, command.AssetVersionId, Sam));
        Assert.Equal(0, await media.RenditionCountAsync());
        Assert.Empty(media.Store.Keys);
    }
}
