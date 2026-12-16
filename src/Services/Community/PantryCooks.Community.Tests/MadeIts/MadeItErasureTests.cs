using Microsoft.EntityFrameworkCore;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Community.Contracts;
using PantryCooks.Community.Domain.Managers.MadeIts;
using PantryCooks.Community.Tests.Support;

namespace PantryCooks.Community.Tests.MadeIts;

/// <summary>
/// What an account's deletion does to its check-ins and the photographs on them (CM-04, RP.3.8): the rows stay and
/// lose whom they name, an unpublished note goes with the account, and the pictures go because Media deletes the
/// bytes.
/// </summary>
public class MadeItErasureTests
{
    [Fact]
    public async Task A_deletion_clears_the_author_and_keeps_the_count_and_the_passed_note()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();
        var cook = Guid.CreateVersion7();

        await host.CheckedInAsync(recipeId, cook, "The words a moderator passed.");
        var item = await host.QueuedMadeItAsync(cook);
        await host.DecideAsync(item!.Id, item.Version, ModerationDecisions.Approved);

        Assert.Equal(DeliveryKind.Completed, (await host.DeliverDeletionAsync(cook.ToString())).Kind);

        var row = await host.Host.QueryAsync(context => context.Set<RecipeMadeIt>().AsNoTracking()
            .SingleAsync(madeIt => madeIt.RecipeId == recipeId));

        Assert.Null(row.AuthorAccountId);
        Assert.Equal("The words a moderator passed.", row.PublishedNote);
        Assert.Null(row.ContentReason);

        // The gallery keeps the card without a byline, and the count does not move because somebody left.
        var gallery = await host.GalleryAsync(recipeId);
        Assert.Equal("The words a moderator passed.", Assert.Single(gallery.MadeIts).Note);
        Assert.Equal(1, gallery.Figures.MadeItCount);
    }

    [Fact]
    public async Task A_deletion_takes_a_note_nobody_passed()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();
        var cook = Guid.CreateVersion7();

        await host.CheckedInAsync(recipeId, cook, "Waiting for a moderator, and now nobody's to fix.");

        Assert.Equal(DeliveryKind.Completed, (await host.DeliverDeletionAsync(cook.ToString())).Kind);

        var row = await host.Host.QueryAsync(context => context.Set<RecipeMadeIt>().AsNoTracking()
            .SingleAsync(madeIt => madeIt.RecipeId == recipeId));

        // A note nobody has passed is one nobody may ever read, and one whose author is gone is a note nobody can fix
        // or publish (PC-334's rule, PC-308's).
        Assert.Null(row.Note);
        Assert.Null(row.PublishedNote);
        Assert.Equal(MadeItContentStates.None, row.ContentState);
        Assert.Null(row.AuthorAccountId);
    }

    [Fact]
    public async Task A_deletion_takes_the_photographs_and_leaves_the_words()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();
        var cook = Guid.CreateVersion7();

        var assetId = await host.PictureAsync(cook);
        await host.CheckedInAsync(recipeId, cook, "Words and a picture.", [assetId]);

        var item = await host.QueuedMadeItAsync(cook);
        await host.DecideAsync(item!.Id, item.Version, ModerationDecisions.Approved);

        Assert.Single(Assert.Single((await host.GalleryAsync(recipeId)).MadeIts).Photos);

        Assert.Equal(DeliveryKind.Completed, (await host.DeliverDeletionAsync(cook.ToString())).Kind);

        // Media deletes the bytes, so the card keeps its words and loses its picture rather than pointing at nothing.
        var shown = Assert.Single((await host.GalleryAsync(recipeId)).MadeIts);
        Assert.Equal("Words and a picture.", shown.Note);
        Assert.Empty(shown.Photos);

        var pictures = await host.Host.QueryAsync(context =>
            context.Set<CommunityPicture>().AsNoTracking().CountAsync());

        var renditions = await host.Host.QueryAsync(context =>
            context.Set<CommunityPictureRendition>().AsNoTracking().CountAsync());

        Assert.Equal(0, pictures);
        Assert.Equal(0, renditions);
    }

    [Fact]
    public async Task A_card_left_with_nothing_to_show_leaves_the_gallery()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();
        var cook = Guid.CreateVersion7();

        var assetId = await host.PictureAsync(cook);
        await host.CheckedInAsync(recipeId, cook, null, [assetId]);

        var item = await host.QueuedMadeItAsync(cook);
        await host.DecideAsync(item!.Id, item.Version, ModerationDecisions.Approved);

        Assert.Equal(1, (await host.GalleryAsync(recipeId)).Figures.GalleryCount);

        Assert.Equal(DeliveryKind.Completed, (await host.DeliverDeletionAsync(cook.ToString())).Kind);

        // A card with no note and no picture is a blank card, so it leaves the gallery — and the figure that
        // describes the gallery leaves with it. The check-in still counts.
        var gallery = await host.GalleryAsync(recipeId);
        Assert.Empty(gallery.MadeIts);
        Assert.Equal(0, gallery.Figures.GalleryCount);
        Assert.Equal(1, gallery.Figures.MadeItCount);
    }

    [Fact]
    public async Task A_picture_that_arrives_after_the_erasure_is_never_projected()
    {
        await using var host = await CommunityHost.CreateAsync();
        var cook = Guid.CreateVersion7();

        Assert.Equal(DeliveryKind.Completed, (await host.DeliverDeletionAsync(cook.ToString())).Kind);

        // Media's worker publishes MediaReady independently of Identity's deletion, so one can arrive afterwards. The
        // tombstone is what refuses it (PC-101's rule): without it the picture would be projected back, credit line
        // and all, after Identity had been told Community was finished.
        var delivered = await host.ReadyPictureAsync(Guid.CreateVersion7(), cook);
        Assert.Equal(DeliveryKind.Completed, delivered.Kind);

        var pictures = await host.Host.QueryAsync(context =>
            context.Set<CommunityPicture>().AsNoTracking().CountAsync());

        Assert.Equal(0, pictures);

        var tombstones = await host.Host.QueryAsync(context =>
            context.Set<CommunityAccountErasure>().AsNoTracking().CountAsync(row => row.AccountId == cook));

        Assert.Equal(1, tombstones);
    }

    [Fact]
    public async Task Another_accounts_check_ins_and_pictures_are_untouched()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();
        var going = Guid.CreateVersion7();
        var staying = Guid.CreateVersion7();

        var theirs = await host.PictureAsync(staying);
        await host.CheckedInAsync(recipeId, going, "Going.");
        await host.CheckedInAsync(recipeId, staying, "Staying.", [theirs], publishRecipe: false);

        Assert.Equal(DeliveryKind.Completed, (await host.DeliverDeletionAsync(going.ToString())).Kind);

        var mine = await host.MyMadeItAs(staying, madeIts => madeIts.ReadAsync(recipeId, CancellationToken.None));

        Assert.True(mine.Succeeded, mine.Error?.Code);
        Assert.Equal("Staying.", mine.Value!.Note);
        Assert.Equal(theirs, Assert.Single(mine.Value.Photos).AssetId);
        Assert.Equal(2, mine.Value.Figures.MadeItCount);
    }

    [Fact]
    public async Task An_account_that_never_made_anything_still_answers()
    {
        await using var host = await CommunityHost.CreateAsync();

        Assert.Equal(DeliveryKind.Completed, (await host.DeliverDeletionAsync(Guid.CreateVersion7().ToString())).Kind);

        // Identity is owed a reply from every participating service, and "nothing to erase" is a complete answer.
        Assert.Contains(await host.EventsAsync(), row => row.EventType == "Community.AccountDataErased.v1");
    }
}
