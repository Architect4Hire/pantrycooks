using PantryCooks.Media.Domain.Managers.Assets;
using PantryCooks.Media.Domain.Managers.Storage;
using PantryCooks.Media.Tests.Support;

namespace PantryCooks.Media.Tests.Uploads;

/// <summary>
/// Two accounts, A and B (<c>.claude/rules/tenancy.md</c>, "Required tests"). An asset is published content with an
/// author rather than an account-owned row, so there is no query filter to lean on: these are the tests that say
/// the repository's two shapes of read are the whole story.
/// </summary>
public class IsolationTests
{
    private static readonly Guid Sam = Guid.Parse("0193a6c0-0000-7000-8000-00000000aaaa");

    private static readonly Guid Alex = Guid.Parse("0193a6c0-0000-7000-8000-00000000bbbb");

    [Fact]
    public async Task One_accounts_upload_is_not_readable_by_another_before_it_is_ready()
    {
        await using var media = await MediaHost.CreateAsync();

        var samsUpload = await media.UploadAsync(Sam, TestImages.Png(600, 450));

        media.Caller.AccountId = Alex.ToString();
        var refused = await media.Media(facade => facade.GetAsync(samsUpload.Value!.Id, CancellationToken.None));

        Assert.Equal(MediaErrorCodes.AssetNotFound, refused.Error!.Code);
    }

    [Fact]
    public async Task A_rejected_asset_is_not_readable_by_another_account_at_all()
    {
        await using var media = await MediaHost.CreateAsync();

        var samsUpload = await media.UploadAsync(Sam, TestImages.Png(600, 450));
        var command = await media.DispatchedCommandAsync();
        var version = await media.VersionOfAsync(command.AssetId);
        media.Store.Forget(ObjectKeyGrammar.OriginalsContainer, version.ObjectKey);
        await media.RenderAsync(command.AssetId, command.AssetVersionId, Sam);

        media.Caller.AccountId = Alex.ToString();
        var refused = await media.Media(facade => facade.GetAsync(samsUpload.Value!.Id, CancellationToken.None));

        // Its owner sees the reason; everyone else is told the same thing as for a picture that never existed.
        Assert.Equal(MediaErrorCodes.AssetNotFound, refused.Error!.Code);
    }

    [Fact]
    public async Task A_rendition_of_an_asset_that_is_not_ready_is_not_served_to_anyone()
    {
        await using var media = await MediaHost.CreateAsync();

        var ready = await media.UploadedAndRenderedAsync(Sam, TestImages.Png(600, 450));
        var renditionId = ready.Sources[0].Renditions[0].Id;

        // It is served while the asset is ready...
        media.Caller.AccountId = null;
        var served = await media.Media(facade => facade.GetRenditionAsync(renditionId, CancellationToken.None));
        Assert.True(served.Succeeded, served.Error?.Code);

        // ...and not once it is not, even to the owner, and even knowing the id.
        await media.RejectAsync(ready.Id, MediaRejectionReasons.Undecodable);

        foreach (var caller in new[] { null, Sam.ToString(), Alex.ToString() })
        {
            media.Caller.AccountId = caller;
            var refused = await media.Media(facade => facade.GetRenditionAsync(renditionId, CancellationToken.None));
            Assert.Equal(MediaErrorCodes.RenditionNotFound, refused.Error!.Code);
        }
    }

    [Fact]
    public async Task A_ready_assets_renditions_are_served_to_a_visitor_who_is_not_signed_in()
    {
        await using var media = await MediaHost.CreateAsync();

        var ready = await media.UploadedAndRenderedAsync(Sam, TestImages.Png(600, 450));

        // A recipe page is public, so its pictures are: this is what makes an asset published content rather than
        // account-owned (.claude/rules/tenancy.md).
        media.Caller.AccountId = null;
        var anyone = await media.Media(facade => facade.GetAsync(ready.Id, CancellationToken.None));

        Assert.True(anyone.Succeeded, anyone.Error?.Code);
        Assert.NotEmpty(anyone.Value!.Sources);
    }

    [Fact]
    public async Task An_asset_media_does_not_have_answers_the_same_way_as_one_belonging_to_someone_else()
    {
        await using var media = await MediaHost.CreateAsync();

        var samsUpload = await media.UploadAsync(Sam, TestImages.Png(600, 450));

        media.Caller.AccountId = Alex.ToString();
        var someoneElses = await media.Media(facade => facade.GetAsync(samsUpload.Value!.Id, CancellationToken.None));
        var nothing = await media.Media(facade => facade.GetAsync(Guid.NewGuid(), CancellationToken.None));

        Assert.Equal(someoneElses.Error!.Code, nothing.Error!.Code);
        Assert.Equal(someoneElses.Error.Message, nothing.Error.Message);
    }

    [Fact]
    public async Task Erasing_one_account_leaves_the_other_untouched()
    {
        await using var media = await MediaHost.CreateAsync();

        var sams = await media.UploadedAndRenderedAsync(Sam, TestImages.Png(600, 450));
        var alexs = await media.UploadedAndRenderedAsync(Alex, TestImages.Png(500, 500));

        var samsKeys = media.Store.Keys.Count;
        Assert.True(samsKeys > 0);

        await media.EraseAsync(Sam);

        media.Caller.AccountId = Sam.ToString();
        Assert.Equal(
            MediaErrorCodes.AssetNotFound,
            (await media.Media(facade => facade.GetAsync(sams.Id, CancellationToken.None))).Error!.Code);

        media.Caller.AccountId = Alex.ToString();
        var survivor = await media.Media(facade => facade.GetAsync(alexs.Id, CancellationToken.None));
        Assert.True(survivor.Succeeded, survivor.Error?.Code);
        Assert.NotEmpty(survivor.Value!.Sources);

        // And Alex's bytes are still there to serve.
        foreach (var rendition in survivor.Value.Sources.SelectMany(source => source.Renditions))
        {
            Assert.NotEmpty(await media.ReadRenditionBytesAsync(rendition.Id));
        }
    }
}
