using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PantryCooks.Community.Contracts;
using PantryCooks.Community.Domain.Managers.MadeIts;
using PantryCooks.Community.Domain.Managers.Moderation;
using PantryCooks.Community.Domain.Managers.Reviews;
using PantryCooks.Community.Tests.Support;
using PantryCooks.Media.Contracts;

namespace PantryCooks.Community.Tests.MadeIts;

/// <summary>
/// What a check-in is (CM-04, RP.3.8): one per account per recipe per day, counting at once, with a note and
/// photographs a moderator passes before the gallery shows them.
/// </summary>
public class CheckInTests
{
    [Fact]
    public async Task A_check_in_counts_at_once_and_its_content_waits()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();
        var cook = Guid.CreateVersion7();

        var mine = await host.CheckedInAsync(recipeId, cook, "It went well.");

        // The count is the recipe's from the moment the check-in is written (PC-336): there is nothing in "I made
        // this" for a moderator to judge.
        Assert.Equal(1, mine.Figures.MadeItCount);
        Assert.Equal(1, mine.TimesMade);

        // What it shows waits for a person.
        Assert.Equal(MadeItContentStates.Pending, mine.ContentState);
        Assert.Equal(0, mine.Figures.GalleryCount);

        var gallery = await host.GalleryAsync(recipeId);
        Assert.Equal(1, gallery.Figures.MadeItCount);
        Assert.Empty(gallery.MadeIts);
    }

    [Fact]
    public async Task A_bare_check_in_is_never_queued()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();
        var cook = Guid.CreateVersion7();

        var mine = await host.CheckedInAsync(recipeId, cook);

        Assert.Equal(MadeItContentStates.None, mine.ContentState);
        Assert.Equal(1, mine.Figures.MadeItCount);
        Assert.Null(await host.QueuedMadeItAsync(cook));
    }

    [Fact]
    public async Task One_check_in_per_account_per_recipe_per_day()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();
        var cook = Guid.CreateVersion7();

        var first = await host.CheckedInAsync(recipeId, cook, "First go.");
        var second = await host.CheckedInAsync(recipeId, cook, "Changed my mind about the salt.", publishRecipe: false);

        // The same row: the replace is the operation, and the count did not move twice.
        Assert.Equal(first.Id, second.Id);
        Assert.Equal(1, second.Figures.MadeItCount);
        Assert.Equal(1, second.TimesMade);
        Assert.Equal("Changed my mind about the salt.", second.Note);

        var rows = await host.Host.QueryAsync(context => context.Set<RecipeMadeIt>().AsNoTracking()
            .CountAsync(madeIt => madeIt.RecipeId == recipeId && madeIt.AuthorAccountId == cook));

        Assert.Equal(1, rows);
    }

    [Fact]
    public async Task Making_it_again_on_another_day_is_a_second_check_in()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();
        var cook = Guid.CreateVersion7();

        await host.CheckedInAsync(recipeId, cook, "In January.");

        host.Host.Clock.Advance(TimeSpan.FromDays(60));

        var again = await host.CheckedInAsync(recipeId, cook, "In March.", publishRecipe: false);

        Assert.Equal(2, again.Figures.MadeItCount);
        Assert.Equal(2, again.TimesMade);

        // The day's own check-in is what the panel reads, so the March one is what it answers.
        Assert.Equal("In March.", again.Note);
    }

    [Fact]
    public async Task A_recipe_that_is_not_public_takes_no_check_in()
    {
        await using var host = await CommunityHost.CreateAsync();
        var cook = Guid.CreateVersion7();

        var written = await host.MyMadeItAs(cook, madeIts => madeIts.WriteAsync(
            Guid.CreateVersion7(), new WriteMadeItViewModel("I made it.", null), CancellationToken.None));

        Assert.False(written.Succeeded);
        Assert.Equal(CommunityErrorCodes.MadeItRecipeNotFound, written.Error!.Code);
    }

    [Fact]
    public async Task A_hidden_recipe_takes_no_check_in_and_shows_no_gallery()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();
        var cook = Guid.CreateVersion7();

        var checkedIn = await host.CheckedInAsync(recipeId, cook, "Lovely.");
        var item = await host.QueuedMadeItAsync(cook);
        await host.DecideAsync(item!.Id, item.Version, ModerationDecisions.Approved);

        Assert.Single((await host.GalleryAsync(recipeId)).MadeIts);

        await host.HideRecipeAsync(recipeId);

        // Hidden content answers nothing publicly, figures included (PC-333's rule).
        var gallery = await host.GalleryAsync(recipeId);
        Assert.Empty(gallery.MadeIts);
        Assert.Equal(0, gallery.Figures.MadeItCount);

        var again = await host.MyMadeItAs(cook, madeIts => madeIts.WriteAsync(
            recipeId, new WriteMadeItViewModel("Again.", null), CancellationToken.None));

        Assert.False(again.Succeeded);
        Assert.Equal(CommunityErrorCodes.MadeItRecipeNotFound, again.Error!.Code);
        Assert.NotNull(checkedIn.Id);
    }

    [Fact]
    public async Task Clearing_the_note_and_the_pictures_takes_the_gallery_card_down_and_keeps_the_count()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();
        var cook = Guid.CreateVersion7();

        await host.CheckedInAsync(recipeId, cook, "Lovely with lemon.");
        var item = await host.QueuedMadeItAsync(cook);
        await host.DecideAsync(item!.Id, item.Version, ModerationDecisions.Approved);

        Assert.Single((await host.GalleryAsync(recipeId)).MadeIts);

        var cleared = await host.MyMadeItAs(cook, madeIts => madeIts.WriteAsync(
            recipeId, new WriteMadeItViewModel(null, null), CancellationToken.None));

        Assert.True(cleared.Succeeded, cleared.Error?.Code);

        // The author's own hand needs no decision; the check-in still counts.
        Assert.Equal(MadeItContentStates.None, cleared.Value!.ContentState);
        Assert.Equal(1, cleared.Value.Figures.MadeItCount);
        Assert.Equal(0, cleared.Value.Figures.GalleryCount);
        Assert.Empty((await host.GalleryAsync(recipeId)).MadeIts);
    }

    [Fact]
    public async Task A_note_too_long_or_too_short_is_refused()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();
        var cook = Guid.CreateVersion7();
        await host.PublishRecipeAsync(recipeId);

        foreach (var note in new[] { "x", new string('x', MadeItLengths.Note + 1) })
        {
            var written = await host.MyMadeItAs(cook, madeIts => madeIts.WriteAsync(
                recipeId, new WriteMadeItViewModel(note, null), CancellationToken.None));

            Assert.False(written.Succeeded);
            Assert.Equal(CommunityErrorCodes.MadeItInvalid, written.Error!.Code);
        }
    }

    [Fact]
    public async Task More_photographs_than_a_check_in_shows_is_refused()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();
        var cook = Guid.CreateVersion7();
        await host.PublishRecipeAsync(recipeId);

        var assetIds = new List<Guid>();
        for (var i = 0; i <= MadeItBounds.MaxPhotos; i++)
        {
            assetIds.Add(await host.PictureAsync(cook));
        }

        var written = await host.MyMadeItAs(cook, madeIts => madeIts.WriteAsync(
            recipeId, new WriteMadeItViewModel(null, assetIds), CancellationToken.None));

        Assert.False(written.Succeeded);
        Assert.Equal(CommunityErrorCodes.MadeItInvalid, written.Error!.Code);
    }

    [Fact]
    public async Task The_same_photograph_twice_is_refused()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();
        var cook = Guid.CreateVersion7();
        await host.PublishRecipeAsync(recipeId);
        var assetId = await host.PictureAsync(cook);

        var written = await host.MyMadeItAs(cook, madeIts => madeIts.WriteAsync(
            recipeId, new WriteMadeItViewModel(null, [assetId, assetId]), CancellationToken.None));

        Assert.False(written.Succeeded);
        Assert.Equal(CommunityErrorCodes.MadeItInvalid, written.Error!.Code);
    }

    [Fact]
    public async Task The_allowance_is_counted_from_the_accounts_own_queue_rows()
    {
        await using var host = await CommunityHost.CreateAsync(madeIts: options => options.MaxCheckInsADay = 2);
        var cook = Guid.CreateVersion7();

        for (var i = 0; i < 2; i++)
        {
            await host.CheckedInAsync(Guid.CreateVersion7(), cook, $"Number {i}.");
        }

        var third = Guid.CreateVersion7();
        await host.PublishRecipeAsync(third);

        var written = await host.MyMadeItAs(cook, madeIts => madeIts.WriteAsync(
            third, new WriteMadeItViewModel("One too many.", null), CancellationToken.None));

        Assert.False(written.Succeeded);
        Assert.Equal(CommunityErrorCodes.MadeItTooMany, written.Error!.Code);

        // And nothing was written: a cook told "not today" has not checked in.
        var mine = await host.MyMadeItAs(cook, madeIts => madeIts.ReadAsync(third, CancellationToken.None));
        Assert.True(mine.Succeeded, mine.Error?.Code);
        Assert.Null(mine.Value!.Id);
        Assert.Equal(0, mine.Value.Figures.MadeItCount);
    }

    [Fact]
    public async Task A_bare_check_in_does_not_spend_the_allowance()
    {
        await using var host = await CommunityHost.CreateAsync(madeIts: options => options.MaxCheckInsADay = 1);
        var cook = Guid.CreateVersion7();

        await host.CheckedInAsync(Guid.CreateVersion7(), cook);
        await host.CheckedInAsync(Guid.CreateVersion7(), cook);

        var withWords = Guid.CreateVersion7();
        var written = await host.CheckedInAsync(withWords, cook, "The first words of the day.");

        Assert.Equal(MadeItContentStates.Pending, written.ContentState);
    }

    [Fact]
    public async Task Two_accounts_check_in_on_one_recipe_without_touching_each_other()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();
        var a = Guid.CreateVersion7();
        var b = Guid.CreateVersion7();

        await host.CheckedInAsync(recipeId, a, "Account A's note.");
        var second = await host.CheckedInAsync(recipeId, b, "Account B's note.", publishRecipe: false);

        Assert.Equal(2, second.Figures.MadeItCount);

        // Each reads its own check-in and nobody else's.
        var mineA = await host.MyMadeItAs(a, madeIts => madeIts.ReadAsync(recipeId, CancellationToken.None));
        var mineB = await host.MyMadeItAs(b, madeIts => madeIts.ReadAsync(recipeId, CancellationToken.None));

        Assert.Equal("Account A's note.", mineA.Value!.Note);
        Assert.Equal("Account B's note.", mineB.Value!.Note);
        Assert.NotEqual(mineA.Value.Id, mineB.Value.Id);
        Assert.Equal(1, mineA.Value.TimesMade);
        Assert.Equal(1, mineB.Value.TimesMade);
    }

    [Fact]
    public async Task An_anonymous_caller_has_no_check_in_to_read_or_write()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();
        await host.PublishRecipeAsync(recipeId);

        host.Caller.Anonymous();

        var read = await host.Host.InScopeAsync(provider =>
            provider.GetRequiredService<Domain.Facade.IMyMadeItFacade>()
                .ReadAsync(recipeId, CancellationToken.None));

        Assert.False(read.Succeeded);
        Assert.Equal(CommunityErrorCodes.MadeItRecipeNotFound, read.Error!.Code);
    }

    [Fact]
    public async Task The_public_gallery_names_nobody()
    {
        await using var host = await CommunityHost.CreateAsync();
        var recipeId = Guid.CreateVersion7();
        var cook = Guid.CreateVersion7();

        await host.CheckedInAsync(recipeId, cook, "Nobody's name is on this.");
        var item = await host.QueuedMadeItAsync(cook);
        await host.DecideAsync(item!.Id, item.Version, ModerationDecisions.Approved);

        var shown = Assert.Single((await host.GalleryAsync(recipeId)).MadeIts);

        // Community holds no profile until RP.3.9, so a check-in is its day, its note and its photographs (PC-329's
        // rule). Nothing of the model names an account.
        Assert.Equal("Nobody's name is on this.", shown.Note);
        Assert.DoesNotContain(
            shown.GetType().GetProperties(),
            property => property.Name.Contains("Account", StringComparison.Ordinal));
    }
}
