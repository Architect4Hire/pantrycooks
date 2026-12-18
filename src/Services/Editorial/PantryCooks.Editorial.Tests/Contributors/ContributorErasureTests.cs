using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Editorial.Domain.Managers.Contributors;
using PantryCooks.Editorial.Tests.Support;

namespace PantryCooks.Editorial.Tests.Contributors;

/// <summary>
/// What an account's deletion does to a contributor's page (ED-09, RP.4.3, the owner's decision): it clears the
/// account and keeps the page.
/// </summary>
public sealed class ContributorErasureTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_deleted_account_loses_its_byline_claim_and_the_page_stays_public()
    {
        await using var editorial = await EditorialHost.CreateAsync();

        var contributor = await editorial.ContributorPublishedAsync();

        // The writer claims it as their own byline while it is still a draft — which is the one way an account ever
        // reaches this row.
        var draft = await editorial.AsWriter().ContributorDraftedAsync("Sam Okafor", "sam-okafor", mine: true);

        var delivered = await editorial.DeliverDeletionAsync(editorial.WriterAccountId);
        Assert.Equal(DeliveryKind.Completed, delivered.Kind);

        // The desk published the page, so the desk answers for it: the account goes and the page stays, unlike a
        // cook's own profile, which is the person and goes with them (PC-350).
        Assert.Null((await editorial.ContributorRowAsync(draft.Item.Id)).Account);
        Assert.Equal("Sam Okafor", (await editorial.ReadContributorAsync(draft.Item.Id)).Item.Title);

        var page = await editorial.PublicContributorAsync("ana-reyes");
        Assert.True(page.Succeeded, page.Error?.Code);
        Assert.Equal(contributor.Item.Slug, page.Value!.Slug);
    }

    [Fact]
    public async Task A_departed_writers_name_stays_under_the_pieces_they_were_bylined_on()
    {
        await using var editorial = await EditorialHost.CreateAsync();

        var contributor = await editorial.ContributorPublishedAsync();
        var piece = await editorial.AsWriter().DraftedAsync();

        await editorial.Desk(desk => desk.SaveAsync(
            piece.Id,
            new Domain.Managers.Workflow.SaveEditorialItemViewModel(
                piece.Version, piece.Title, null, null, [contributor.Item.Id]),
            Cancel));

        await editorial.DeliverDeletionAsync(editorial.WriterAccountId);

        var read = await editorial.AsEditor().ReadAsync(piece.Id);
        var name = Assert.Single(read.Item.Byline);

        // The piece loses its *writer* — who worked on it at the desk — and keeps its byline, which is a different
        // thing and is content the site keeps.
        Assert.Null(read.Item.WriterAccountId);
        Assert.Equal("Ana Reyes", name.Name);
        Assert.True(name.Linked);
    }

    [Fact]
    public async Task A_deletion_leaves_every_other_contributors_page_alone()
    {
        await using var editorial = await EditorialHost.CreateAsync();

        var mine = await editorial.AsWriter().ContributorDraftedAsync(mine: true);
        var theirs = await editorial
            .AsWriter(editorial.OtherWriterAccountId)
            .ContributorDraftedAsync("Sam Okafor", "sam-okafor", mine: true);

        await editorial.DeliverDeletionAsync(editorial.WriterAccountId);

        Assert.Null((await editorial.ContributorRowAsync(mine.Item.Id)).Account);
        Assert.Equal(
            editorial.OtherWriterAccountId,
            (await editorial.ContributorRowAsync(theirs.Item.Id)).Account);
    }

    [Fact]
    public void A_bylines_own_row_names_no_account()
    {
        // Stated as a test rather than a comment: a byline points at a contributor's page, not at an account, which
        // is why the deletion has nothing to do to `ItemBylines`.
        Assert.DoesNotContain(
            typeof(EditorialByline).GetProperties(),
            property => property.Name.Contains("Account", StringComparison.Ordinal));
    }
}
