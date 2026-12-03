using PantryCooks.Media.Contracts;
using PantryCooks.Media.Domain.Gateways.Scanning;
using PantryCooks.Media.Domain.Managers.Assets;
using PantryCooks.Media.Domain.Managers.FileInspection;
using PantryCooks.Media.Domain.Managers.Storage;
using PantryCooks.Media.Tests.Support;

namespace PantryCooks.Media.Tests.Uploads;

/// <summary>
/// The upload half of the pipeline: the limits, the order the stages run in, and what is and is not written when one
/// of them refuses (<c>.claude/rules/media.md</c>).
/// </summary>
public class UploadTests
{
    private static readonly Guid Sam = Guid.Parse("0193a6c0-0000-7000-8000-00000000aaaa");

    [Fact]
    public async Task An_accepted_upload_is_scanned_stored_and_queued_for_rendering()
    {
        await using var media = await MediaHost.CreateAsync();

        var uploaded = await media.UploadAsync(Sam, TestImages.Png(800, 600));

        Assert.True(uploaded.Succeeded, uploaded.Error?.Code);
        Assert.Equal(MediaAssetStatuses.Scanned, uploaded.Value!.Status);
        Assert.Equal(MediaPurposes.RecipePhoto, uploaded.Value.Purpose);
        Assert.Equal((800, 600), (uploaded.Value.Width, uploaded.Value.Height));

        // Nothing to show yet: the renditions are the worker's.
        Assert.Empty(uploaded.Value.Sources);

        Assert.Equal(1, media.Scanner.Scans);
        Assert.Equal(1, media.Store.CountIn(ObjectKeyGrammar.OriginalsContainer));
        Assert.Equal(0, media.Store.CountIn(ObjectKeyGrammar.RenditionsContainer));

        var command = await media.DispatchedCommandAsync();
        Assert.Equal(uploaded.Value.Id, command.AssetId);
        Assert.Equal(Sam.ToString(), command.AccountId);
    }

    [Fact]
    public async Task The_rendering_command_is_written_to_the_outbox_not_published_from_the_request()
    {
        await using var media = await MediaHost.CreateAsync();

        await media.UploadAsync(Sam, TestImages.Png(400, 300));

        // Nothing has left yet: the dispatcher sends what the transaction committed
        // (.claude/rules/messaging.md, "Publishing").
        Assert.Empty(media.Host.Published);

        var outbox = await media.Host.OutboxAsync();
        var row = Assert.Single(outbox);
        Assert.Equal("Media.ProcessAsset.v1", row.EventType);
        Assert.Equal(MediaService.RequestQueue, row.Destination);
        Assert.Equal(Sam.ToString(), row.AccountId);
    }

    [Fact]
    public async Task An_infected_file_is_refused_and_no_byte_of_it_is_written()
    {
        await using var media = await MediaHost.CreateAsync();
        media.Scanner.Verdict = MalwareScanVerdict.Infected;

        var refused = await media.UploadAsync(Sam, TestImages.Png(400, 300));

        Assert.Equal(MediaErrorCodes.UploadInfected, refused.Error!.Code);
        Assert.Empty(media.Store.Keys);
        Assert.Empty(await media.Host.OutboxAsync());
        Assert.Equal(0, await media.AssetCountAsync());
    }

    [Fact]
    public async Task An_upload_nothing_can_scan_is_refused_rather_than_stored_unscanned()
    {
        await using var media = await MediaHost.CreateAsync();
        media.Scanner.Verdict = MalwareScanVerdict.Unavailable;

        var refused = await media.UploadAsync(Sam, TestImages.Png(400, 300));

        // Nothing is public before its scan, so an unscanned file is not stored at all.
        Assert.Equal(MediaErrorCodes.ScanUnavailable, refused.Error!.Code);
        Assert.Empty(media.Store.Keys);
    }

    [Fact]
    public async Task The_scan_happens_before_anything_is_written()
    {
        await using var media = await MediaHost.CreateAsync();
        var bytes = TestImages.Png(400, 300);

        await media.UploadAsync(Sam, bytes);

        // The scanner saw the whole file, exactly as it arrived, and the store holds the same bytes.
        Assert.Equal(bytes, media.Scanner.LastScanned);
        var key = Assert.Single(media.Store.Keys);
        Assert.StartsWith(ObjectKeyGrammar.OriginalsContainer + "/", key, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_file_over_the_limit_is_refused_without_being_kept()
    {
        await using var media = await MediaHost.CreateAsync(options => options.MaxUploadBytes = 64 * 1024);
        var bytes = TestImages.NoisyPng(1200, 900);
        Assert.True(bytes.Length > 64 * 1024, "the fixture has to be over the limit for this to be a test");

        var refused = await media.UploadAsync(Sam, bytes);

        Assert.Equal(MediaErrorCodes.UploadTooLarge, refused.Error!.Code);

        // Refused before the scanner was asked: there is nothing to scan if nothing is kept.
        Assert.Equal(0, media.Scanner.Scans);
        Assert.Empty(media.Store.Keys);
    }

    [Fact]
    public async Task A_lying_content_length_does_not_get_a_file_past_the_limit()
    {
        await using var media = await MediaHost.CreateAsync(options => options.MaxUploadBytes = 64 * 1024);
        var bytes = TestImages.NoisyPng(1200, 900);

        media.Caller.AccountId = Sam.ToString();
        var refused = await media.Media(facade => facade.UploadAsync(
            new UploadMediaViewModel(MediaPurposes.RecipePhoto, null, null, null),

            // The request claims it is tiny. The bounded read measures it instead.
            new UploadContent(new MemoryStream(bytes), "image/png", DeclaredLength: 10),
            CancellationToken.None));

        Assert.Equal(MediaErrorCodes.UploadTooLarge, refused.Error!.Code);
        Assert.Empty(media.Store.Keys);
    }

    [Fact]
    public async Task A_file_that_is_not_a_picture_is_refused_and_says_which_rule_it_broke()
    {
        await using var media = await MediaHost.CreateAsync();

        var refused = await media.UploadAsync(Sam, "#!/bin/sh\nrm -rf /\n"u8.ToArray());

        Assert.Equal(MediaErrorCodes.UploadUnreadable, refused.Error!.Code);
        Assert.Equal(
            ImageRejections.Signature,
            refused.Error.Extensions![MediaProblemExtensions.ImageRejection]);
        Assert.Empty(media.Store.Keys);
    }

    [Fact]
    public async Task A_polyglot_archive_is_refused()
    {
        await using var media = await MediaHost.CreateAsync();
        var polyglot = TestImages.JpegWithCommentContaining(TestImages.ZipEndOfCentralDirectory());

        var refused = await media.UploadAsync(Sam, polyglot, declaredMediaType: "image/jpeg");

        Assert.Equal(MediaErrorCodes.UploadUnreadable, refused.Error!.Code);
        Assert.Equal(
            ImageRejections.ArchiveAppended,
            refused.Error.Extensions![MediaProblemExtensions.ImageRejection]);
    }

    [Fact]
    public async Task A_picture_with_too_many_pixels_is_refused_before_a_decoder_sees_it()
    {
        await using var media = await MediaHost.CreateAsync(options => options.MaxPixels = 10_000);

        var refused = await media.UploadAsync(Sam, TestImages.Png(800, 600));

        Assert.Equal(MediaErrorCodes.UploadDimensions, refused.Error!.Code);
        Assert.Equal(0, media.Scanner.Scans);
    }

    [Fact]
    public async Task A_picture_longer_than_the_longest_side_allowed_is_refused()
    {
        await using var media = await MediaHost.CreateAsync(options => options.MaxDimension = 500);

        var refused = await media.UploadAsync(Sam, TestImages.Png(800, 400));

        Assert.Equal(MediaErrorCodes.UploadDimensions, refused.Error!.Code);
    }

    [Fact]
    public async Task A_picture_too_small_to_make_renditions_of_is_refused()
    {
        await using var media = await MediaHost.CreateAsync(options => options.MinDimension = 200);

        var refused = await media.UploadAsync(Sam, TestImages.Png(300, 100));

        Assert.Equal(MediaErrorCodes.UploadDimensions, refused.Error!.Code);
    }

    [Fact]
    public async Task A_purpose_media_does_not_know_is_refused()
    {
        await using var media = await MediaHost.CreateAsync();

        var refused = await media.UploadAsync(Sam, TestImages.Png(400, 300), purpose: "wallpaper");

        Assert.Equal(MediaErrorCodes.UploadInvalid, refused.Error!.Code);
        Assert.Contains("purpose", refused.Error.FieldErrors.Keys);
        Assert.Equal(0, media.Scanner.Scans);
    }

    [Fact]
    public async Task A_description_longer_than_the_column_holds_is_refused_rather_than_truncated()
    {
        await using var media = await MediaHost.CreateAsync();

        var refused = await media.UploadAsync(
            Sam, TestImages.Png(400, 300), altText: new string('x', MediaAssetConfiguration.AltTextMaxLength + 1));

        Assert.Equal(MediaErrorCodes.UploadInvalid, refused.Error!.Code);
        Assert.Contains("altText", refused.Error.FieldErrors.Keys);
    }

    [Fact]
    public async Task Nobody_signed_in_cannot_upload()
    {
        await using var media = await MediaHost.CreateAsync();
        var bytes = TestImages.Png(400, 300);

        media.Caller.AccountId = null;
        var refused = await media.Media(facade => facade.UploadAsync(
            new UploadMediaViewModel(MediaPurposes.RecipePhoto, null, null, null),
            new UploadContent(new MemoryStream(bytes), "image/png", bytes.Length),
            CancellationToken.None));

        Assert.Equal(MediaErrorCodes.AssetNotFound, refused.Error!.Code);
        Assert.Empty(media.Store.Keys);
    }

    [Fact]
    public async Task A_service_acting_for_an_account_cannot_upload_on_its_behalf()
    {
        await using var media = await MediaHost.CreateAsync();
        var bytes = TestImages.Png(400, 300);

        // A service token, even one carrying an on-behalf-of account: uploading is a person's act.
        media.Caller.AccountId = Sam.ToString();
        media.Caller.ServiceName = "recipes";

        var refused = await media.Media(facade => facade.UploadAsync(
            new UploadMediaViewModel(MediaPurposes.RecipePhoto, null, null, null),
            new UploadContent(new MemoryStream(bytes), "image/png", bytes.Length),
            CancellationToken.None));

        Assert.Equal(MediaErrorCodes.AssetNotFound, refused.Error!.Code);
    }

    [Fact]
    public async Task Uploading_the_same_file_twice_answers_with_the_same_asset()
    {
        await using var media = await MediaHost.CreateAsync();
        var bytes = TestImages.Png(500, 400);

        var first = await media.UploadAsync(Sam, bytes);
        var second = await media.UploadAsync(Sam, bytes);

        Assert.True(second.Succeeded, second.Error?.Code);
        Assert.Equal(first.Value!.Id, second.Value!.Id);

        // One photograph, one original, and no second copy of the bytes.
        Assert.Equal(1, media.Store.CountIn(ObjectKeyGrammar.OriginalsContainer));
        Assert.Equal(1, await media.AssetCountAsync());
    }

    [Fact]
    public async Task Two_accounts_uploading_one_photograph_each_own_their_own_copy()
    {
        await using var media = await MediaHost.CreateAsync();
        var alex = Guid.Parse("0193a6c0-0000-7000-8000-00000000bbbb");
        var bytes = TestImages.Png(500, 400);

        var samsUpload = await media.UploadAsync(Sam, bytes);
        var alexsUpload = await media.UploadAsync(alex, bytes);

        // The checksum is matched within an account, so neither learns that the other has the same picture.
        Assert.NotEqual(samsUpload.Value!.Id, alexsUpload.Value!.Id);
        Assert.Equal(2, media.Store.CountIn(ObjectKeyGrammar.OriginalsContainer));
    }

    [Fact]
    public async Task An_upload_whose_work_was_lost_is_asked_for_again_on_a_retry()
    {
        await using var media = await MediaHost.CreateAsync();
        var bytes = TestImages.Png(500, 400);

        var first = await media.UploadAsync(Sam, bytes);

        // The request died before the command left: the row and the bytes are there, the work is not.
        await media.Host.LoseUnsentMessagesAsync();
        Assert.Empty(await media.Host.OutboxAsync());

        var retry = await media.UploadAsync(Sam, bytes);

        Assert.Equal(first.Value!.Id, retry.Value!.Id);
        var asked = Assert.Single(await media.Host.OutboxAsync());
        Assert.Equal("Media.ProcessAsset.v1", asked.EventType);
    }

    [Fact]
    public async Task An_upload_whose_bytes_could_not_be_stored_leaves_no_row_and_no_bytes_behind()
    {
        await using var media = await MediaHost.CreateAsync();
        media.Store.Unavailable = true;

        var refused = await media.UploadAsync(Sam, TestImages.Png(400, 300));

        Assert.Equal(MediaErrorCodes.StorageUnavailable, refused.Error!.Code);

        // An asset whose original is missing is nothing anyone could be shown, so it is taken back — and the asset's
        // prefix is swept first, because a write that reached storage and lost its answer leaves bytes that nothing
        // would name once the row has gone.
        Assert.Equal(0, await media.AssetCountAsync());
        Assert.Empty(media.Store.Keys);
        Assert.Empty(await media.Host.OutboxAsync());
    }

    [Fact]
    public async Task A_write_that_reached_storage_but_lost_its_answer_leaves_nothing_behind()
    {
        await using var media = await MediaHost.CreateAsync();

        // The bytes land and the answer does not: the store has the object and the caller is told it failed.
        media.Store.FailAfterWriting = true;

        var refused = await media.UploadAsync(Sam, TestImages.Png(400, 300));

        Assert.Equal(MediaErrorCodes.StorageUnavailable, refused.Error!.Code);
        Assert.Equal(0, await media.AssetCountAsync());

        // The object the lost write left is gone too, which is what "nothing was kept" has to mean.
        Assert.Empty(media.Store.Keys);
    }

    [Fact]
    public async Task The_same_file_for_a_different_purpose_is_its_own_picture()
    {
        await using var media = await MediaHost.CreateAsync();
        var bytes = TestImages.Png(500, 400);

        var recipe = await media.UploadAsync(Sam, bytes, MediaPurposes.RecipePhoto);
        var profile = await media.UploadAsync(Sam, bytes, MediaPurposes.ProfilePhoto);

        // Answering the second with the first would quietly give it the wrong purpose and the first's words.
        Assert.NotEqual(recipe.Value!.Id, profile.Value!.Id);
        Assert.Equal(MediaPurposes.ProfilePhoto, profile.Value.Purpose);
        Assert.Equal(2, media.Store.CountIn(ObjectKeyGrammar.OriginalsContainer));
    }

    [Fact]
    public async Task A_refused_picture_can_be_uploaded_again()
    {
        await using var media = await MediaHost.CreateAsync();
        var bytes = TestImages.Png(500, 400);

        var first = await media.UploadAsync(Sam, bytes);
        await media.RejectAsync(first.Value!.Id, MediaRejectionReasons.Undecodable);

        var again = await media.UploadAsync(Sam, bytes);

        // A rejected asset's bytes are unusable, so matching on them would refuse this file for ever.
        Assert.True(again.Succeeded, again.Error?.Code);
        Assert.NotEqual(first.Value.Id, again.Value!.Id);
        Assert.Equal(MediaAssetStatuses.Scanned, again.Value.Status);
    }
}
