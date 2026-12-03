using PantryCooks.Media.Domain.Managers.Assets;
using PantryCooks.Media.Domain.Managers.Storage;
using PantryCooks.Media.Tests.Support;

namespace PantryCooks.Media.Tests.DataRights;

/// <summary>
/// Media's part of an account's deletion (PC-53): every picture it held is gone, bytes and rows, and Identity is
/// told so.
/// </summary>
public class AccountErasureTests
{
    private static readonly Guid Sam = Guid.Parse("0193a6c0-0000-7000-8000-00000000aaaa");

    [Fact]
    public async Task Erasing_an_account_deletes_its_rows_its_originals_and_its_renditions()
    {
        await using var media = await MediaHost.CreateAsync();

        await media.UploadedAndRenderedAsync(Sam, TestImages.Png(800, 600));

        Assert.Equal(1, media.Store.CountIn(ObjectKeyGrammar.OriginalsContainer));
        Assert.True(media.Store.CountIn(ObjectKeyGrammar.RenditionsContainer) > 0);

        var erased = await media.EraseAsync(Sam);

        Assert.Equal(1, erased);
        Assert.Equal(0, await media.AssetCountAsync());
        Assert.Equal(0, await media.RenditionCountAsync());

        // An erasure that left the pictures in storage would not be one.
        Assert.Empty(media.Store.Keys);
    }

    [Fact]
    public async Task Erasing_an_account_publishes_medias_answer_through_the_outbox()
    {
        await using var media = await MediaHost.CreateAsync();

        await media.UploadedAndRenderedAsync(Sam, TestImages.Png(600, 450));
        await media.EraseAsync(Sam);

        var answer = Assert.Single(
            await media.Host.OutboxAsync(),
            row => row.EventType == "Media.AccountDataErased.v1");

        Assert.Equal("media-events", answer.Destination);
        Assert.Equal(Sam.ToString(), answer.AccountId);

        // The event carries the account and an instant, and nothing about the pictures.
        Assert.DoesNotContain("objectKey", answer.Body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("altText", answer.Body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task An_account_with_no_pictures_still_answers()
    {
        await using var media = await MediaHost.CreateAsync();

        // Identity is owed a reply from every participant, and "nothing to erase" is a complete answer (PC-53).
        var erased = await media.EraseAsync(Sam);

        Assert.Equal(0, erased);
        Assert.Single(await media.Host.OutboxAsync(), row => row.EventType == "Media.AccountDataErased.v1");
    }

    [Fact]
    public async Task Erasing_the_same_account_twice_erases_nothing_more_and_answers_again()
    {
        await using var media = await MediaHost.CreateAsync();

        await media.UploadedAndRenderedAsync(Sam, TestImages.Png(600, 450));

        Assert.Equal(1, await media.EraseAsync(Sam));
        Assert.Equal(0, await media.EraseAsync(Sam));

        Assert.Empty(media.Store.Keys);
        Assert.Equal(2, (await media.Host.OutboxAsync()).Count(row => row.EventType == "Media.AccountDataErased.v1"));
    }

    [Fact]
    public async Task Erasing_an_account_takes_its_sent_messages_with_it()
    {
        await using var media = await MediaHost.CreateAsync();

        await media.UploadAsync(Sam, TestImages.Png(600, 450));
        await media.Host.DispatchAsync();

        var before = await media.Host.OutboxAsync();
        Assert.Single(before, row => row.EventType == "Media.ProcessAsset.v1");

        await media.EraseAsync(Sam);

        var after = await media.Host.OutboxAsync();

        // The sent command about the account is deleted; the erasure's own answer is what is left to go
        // (TransportDataErasure).
        Assert.DoesNotContain(after, row => row.EventType == "Media.ProcessAsset.v1");
        Assert.Single(after, row => row.EventType == "Media.AccountDataErased.v1");
    }

    [Fact]
    public async Task An_account_id_that_is_not_one_is_refused_rather_than_erasing_nothing_quietly()
    {
        await using var media = await MediaHost.CreateAsync();

        await Assert.ThrowsAsync<ArgumentException>(() => media.EraseAsync("not-an-account"));
    }

    [Fact]
    public async Task A_rejected_assets_bytes_are_erased_too()
    {
        await using var media = await MediaHost.CreateAsync();

        var uploaded = await media.UploadAsync(Sam, TestImages.Png(600, 450));
        await media.RejectAsync(uploaded.Value!.Id, MediaRejectionReasons.Undecodable);

        await media.EraseAsync(Sam);

        Assert.Empty(media.Store.Keys);
        Assert.Equal(0, await media.AssetCountAsync());
    }
}
