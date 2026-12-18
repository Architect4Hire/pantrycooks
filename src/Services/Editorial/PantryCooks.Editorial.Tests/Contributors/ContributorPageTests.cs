using PantryCooks.Editorial.Contracts;
using PantryCooks.Editorial.Domain.Managers.Contributors;
using PantryCooks.Editorial.Domain.Managers.Workflow;
using PantryCooks.Editorial.Tests.Support;

namespace PantryCooks.Editorial.Tests.Contributors;

/// <summary>
/// A contributor's public page (ED-09, RP.4.3): Editorial's first anonymous read, and what a visitor is and is not
/// told.
/// </summary>
public sealed class ContributorPageTests
{
    [Fact]
    public async Task A_published_page_answers_the_name_the_sentence_and_their_own_site()
    {
        await using var editorial = await EditorialHost.CreateAsync();

        var contributor = await editorial.ContributorPublishedAsync(origin: ContributorOrigins.PantryPress);

        var page = await editorial.PublicContributorAsync("ana-reyes");

        Assert.True(page.Succeeded, page.Error?.Code);
        Assert.Equal("Ana Reyes", page.Value!.Name);
        Assert.Equal("ana-reyes", page.Value.Slug);
        Assert.Equal(ContributorOrigins.PantryPress, page.Value.Origin);
        Assert.NotNull(page.Value.PublishedAt);

        // Nothing of the desk's own reaches a reader: no account, no state, no version.
        Assert.Equal(contributor.Item.Id, (await editorial.ReadContributorAsync(contributor.Item.Id)).Item.Id);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(EditorialTransitions.Submit)]
    [InlineData(EditorialTransitions.Approve)]
    public async Task A_page_the_desk_has_not_published_is_the_same_404_as_an_address_nobody_has_taken(string? upTo)
    {
        await using var editorial = await EditorialHost.CreateAsync();

        var draft = await editorial.AsWriter().ContributorDraftedAsync();
        var version = draft.Item.Version;

        if (upTo is not null)
        {
            var submitted = await editorial.MovedAsync(draft.Item.Id, version, EditorialTransitions.Submit);
            version = submitted.Version;

            if (upTo == EditorialTransitions.Approve)
            {
                await editorial.AsEditor().MovedAsync(submitted.Id, version, EditorialTransitions.Approve);
            }
        }

        var waiting = await editorial.PublicContributorAsync("ana-reyes");
        var nobody = await editorial.PublicContributorAsync("nobody-at-all");

        // One answer for all of them, so the address cannot be used to learn that somebody's page is being written.
        Assert.Equal(ContributorErrorCodes.NotFound, waiting.Error?.Code);
        Assert.Equal(ContributorErrorCodes.NotFound, nobody.Error?.Code);
    }

    [Fact]
    public async Task A_page_scheduled_to_go_live_is_not_live_yet_and_the_worker_is_what_makes_it_so()
    {
        await using var editorial = await EditorialHost.CreateAsync();

        var draft = await editorial.AsWriter().ContributorDraftedAsync();
        var submitted = await editorial.MovedAsync(draft.Item.Id, draft.Item.Version, EditorialTransitions.Submit);
        var approved = await editorial.AsEditor().MovedAsync(
            submitted.Id, submitted.Version, EditorialTransitions.Approve);

        var instant = editorial.Host.Clock.UtcNow.AddMinutes(5);
        await editorial.AsPublisher().MovedAsync(
            approved.Id, approved.Version, EditorialTransitions.Schedule, publishAt: instant);

        // Scheduled is not published: a byline to it still carries no link, and there is nothing at the address.
        Assert.Equal(
            ContributorErrorCodes.NotFound,
            (await editorial.PublicContributorAsync("ana-reyes")).Error?.Code);

        editorial.Host.Clock.Advance(TimeSpan.FromMinutes(6));
        var pass = await editorial.SweepAsync();

        // And the Worker is what makes it live, by the same code a publisher's own `publish` runs (PC-364), so a
        // contributor's page needs nothing of its own for a schedule to work.
        Assert.Equal(1, pass.Published);

        var page = await editorial.PublicContributorAsync("ana-reyes");
        Assert.True(page.Succeeded, page.Error?.Code);
        Assert.Equal("Ana Reyes", page.Value!.Name);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Ana Reyes")]
    [InlineData("../admin/cms")]
    public async Task An_address_that_is_not_an_address_is_the_same_404_and_reads_nothing(string? slug)
    {
        await using var editorial = await EditorialHost.CreateAsync();
        await editorial.ContributorPublishedAsync();

        var refused = await editorial.PublicContributorAsync(slug);

        Assert.Equal(ContributorErrorCodes.NotFound, refused.Error?.Code);
    }

    [Fact]
    public async Task An_article_at_the_same_address_is_not_a_contributor()
    {
        await using var editorial = await EditorialHost.CreateAsync();

        var article = await editorial.AsWriter().DraftedAsync(title: "Ana Reyes", slug: "ana-reyes");
        var submitted = await editorial.MovedAsync(article.Id, article.Version, EditorialTransitions.Submit);
        var approved = await editorial.AsEditor().MovedAsync(
            submitted.Id, submitted.Version, EditorialTransitions.Approve);
        await editorial.AsPublisher().MovedAsync(approved.Id, approved.Version, EditorialTransitions.Publish);

        // Every read of a contributor says Kind == contributor, so a published article is not drawn as somebody's
        // name even where the two share an address.
        Assert.Equal(
            ContributorErrorCodes.NotFound,
            (await editorial.PublicContributorAsync("ana-reyes")).Error?.Code);
    }
}
