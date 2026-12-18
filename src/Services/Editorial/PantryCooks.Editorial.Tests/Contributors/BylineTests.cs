using PantryCooks.Editorial.Contracts;
using PantryCooks.Editorial.Domain.Managers.Contributors;
using PantryCooks.Editorial.Domain.Managers.Workflow;
using PantryCooks.Editorial.Tests.Support;

namespace PantryCooks.Editorial.Tests.Contributors;

/// <summary>
/// Whose names go under a piece's title (ED-09, RP.4.3), and the prompt's one restriction: <b>a byline links to a
/// profile only when it is public</b>.
/// </summary>
public sealed class BylineTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_byline_links_only_where_the_desk_has_published_the_contributors_page()
    {
        await using var editorial = await EditorialHost.CreateAsync();

        var published = await editorial.ContributorPublishedAsync("Ana Reyes", "ana-reyes");
        var waiting = await editorial.AsWriter().ContributorDraftedAsync("Sam Okafor", "sam-okafor");
        var piece = await editorial.AsWriter().DraftedAsync();

        var saved = await editorial.Desk(desk => desk.SaveAsync(
            piece.Id,
            new SaveEditorialItemViewModel(
                piece.Version, piece.Title, null, null, [published.Item.Id, waiting.Item.Id]),
            Cancel));

        Assert.True(saved.Succeeded, saved.Error?.Code);
        var byline = saved.Value!.Item.Byline;

        // Both names show, because the desk put them there. Only the published one is a link — and the server says
        // which, so no page works it out from a state.
        Assert.Equal(["Ana Reyes", "Sam Okafor"], byline.Select(name => name.Name));
        Assert.Equal([true, false], byline.Select(name => name.Linked));
        Assert.Equal(["ana-reyes", "sam-okafor"], byline.Select(name => name.Slug));
    }

    [Fact]
    public async Task Archiving_a_contributors_page_takes_the_link_off_every_byline_that_names_them()
    {
        await using var editorial = await EditorialHost.CreateAsync();

        var contributor = await editorial.ContributorPublishedAsync();
        var piece = await editorial.AsWriter().DraftedAsync();

        await editorial.Desk(desk => desk.SaveAsync(
            piece.Id,
            new SaveEditorialItemViewModel(piece.Version, piece.Title, null, null, [contributor.Item.Id]),
            Cancel));

        var archived = await editorial.AsPublisher().MovedAsync(
            contributor.Item.Id, contributor.Item.Version, EditorialTransitions.Archive);

        Assert.Equal(EditorialStates.Archived, archived.State);

        var read = await editorial.AsEditor().ReadAsync(piece.Id);
        var name = Assert.Single(read.Item.Byline);

        // The page is gone, so the name is not a link; it is still the name the desk put under the title.
        Assert.Equal("Ana Reyes", name.Name);
        Assert.False(name.Linked);
        Assert.Equal(ContributorErrorCodes.NotFound, (await editorial.PublicContributorAsync("ana-reyes")).Error?.Code);
    }

    [Fact]
    public async Task An_omitted_byline_leaves_the_names_alone_and_an_empty_list_clears_them()
    {
        await using var editorial = await EditorialHost.CreateAsync();

        var contributor = await editorial.ContributorPublishedAsync();
        var piece = await editorial.AsWriter().DraftedAsync();

        var named = await editorial.Desk(desk => desk.SaveAsync(
            piece.Id,
            new SaveEditorialItemViewModel(piece.Version, piece.Title, null, null, [contributor.Item.Id]),
            Cancel));

        // A save about the standfirst must not silently un-credit anybody.
        var again = await editorial.Desk(desk => desk.SaveAsync(
            piece.Id,
            new SaveEditorialItemViewModel(named.Value!.Item.Version, piece.Title, null, "A new standfirst."),
            Cancel));

        Assert.Single(again.Value!.Item.Byline);

        var cleared = await editorial.Desk(desk => desk.SaveAsync(
            piece.Id,
            new SaveEditorialItemViewModel(again.Value!.Item.Version, piece.Title, null, null, []),
            Cancel));

        Assert.Empty(cleared.Value!.Item.Byline);
        Assert.Empty(await editorial.BylineRowsAsync(piece.Id));
    }

    [Fact]
    public async Task A_byline_is_replaced_in_the_order_it_was_given()
    {
        await using var editorial = await EditorialHost.CreateAsync();

        var ana = await editorial.AsWriter().ContributorDraftedAsync();
        var sam = await editorial.AsWriter().ContributorDraftedAsync("Sam Okafor", "sam-okafor");
        var piece = await editorial.AsWriter().DraftedAsync();

        var first = await editorial.Desk(desk => desk.SaveAsync(
            piece.Id,
            new SaveEditorialItemViewModel(piece.Version, piece.Title, null, null, [ana.Item.Id, sam.Item.Id]),
            Cancel));

        var swapped = await editorial.Desk(desk => desk.SaveAsync(
            piece.Id,
            new SaveEditorialItemViewModel(
                first.Value!.Item.Version, piece.Title, null, null, [sam.Item.Id, ana.Item.Id]),
            Cancel));

        Assert.Equal(["Sam Okafor", "Ana Reyes"], swapped.Value!.Item.Byline.Select(name => name.Name));
        Assert.Equal(
            [(sam.Item.Id, 0), (ana.Item.Id, 1)],
            await editorial.BylineRowsAsync(piece.Id));
    }

    [Fact]
    public async Task A_byline_that_names_something_that_is_not_a_contributors_page_is_refused_and_writes_nothing()
    {
        await using var editorial = await EditorialHost.CreateAsync();

        var contributor = await editorial.AsWriter().ContributorDraftedAsync();
        var otherArticle = await editorial.AsWriter().DraftedAsync(title: "Stock", slug: "stock");
        var piece = await editorial.AsWriter().DraftedAsync(title: "Braising", slug: "braising");

        var unknown = await editorial.Desk(desk => desk.SaveAsync(
            piece.Id,
            new SaveEditorialItemViewModel(
                piece.Version, "Braising", null, null, [contributor.Item.Id, Guid.CreateVersion7()]),
            Cancel));

        var article = await editorial.Desk(desk => desk.SaveAsync(
            piece.Id,
            new SaveEditorialItemViewModel(piece.Version, "Braising", null, null, [otherArticle.Id]),
            Cancel));

        Assert.Equal(EditorialErrorCodes.ItemInvalid, unknown.Error?.Code);
        Assert.Contains("byline", unknown.Error!.FieldErrors.Keys);
        Assert.Equal(EditorialErrorCodes.ItemInvalid, article.Error?.Code);

        // Nothing was written: not the byline, and not the title the same request carried.
        Assert.Empty(await editorial.BylineRowsAsync(piece.Id));
        Assert.Equal("Braising", (await editorial.AsEditor().ReadAsync(piece.Id)).Item.Title);
    }

    [Fact]
    public async Task A_byline_naming_somebody_twice_or_naming_too_many_is_refused()
    {
        await using var editorial = await EditorialHost.CreateAsync();

        var ana = await editorial.AsWriter().ContributorDraftedAsync();
        var piece = await editorial.AsWriter().DraftedAsync();

        var twice = await editorial.Desk(desk => desk.SaveAsync(
            piece.Id,
            new SaveEditorialItemViewModel(piece.Version, piece.Title, null, null, [ana.Item.Id, ana.Item.Id]),
            Cancel));

        var tooMany = await editorial.Desk(desk => desk.SaveAsync(
            piece.Id,
            new SaveEditorialItemViewModel(
                piece.Version,
                piece.Title,
                null,
                null,
                [.. Enumerable.Range(0, BylinePolicy.MaxContributors + 1).Select(_ => Guid.CreateVersion7())]),
            Cancel));

        Assert.Contains("byline", twice.Error!.FieldErrors.Keys);
        Assert.Contains("byline", tooMany.Error!.FieldErrors.Keys);
    }

    [Fact]
    public async Task The_desks_page_reads_every_pieces_byline_in_one_query()
    {
        await using var editorial = await EditorialHost.CreateAsync();

        var contributor = await editorial.ContributorPublishedAsync();
        var piece = await editorial.AsWriter().DraftedAsync(title: "Braising", slug: "braising");

        await editorial.Desk(desk => desk.SaveAsync(
            piece.Id,
            new SaveEditorialItemViewModel(piece.Version, "Braising", null, null, [contributor.Item.Id]),
            Cancel));

        var desk = await editorial.AsEditor().Desk(cms => cms.ListAsync(null, null, null, null, Cancel));
        var pieces = desk.Value!.Items;

        // Every piece carries its own names, and the contributor's page carries none.
        Assert.Equal(
            "Ana Reyes",
            Assert.Single(pieces.Single(item => item.Id == piece.Id).Byline).Name);
        Assert.Empty(pieces.Single(item => item.Id == contributor.Item.Id).Byline);
    }

    [Fact]
    public async Task A_bylines_name_follows_what_the_desk_last_wrote_on_the_contributors_page()
    {
        await using var editorial = await EditorialHost.CreateAsync();

        var contributor = await editorial.AsWriter().ContributorDraftedAsync();
        var piece = await editorial.AsWriter().DraftedAsync();

        await editorial.Desk(desk => desk.SaveAsync(
            piece.Id,
            new SaveEditorialItemViewModel(piece.Version, piece.Title, null, null, [contributor.Item.Id]),
            Cancel));

        await editorial.Contributors(desk => desk.SaveAsync(
            contributor.Item.Id,
            new SaveContributorViewModel(
                contributor.Item.Version, "Ana Reyes-Ward", "ana-reyes-ward", null, ContributorOrigins.Staff, null,
                null),
            Cancel));

        var name = Assert.Single((await editorial.AsEditor().ReadAsync(piece.Id)).Item.Byline);

        // A byline is read from the contributor's page and from nowhere else (PC-348's rule), so there is one place
        // a name can come from and renaming it renames every byline.
        Assert.Equal("Ana Reyes-Ward", name.Name);
        Assert.Equal("ana-reyes-ward", name.Slug);
    }
}
