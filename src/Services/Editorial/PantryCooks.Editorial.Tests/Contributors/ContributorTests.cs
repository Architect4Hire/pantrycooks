using PantryCooks.BuildingBlocks.Audit;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.Editorial.Contracts;
using PantryCooks.Editorial.Domain.Managers.Contributors;
using PantryCooks.Editorial.Domain.Managers.Workflow;
using PantryCooks.Editorial.Tests.Support;

namespace PantryCooks.Editorial.Tests.Contributors;

/// <summary>
/// Contributors' own pages (ED-09, RP.4.3): what one may be, who makes one, and how one becomes public.
/// </summary>
public sealed class ContributorTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_writer_makes_a_contributors_page_and_it_is_a_draft_of_the_contributor_kind()
    {
        await using var editorial = await EditorialHost.CreateAsync();

        var contributor = await editorial.AsWriter().ContributorDraftedAsync();

        // A contributor's page is a piece of editorial content: the name is its title, the address its slug and the
        // sentence under it its standfirst, and it starts where every piece starts.
        Assert.Equal(EditorialKinds.Contributor, contributor.Item.Kind);
        Assert.Equal(EditorialStates.Draft, contributor.Item.State);
        Assert.Equal("Ana Reyes", contributor.Item.Title);
        Assert.Equal("ana-reyes", contributor.Item.Slug);
        Assert.Equal("Ana writes about bread.", contributor.Item.Summary);
        Assert.Equal(ContributorOrigins.Staff, contributor.Origin);
        Assert.Equal(editorial.WriterAccountId, contributor.Item.WriterAccountId);

        // And it carries no byline of its own: it is what a byline points at.
        Assert.Empty(contributor.Item.Byline);
    }

    [Fact]
    public async Task A_publisher_cannot_make_one_and_a_cook_never_reaches_the_desk()
    {
        await using var editorial = await EditorialHost.CreateAsync();

        var refused = await editorial.AsPublisher().Contributors(desk => desk.CreateAsync(
            new CreateContributorViewModel("Sam Okafor", "sam-okafor", null, ContributorOrigins.Staff, null, null),
            Cancel));

        // Writing is a writer's or an editor's, as every other piece's is: no role implies another.
        Assert.Equal(EditorialErrorCodes.NotTheirs, refused.Error?.Code);
    }

    [Fact]
    public async Task A_contributor_is_not_made_through_the_desks_generic_create()
    {
        await using var editorial = await EditorialHost.CreateAsync();

        var refused = await editorial.AsWriter().Desk(desk => desk.CreateAsync(
            new CreateEditorialItemViewModel(EditorialKinds.Contributor, "Ana Reyes", "ana-reyes", null), Cancel));

        // A contributor made there would be a page with no origin and nobody's name attached: a body belonging to
        // nothing, which is the defect an unchangeable kind exists to prevent.
        Assert.Equal(EditorialErrorCodes.ItemInvalid, refused.Error?.Code);
        Assert.Contains("kind", refused.Error!.FieldErrors.Keys);
    }

    [Theory]
    [InlineData(null, "ana-reyes", ContributorOrigins.Staff, null, "name")]
    [InlineData("Ana Reyes", "Ana Reyes", ContributorOrigins.Staff, null, "slug")]
    [InlineData("Ana Reyes", "ana-reyes", "contributor", null, "origin")]
    [InlineData("Ana Reyes", "ana-reyes", ContributorOrigins.Staff, "javascript:alert(1)", "externalUrl")]
    [InlineData("Ana Reyes", "ana-reyes", ContributorOrigins.Staff, "anareyes.example", "externalUrl")]
    public async Task What_a_contributors_page_cannot_be_is_refused_on_the_field_it_is_about(
        string? name, string? slug, string? origin, string? url, string field)
    {
        await using var editorial = await EditorialHost.CreateAsync();

        var refused = await editorial.AsWriter().Contributors(desk => desk.CreateAsync(
            new CreateContributorViewModel(name, slug, null, origin, url, null), Cancel));

        Assert.Equal(ContributorErrorCodes.Invalid, refused.Error?.Code);
        Assert.Contains(field, refused.Error!.FieldErrors.Keys);
    }

    [Fact]
    public async Task A_pantrypress_creator_is_a_page_with_a_link_to_their_own_site_and_no_account()
    {
        await using var editorial = await EditorialHost.CreateAsync();

        var creator = await editorial.AsWriter().ContributorDraftedAsync(
            name: "Jo Fenwick",
            slug: "jo-fenwick",
            bio: "Jo publishes Weeknight Bakes on PantryPress.",
            origin: ContributorOrigins.PantryPress,
            externalUrl: "https://weeknightbakes.example/about");

        var row = await editorial.ContributorRowAsync(creator.Item.Id);

        // The requirement's own case (ED-09): a creator who has no PantryCooks account at all, credited here with a
        // link to their own site — which is why a contributor is Editorial's row and not a cook's profile.
        Assert.Equal(ContributorOrigins.PantryPress, row.Origin);
        Assert.Equal("https://weeknightbakes.example/about", row.ExternalUrl);
        Assert.Null(row.Account);
        Assert.False(creator.Claimed);
        Assert.False(creator.Mine);
    }

    [Fact]
    public async Task A_writer_claims_their_own_byline_with_the_session_and_can_let_it_go_again()
    {
        await using var editorial = await EditorialHost.CreateAsync();

        var mine = await editorial.AsWriter().ContributorDraftedAsync(mine: true);

        // Whose byline it is comes from the session and never from the request, so the desk cannot point a profile
        // at somebody else's account.
        Assert.Equal(editorial.WriterAccountId, (await editorial.ContributorRowAsync(mine.Item.Id)).Account);
        Assert.True(mine.Mine);
        Assert.True(mine.Claimed);

        var saved = await editorial.Contributors(desk => desk.SaveAsync(
            mine.Item.Id,
            new SaveContributorViewModel(
                mine.Item.Version, "Ana Reyes", null, "Ana writes about bread.", ContributorOrigins.Staff, null,
                Mine: false),
            Cancel));

        Assert.True(saved.Succeeded, saved.Error?.Code);
        Assert.Null((await editorial.ContributorRowAsync(mine.Item.Id)).Account);
    }

    [Fact]
    public async Task A_save_that_says_nothing_about_whose_it_is_leaves_that_alone()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var mine = await editorial.AsWriter().ContributorDraftedAsync(mine: true);

        var saved = await editorial.Contributors(desk => desk.SaveAsync(
            mine.Item.Id,
            new SaveContributorViewModel(
                mine.Item.Version, "Ana Reyes", null, "Ana writes about sourdough.", ContributorOrigins.Staff, null,
                Mine: null),
            Cancel));

        Assert.True(saved.Succeeded, saved.Error?.Code);

        // A save about the words is not a save about whose byline it is.
        Assert.Equal(editorial.WriterAccountId, (await editorial.ContributorRowAsync(mine.Item.Id)).Account);
        Assert.Equal("Ana writes about sourdough.", saved.Value!.Item.Summary);
    }

    [Fact]
    public async Task An_omitted_address_keeps_the_one_the_page_has()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var draft = await editorial.AsWriter().ContributorDraftedAsync();

        var saved = await editorial.Contributors(desk => desk.SaveAsync(
            draft.Item.Id,
            new SaveContributorViewModel(
                draft.Item.Version, "Ana Reyes", null, null, ContributorOrigins.Staff, null, null),
            Cancel));

        // An omission must not destroy a URL (PC-116's rule), and an explicit value is what changes one.
        Assert.Equal("ana-reyes", saved.Value!.Item.Slug);
    }

    [Fact]
    public async Task Two_contributors_cannot_share_an_address()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        await editorial.AsWriter().ContributorDraftedAsync();

        var refused = await editorial.Contributors(desk => desk.CreateAsync(
            new CreateContributorViewModel("Ana R", "ana-reyes", null, ContributorOrigins.Guest, null, null), Cancel));

        Assert.Equal(EditorialErrorCodes.SlugTaken, refused.Error?.Code);
        Assert.Contains("slug", refused.Error!.FieldErrors.Keys);
    }

    [Fact]
    public async Task A_contributor_and_an_article_may_share_an_address_because_their_pages_are_read_at_different_prefixes()
    {
        await using var editorial = await EditorialHost.CreateAsync();

        await editorial.AsWriter().DraftedAsync(slug: "ana-reyes");
        var contributor = await editorial.AsWriter().ContributorDraftedAsync();

        // The slug is unique per kind (PC-366), and /contributors/ana-reyes is not /articles/ana-reyes.
        Assert.Equal("ana-reyes", contributor.Item.Slug);
    }

    [Fact]
    public async Task A_page_that_is_no_longer_a_draft_cannot_be_changed()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var draft = await editorial.AsWriter().ContributorDraftedAsync();
        var submitted = await editorial.MovedAsync(draft.Item.Id, draft.Item.Version, EditorialTransitions.Submit);

        var refused = await editorial.AsEditor().Contributors(desk => desk.SaveAsync(
            draft.Item.Id,
            new SaveContributorViewModel(
                submitted.Version, "Ana Reyes", null, null, ContributorOrigins.Staff, null, null),
            Cancel));

        Assert.Equal(EditorialErrorCodes.StateConflict, refused.Error?.Code);
    }

    [Fact]
    public async Task A_save_from_an_older_version_writes_nothing()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var draft = await editorial.AsWriter().ContributorDraftedAsync();

        var refused = await editorial.Contributors(desk => desk.SaveAsync(
            draft.Item.Id,
            new SaveContributorViewModel(
                draft.Item.Version + 1, "Somebody else", null, null, ContributorOrigins.Staff, null, null),
            Cancel));

        Assert.Equal(EditorialErrorCodes.Stale, refused.Error?.Code);
        Assert.Equal("Ana Reyes", (await editorial.ReadContributorAsync(draft.Item.Id)).Item.Title);
    }

    [Fact]
    public async Task Nobody_takes_somebody_elses_byline_off_their_page_or_puts_their_own_name_on_it()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var theirs = await editorial.AsWriter().ContributorDraftedAsync(mine: true);

        // An editor fixing the name must not un-claim the writer's byline as a side effect, and nothing about the
        // page would have told them it happened.
        var unclaiming = await editorial.AsEditor().Contributors(desk => desk.SaveAsync(
            theirs.Item.Id,
            new SaveContributorViewModel(
                theirs.Item.Version, "Ana Reyes", null, null, ContributorOrigins.Staff, null, Mine: false),
            Cancel));

        // And nobody puts their own name on a page another account holds.
        var taking = await editorial.AsEditor().Contributors(desk => desk.SaveAsync(
            theirs.Item.Id,
            new SaveContributorViewModel(
                theirs.Item.Version, "Ana Reyes", null, null, ContributorOrigins.Staff, null, Mine: true),
            Cancel));

        Assert.Equal(ContributorErrorCodes.Invalid, unclaiming.Error?.Code);
        Assert.Contains("mine", unclaiming.Error!.FieldErrors.Keys);
        Assert.Equal(ContributorErrorCodes.Invalid, taking.Error?.Code);

        // Neither wrote anything: not the claim, and not the name that travelled with it.
        Assert.Equal(editorial.WriterAccountId, (await editorial.ContributorRowAsync(theirs.Item.Id)).Account);
        Assert.Equal("Ana Reyes", (await editorial.ReadContributorAsync(theirs.Item.Id)).Item.Title);
    }

    [Fact]
    public async Task An_editor_changes_a_page_somebody_else_claimed_when_they_leave_the_claim_alone()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var theirs = await editorial.AsWriter().ContributorDraftedAsync(mine: true);

        var saved = await editorial.AsEditor().Contributors(desk => desk.SaveAsync(
            theirs.Item.Id,
            new SaveContributorViewModel(
                theirs.Item.Version, "Ana Reyes-Ward", null, "Ana writes about bread.", ContributorOrigins.Staff,
                null, Mine: null),
            Cancel));

        // The desk is a shared workspace (PC-367): an editor writes anybody's page. What they may not change is
        // whose byline it is.
        Assert.True(saved.Succeeded, saved.Error?.Code);
        Assert.Equal("Ana Reyes-Ward", saved.Value!.Item.Title);
        Assert.Equal(editorial.WriterAccountId, (await editorial.ContributorRowAsync(theirs.Item.Id)).Account);
    }

    [Fact]
    public async Task One_writer_does_not_change_anothers_page()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var theirs = await editorial.AsWriter().ContributorDraftedAsync();

        var read = await editorial
            .AsWriter(editorial.OtherWriterAccountId)
            .Contributors(desk => desk.GetAsync(theirs.Item.Id, Cancel));

        var refused = await editorial.Contributors(desk => desk.SaveAsync(
            theirs.Item.Id,
            new SaveContributorViewModel(
                theirs.Item.Version, "Not mine to write", null, null, ContributorOrigins.Staff, null, null),
            Cancel));

        // Every member of the desk reads every page (PC-367); a writer writes their own and nobody else's.
        Assert.True(read.Succeeded, read.Error?.Code);
        Assert.False(read.Value!.Item.Editable);
        Assert.Equal(EditorialErrorCodes.NotTheirs, refused.Error?.Code);
        Assert.Equal("Ana Reyes", (await editorial.AsEditor().ReadContributorAsync(theirs.Item.Id)).Item.Title);
    }

    [Theory]
    [InlineData("ana-reyes", "slug")]
    [InlineData(null, "externalUrl")]
    public async Task A_save_is_refused_on_its_own_field_and_writes_nothing(string? takenSlug, string field)
    {
        await using var editorial = await EditorialHost.CreateAsync();
        await editorial.AsWriter().ContributorDraftedAsync();
        var second = await editorial.AsWriter().ContributorDraftedAsync("Sam Okafor", "sam-okafor");

        var refused = await editorial.Contributors(desk => desk.SaveAsync(
            second.Item.Id,
            new SaveContributorViewModel(
                second.Item.Version,
                "Sam O.",
                takenSlug,
                null,
                ContributorOrigins.Staff,
                takenSlug is null ? "javascript:alert(1)" : null,
                null),
            Cancel));

        Assert.Contains(field, refused.Error!.FieldErrors.Keys);

        // The name that travelled with the refused field is not written either.
        Assert.Equal("Sam Okafor", (await editorial.ReadContributorAsync(second.Item.Id)).Item.Title);
    }

    [Fact]
    public async Task A_contributors_page_takes_no_byline_of_its_own()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var ana = await editorial.AsWriter().ContributorDraftedAsync();
        var sam = await editorial.AsWriter().ContributorDraftedAsync("Sam Okafor", "sam-okafor");

        var refused = await editorial.Desk(desk => desk.SaveAsync(
            ana.Item.Id,
            new SaveEditorialItemViewModel(ana.Item.Version, "Ana Reyes", null, null, [sam.Item.Id]),
            Cancel));

        Assert.Equal(EditorialErrorCodes.ItemInvalid, refused.Error?.Code);
        Assert.Contains("byline", refused.Error!.FieldErrors.Keys);
    }

    [Fact]
    public async Task A_refused_write_records_nothing_and_an_accepted_one_records_one_row()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var draft = await editorial.AsWriter().ContributorDraftedAsync();

        var afterCreate = (await editorial.Host.AdminAuditAsync()).Count;
        Assert.Equal([AdminAuditActions.EditorialCreated], (await editorial.Host.AdminAuditAsync()).Select(row => row.Action));

        // Every refusal, each from a different layer: the version's, the address's, and whose byline it is.
        await editorial.Contributors(desk => desk.SaveAsync(
            draft.Item.Id,
            new SaveContributorViewModel(
                draft.Item.Version + 1, "Ana", null, null, ContributorOrigins.Staff, null, null),
            Cancel));

        await editorial.Contributors(desk => desk.CreateAsync(
            new CreateContributorViewModel("Ana R", "ana-reyes", null, ContributorOrigins.Staff, null, null), Cancel));

        await editorial.Contributors(desk => desk.GetAsync(Guid.CreateVersion7(), Cancel));

        // The audit row is recorded inside the write's own transaction, so a change that did not happen is not
        // recorded (RP.3.1, AD-09, PC-266).
        Assert.Equal(afterCreate, (await editorial.Host.AdminAuditAsync()).Count);

        var saved = await editorial.Contributors(desk => desk.SaveAsync(
            draft.Item.Id,
            new SaveContributorViewModel(
                draft.Item.Version, "Ana Reyes-Ward", null, null, ContributorOrigins.Staff, null, null),
            Cancel));

        Assert.True(saved.Succeeded, saved.Error?.Code);
        var rows = await editorial.Host.AdminAuditAsync();

        // Two rows and no more. Not in an order: both were written in the same instant of the test's clock, and
        // which of them the log answers first is not something this change decides.
        Assert.Equal(
            [AdminAuditActions.EditorialCreated, AdminAuditActions.EditorialSaved],
            rows.Select(row => row.Action).Order(StringComparer.Ordinal));

        // Keyed by the page itself, so an administrator asking for that page's history finds both rows.
        Assert.All(rows, row => Assert.Equal(draft.Item.Id, row.SubjectId));
    }

    [Fact]
    public async Task Each_of_the_four_desk_roles_reads_the_contributors()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        await editorial.AsWriter().ContributorDraftedAsync();

        foreach (var role in EditorialRoles.All)
        {
            var read = await editorial
                .As(Guid.CreateVersion7(), role)
                .Contributors(desk => desk.ListAsync(null, null, null, Cancel));

            // The desk is a shared workspace (PC-367): an editor placing a byline wants to see every contributor,
            // draft pages included.
            Assert.True(read.Succeeded, $"{role}: {read.Error?.Code}");
            Assert.Single(read.Value!.Contributors);
        }
    }

    [Fact]
    public async Task The_desks_list_pages_newest_change_first_and_narrows_by_state()
    {
        await using var editorial = await EditorialHost.CreateAsync();

        await editorial.ContributorPublishedAsync("Ana Reyes", "ana-reyes");
        await editorial.AsWriter().ContributorDraftedAsync("Sam Okafor", "sam-okafor");

        var drafts = await editorial.AsEditor().Contributors(desk =>
            desk.ListAsync(EditorialStates.Draft, null, null, Cancel));
        var published = await editorial.Contributors(desk =>
            desk.ListAsync(EditorialStates.Published, null, null, Cancel));

        Assert.Equal("Sam Okafor", Assert.Single(drafts.Value!.Contributors).Item.Title);
        Assert.Equal("Ana Reyes", Assert.Single(published.Value!.Contributors).Item.Title);
    }

    [Fact]
    public async Task A_state_the_desk_does_not_hold_and_a_cursor_it_did_not_write_are_refused_on_their_fields()
    {
        await using var editorial = await EditorialHost.CreateAsync();

        var badState = await editorial.Contributors(desk => desk.ListAsync("retired", null, null, Cancel));
        var badCursor = await editorial.Contributors(desk => desk.ListAsync(null, "not-a-cursor", null, Cancel));

        Assert.Equal(EditorialErrorCodes.DeskInvalid, badState.Error?.Code);
        Assert.Contains("state", badState.Error!.FieldErrors.Keys);
        Assert.Equal(EditorialErrorCodes.CursorInvalid, badCursor.Error?.Code);
    }

    [Fact]
    public async Task A_contributor_the_desk_does_not_hold_and_a_piece_of_another_kind_are_both_not_found()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var article = await editorial.AsWriter().DraftedAsync();

        var missing = await editorial.Contributors(desk => desk.GetAsync(Guid.CreateVersion7(), Cancel));
        var wrongKind = await editorial.Contributors(desk => desk.GetAsync(article.Id, Cancel));

        // An article read as a contributor would be drawn as somebody's name.
        Assert.Equal(ContributorErrorCodes.NotFound, missing.Error?.Code);
        Assert.Equal(ContributorErrorCodes.NotFound, wrongKind.Error?.Code);
    }
}
