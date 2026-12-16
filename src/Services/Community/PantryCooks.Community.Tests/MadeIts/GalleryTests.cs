using Microsoft.EntityFrameworkCore;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Community.Contracts;
using PantryCooks.Community.Domain.Managers.MadeIts;
using PantryCooks.Community.Domain.Managers.Moderation;
using PantryCooks.Community.Tests.Support;
using PantryCooks.Media.Contracts;

namespace PantryCooks.Community.Tests.MadeIts;

/// <summary>
/// The photographs on a check-in and the gallery they reach (CM-04, RP.3.8): the pipeline is the only way in, a cook
/// shows their own pictures, and a moderator sees them before anybody else does.
/// </summary>
public class GalleryTests
{
    [Fact]
    public async Task A_picture_another_account_uploaded_is_refused()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();
        var cook = Guid.CreateVersion7();
        var stranger = Guid.CreateVersion7();
        await host.PublishRecipeAsync(recipeId);

        var theirs = await host.PictureAsync(stranger);

        var written = await host.MyMadeItAs(cook, madeIts => madeIts.WriteAsync(
            recipeId, new WriteMadeItViewModel(null, [theirs]), CancellationToken.None));

        Assert.False(written.Succeeded);
        Assert.Equal(CommunityErrorCodes.MadeItPictureNotReady, written.Error!.Code);
    }

    [Fact]
    public async Task A_picture_that_was_never_there_is_refused_with_the_same_words()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();
        var cook = Guid.CreateVersion7();
        await host.PublishRecipeAsync(recipeId);

        var written = await host.MyMadeItAs(cook, madeIts => madeIts.WriteAsync(
            recipeId, new WriteMadeItViewModel(null, [Guid.CreateVersion7()]), CancellationToken.None));

        Assert.False(written.Succeeded);

        // The same answer as a stranger's picture: a route that told those apart would say whose pictures exist
        // (PC-310's rule).
        Assert.Equal(CommunityErrorCodes.MadeItPictureNotReady, written.Error!.Code);
    }

    [Fact]
    public async Task A_recipe_photograph_is_not_a_check_ins_picture()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();
        var cook = Guid.CreateVersion7();
        await host.PublishRecipeAsync(recipeId);

        // Uploaded by the same account, ready, and for a recipe of theirs — which is not a picture of this dish, and
        // Community does not project it at all.
        var hero = Guid.CreateVersion7();
        await host.ReadyPictureAsync(hero, cook, MediaPurposes.RecipePhoto);

        var written = await host.MyMadeItAs(cook, madeIts => madeIts.WriteAsync(
            recipeId, new WriteMadeItViewModel(null, [hero]), CancellationToken.None));

        Assert.False(written.Succeeded);
        Assert.Equal(CommunityErrorCodes.MadeItPictureNotReady, written.Error!.Code);

        var projected = await host.Host.QueryAsync(context =>
            context.Set<CommunityPicture>().AsNoTracking().CountAsync());

        Assert.Equal(0, projected);
    }

    [Fact]
    public async Task A_passed_check_in_draws_its_pictures_from_Communitys_own_projection()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();
        var cook = Guid.CreateVersion7();

        var assetId = await host.PictureAsync(cook);
        await host.CheckedInAsync(recipeId, cook, "With a photograph.", [assetId]);

        var item = await host.QueuedMadeItAsync(cook);
        await host.DecideAsync(item!.Id, item.Version, ModerationDecisions.Approved);

        var shown = Assert.Single((await host.GalleryAsync(recipeId)).MadeIts);
        var picture = Assert.Single(shown.Photos);

        Assert.Equal(assetId, picture.AssetId);
        Assert.Equal(1600, picture.Width);
        Assert.Equal(1200, picture.Height);
        Assert.Equal("A bowl of soup", picture.AltText);

        // A source per format, best first, each carrying the srcset the page writes verbatim and a URL built from
        // Media's own route: Community stores no byte and serves none.
        Assert.Equal(["avif", "webp", "jpeg"], shown.Photos[0].Sources.Select(source => source.Format));
        Assert.All(picture.Sources, source => Assert.Contains(MediaRoutes.RenditionRoute, source.Srcset, StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_moderator_sees_the_note_and_every_photograph()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();
        var cook = Guid.CreateVersion7();

        var first = await host.PictureAsync(cook);
        var second = await host.PictureAsync(cook);
        await host.CheckedInAsync(recipeId, cook, "Two pictures of it.", [first, second]);

        var item = await host.QueuedMadeItAsync(cook);
        var detail = await host.Moderation(moderation => moderation.GetAsync(item!.Id, CancellationToken.None));

        Assert.True(detail.Succeeded, detail.Error?.Code);

        var madeIt = detail.Value!.MadeIt;
        Assert.NotNull(madeIt);
        Assert.Equal("Two pictures of it.", madeIt.Note);
        Assert.Equal(MadeItContentStates.Pending, madeIt.ContentState);
        Assert.Equal(recipeId, madeIt.RecipeId);
        Assert.Equal("A cook's soup", madeIt.RecipeTitle);

        // Every picture of the reading being judged, in the author's own order and drawn: a photograph nobody could
        // see would be a rubber stamp.
        Assert.Equal([first, second], madeIt.Photos.Select(photo => photo.AssetId));
        Assert.All(madeIt.Photos, photo => Assert.NotEmpty(photo.Sources));
    }

    [Fact]
    public async Task A_check_in_with_no_note_says_what_its_pictures_are_of()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();
        var cook = Guid.CreateVersion7();

        var assetId = await host.PictureAsync(cook);
        await host.CheckedInAsync(recipeId, cook, null, [assetId]);

        var item = await host.QueuedMadeItAsync(cook);

        Assert.NotNull(item);
        Assert.Equal("A photograph of A cook's soup", item.Title);
    }

    [Fact]
    public async Task A_refusal_keeps_the_count_and_shows_nothing()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();
        var cook = Guid.CreateVersion7();

        var assetId = await host.PictureAsync(cook);
        await host.CheckedInAsync(recipeId, cook, "Not a picture of this at all.", [assetId]);

        var item = await host.QueuedMadeItAsync(cook);
        var decided = await host.DecideAsync(
            item!.Id, item.Version, ModerationDecisions.Rejected, "That photograph is not of this dish.");

        Assert.True(decided.Succeeded, decided.Error?.Code);

        var gallery = await host.GalleryAsync(recipeId);
        Assert.Empty(gallery.MadeIts);

        // The cook did make it; the refusal was about what they showed.
        Assert.Equal(1, gallery.Figures.MadeItCount);
        Assert.Equal(0, gallery.Figures.GalleryCount);

        // And the author is shown the moderator's words on their own read.
        var mine = await host.MyMadeItAs(cook, madeIts => madeIts.ReadAsync(recipeId, CancellationToken.None));
        Assert.Equal(MadeItContentStates.Rejected, mine.Value!.ContentState);
        Assert.Equal("That photograph is not of this dish.", mine.Value.Reason);
    }

    [Fact]
    public async Task An_edit_leaves_the_published_card_in_the_gallery_until_the_new_one_is_passed()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();
        var cook = Guid.CreateVersion7();

        await host.CheckedInAsync(recipeId, cook, "The words a moderator passed.");
        var first = await host.QueuedMadeItAsync(cook);
        await host.DecideAsync(first!.Id, first.Version, ModerationDecisions.Approved);

        var edited = await host.MyMadeItAs(cook, madeIts => madeIts.WriteAsync(
            recipeId, new WriteMadeItViewModel("Rewritten, and waiting.", null), CancellationToken.None));

        Assert.True(edited.Succeeded, edited.Error?.Code);
        Assert.Equal(MadeItContentStates.Pending, edited.Value!.ContentState);

        // The gallery still shows the reading that was passed (RC-11's rule, PC-325): an edit is never a way to take
        // approved content down without a decision, and the page never empties while somebody is typing.
        var shown = Assert.Single((await host.GalleryAsync(recipeId)).MadeIts);
        Assert.Equal("The words a moderator passed.", shown.Note);
        Assert.Equal(1, (await host.GalleryAsync(recipeId)).Figures.GalleryCount);
    }

    [Fact]
    public async Task One_check_in_is_one_question_in_the_queue()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();
        var cook = Guid.CreateVersion7();

        await host.CheckedInAsync(recipeId, cook, "The first wording.");
        await host.CheckedInAsync(recipeId, cook, "The second wording.", publishRecipe: false);

        var waiting = await host.Moderation(moderation =>
            moderation.ListAsync(null, ModerationKinds.MadeIt, null, null, null, CancellationToken.None));

        Assert.True(waiting.Succeeded, waiting.Error?.Code);

        // The stale question goes, so a moderator is never shown two rows for one check-in and never approves the
        // one that is no longer there (PC-335's rule).
        var item = Assert.Single(waiting.Value!.Items);
        Assert.Equal("The second wording.", item.Title);
    }

    [Fact]
    public async Task A_decision_about_content_that_has_moved_on_changes_nothing()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();
        var cook = Guid.CreateVersion7();

        await host.CheckedInAsync(recipeId, cook, "What the moderator read.");
        var item = await host.QueuedMadeItAsync(cook);

        // The author rewrites it before the decision lands. The item is withdrawn and a new one queued, so the
        // moderator's decision is about a reading nothing holds any more.
        await host.CheckedInAsync(recipeId, cook, "What the author wrote next.", publishRecipe: false);

        var decided = await host.DecideAsync(item!.Id, item.Version, ModerationDecisions.Approved);

        // The item itself is gone, so the decision finds nothing — and nothing reached the gallery.
        Assert.False(decided.Succeeded);
        Assert.Equal(CommunityErrorCodes.ItemNotFound, decided.Error!.Code);
        Assert.Empty((await host.GalleryAsync(recipeId)).MadeIts);
    }

    [Fact]
    public async Task The_gallery_pages_and_the_cursor_is_opaque()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();
        await host.PublishRecipeAsync(recipeId);

        for (var i = 0; i < 3; i++)
        {
            var cook = Guid.CreateVersion7();
            await host.CheckedInAsync(recipeId, cook, $"Cook {i} made it.", publishRecipe: false);
            var item = await host.QueuedMadeItAsync(cook);
            await host.DecideAsync(item!.Id, item.Version, ModerationDecisions.Approved);
            host.Host.Clock.Advance(TimeSpan.FromMinutes(1));
        }

        var first = await host.GalleryAsync(recipeId, limit: 2);
        Assert.Equal(2, first.MadeIts.Count);
        Assert.NotNull(first.NextCursor);

        var second = await host.GalleryAsync(recipeId, first.NextCursor, 2);
        Assert.Single(second.MadeIts);
        Assert.Null(second.NextCursor);

        Assert.Empty(first.MadeIts.Select(madeIt => madeIt.Id).Intersect(second.MadeIts.Select(madeIt => madeIt.Id)));
    }

    [Fact]
    public async Task A_cursor_this_page_did_not_write_is_said_rather_than_answered()
    {
        await using var host = await CommunityHost.CreateAsync();

        var read = await host.MadeIts(madeIts =>
            madeIts.ReadAsync(Guid.CreateVersion7(), "not-a-cursor", null, CancellationToken.None));

        Assert.False(read.Succeeded);
        Assert.Equal(CommunityErrorCodes.CursorInvalid, read.Error!.Code);
    }

    [Fact]
    public async Task A_duplicate_picture_delivery_is_completed_and_an_older_one_is_ignored()
    {
        await using var host = await CommunityHost.CreateAsync();
        var cook = Guid.CreateVersion7();
        var assetId = Guid.CreateVersion7();

        var messageId = Guid.CreateVersion7();

        Assert.Equal(
            DeliveryKind.Completed,
            (await host.ReadyPictureAsync(
                assetId, cook, altText: "The first reading.",
                envelope: envelope => envelope.MessageId = messageId)).Kind);

        // The same message again: the inbox completes the second without running the handler.
        Assert.Equal(
            DeliveryKind.Completed,
            (await host.ReadyPictureAsync(
                assetId, cook, altText: "Never written.",
                envelope: envelope => envelope.MessageId = messageId)).Kind);

        Assert.Equal(1, await host.Host.InboxCountAsync());

        // And one published earlier than the row holds is ignored by the projection itself.
        var earlier = await host.ReadyPictureAsync(
            assetId, cook, altText: "Older, so ignored.",
            envelope: envelope => envelope.OccurredAt = host.Host.Clock.UtcNow.AddMinutes(-10));

        Assert.Equal(DeliveryKind.Completed, earlier.Kind);

        var held = await host.Host.QueryAsync(context => context.Set<CommunityPicture>().AsNoTracking()
            .SingleAsync(picture => picture.AssetId == assetId));

        Assert.Equal("The first reading.", held.AltText);
    }
}
