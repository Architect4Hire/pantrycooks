using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.Editorial.Contracts;
using PantryCooks.Editorial.Domain.Managers.Workflow;
using PantryCooks.Editorial.Tests.Support;

namespace PantryCooks.Editorial.Tests.Workflow;

/// <summary>
/// The editorial workflow, one transition at a time (AD-01, RP.4.1): <c>Draft → InReview → Approved → Scheduled →
/// Published → Archived</c>, who may take each move, and what a piece looks like when it is refused.
/// </summary>
public sealed class TransitionTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_writer_drafts_a_piece_and_it_is_theirs_and_a_draft()
    {
        await using var editorial = await EditorialHost.CreateAsync();

        var draft = await editorial.AsWriter().DraftedAsync();

        Assert.Equal(EditorialStates.Draft, draft.State);
        Assert.Equal(EditorialKinds.Article, draft.Kind);
        Assert.Equal(editorial.WriterAccountId, draft.WriterAccountId);
        Assert.Null(draft.PublishedAt);
        Assert.Null(draft.ScheduledFor);

        // The server says what this caller may do next, what each move needs, and what they may change, so no page
        // reasons about states.
        var move = Assert.Single(draft.Available);
        Assert.Equal((EditorialTransitions.Submit, false, false), (move.Verb, move.NeedsNote, move.NeedsInstant));
        Assert.True(draft.Editable);
    }

    [Fact]
    public async Task A_writer_sends_their_own_piece_for_review()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var draft = await editorial.AsWriter().DraftedAsync();

        var submitted = await editorial.MovedAsync(draft.Id, draft.Version, EditorialTransitions.Submit);

        Assert.Equal(EditorialStates.InReview, submitted.State);
        Assert.False(submitted.Editable);

        // A writer cannot review their own work: nothing is on offer to them while an editor has it.
        Assert.Empty(submitted.Available);
    }

    [Fact]
    public async Task An_editor_approves_a_piece_and_a_writer_cannot()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var draft = await editorial.AsWriter().DraftedAsync();
        var submitted = await editorial.MovedAsync(draft.Id, draft.Version, EditorialTransitions.Submit);

        // The writer who sent it is not the one who passes it — that is what separating the four roles is for.
        var refused = await editorial.MoveAsync(submitted.Id, submitted.Version, EditorialTransitions.Approve);
        Assert.Equal(EditorialErrorCodes.NotTheirs, refused.Error?.Code);

        var approved = await editorial.AsEditor().MovedAsync(
            submitted.Id, submitted.Version, EditorialTransitions.Approve);

        Assert.Equal(EditorialStates.Approved, approved.State);
        Assert.Empty(approved.Available);

        // And an editor is not a publisher either.
        var notMine = await editorial.MoveAsync(approved.Id, approved.Version, EditorialTransitions.Publish);
        Assert.Equal(EditorialErrorCodes.NotTheirs, notMine.Error?.Code);
    }

    [Fact]
    public async Task An_editor_sends_a_piece_back_with_words_and_never_without_them()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var draft = await editorial.AsWriter().DraftedAsync();
        var submitted = await editorial.MovedAsync(draft.Id, draft.Version, EditorialTransitions.Submit);

        editorial.AsEditor();

        // Its writer reads these words, so a piece sent back without them is one nobody knows how to fix (PC-258's
        // rule).
        var silent = await editorial.MoveAsync(
            submitted.Id, submitted.Version, EditorialTransitions.RequestChanges);

        Assert.Equal(EditorialErrorCodes.TransitionInvalid, silent.Error?.Code);
        Assert.Contains("note", silent.Error!.FieldErrors.Keys, StringComparer.Ordinal);

        var sentBack = await editorial.MovedAsync(
            submitted.Id, submitted.Version, EditorialTransitions.RequestChanges, note: "Tighten the standfirst.");

        Assert.Equal(EditorialStates.Draft, sentBack.State);

        // Its writer reads the words, and can change the piece again.
        var read = await editorial.AsWriter().ReadAsync(sentBack.Id);
        Assert.Equal("Tighten the standfirst.", read.ReviewNote);
        Assert.True(read.Item.Editable);

        // Sending it round again clears the last round's note: it was about a reading that has been changed.
        var again = await editorial.MovedAsync(read.Item.Id, read.Item.Version, EditorialTransitions.Submit);
        Assert.Null((await editorial.ReadAsync(again.Id)).ReviewNote);
    }

    [Fact]
    public async Task A_publisher_publishes_an_approved_piece_and_then_archives_it()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var approved = await editorial.ApprovedAsync();

        var published = await editorial.AsPublisher().MovedAsync(
            approved.Id, approved.Version, EditorialTransitions.Publish);

        Assert.Equal(EditorialStates.Published, published.State);
        Assert.NotNull(published.PublishedAt);
        Assert.Null(published.ScheduledFor);
        Assert.Equal([EditorialTransitions.Archive], published.Available.Select(move => move.Verb));

        var archived = await editorial.MovedAsync(
            published.Id, published.Version, EditorialTransitions.Archive);

        Assert.Equal(EditorialStates.Archived, archived.State);

        // When it first became public is not unsaid by archiving it.
        Assert.Equal(published.PublishedAt, archived.PublishedAt);

        // Nothing leaves the archive: it is where a piece stops.
        Assert.Empty(archived.Available);
    }

    [Theory]
    [InlineData(EditorialTransitions.Approve)]
    [InlineData(EditorialTransitions.Publish)]
    [InlineData(EditorialTransitions.Archive)]
    [InlineData(EditorialTransitions.Unschedule)]
    public async Task A_move_from_the_wrong_state_is_a_conflict_and_changes_nothing(string verb)
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var draft = await editorial.AsWriter().DraftedAsync();

        // Somebody holding every desk role, so the refusal is about the state and not about the role.
        editorial.As(
            editorial.EditorAccountId,
            PlatformRoleNames.Writer, PlatformRoleNames.Editor, PlatformRoleNames.Publisher);

        var refused = await editorial.MoveAsync(draft.Id, draft.Version, verb);

        Assert.Equal(EditorialErrorCodes.StateConflict, refused.Error?.Code);
        Assert.Equal(EditorialStates.Draft, (await editorial.RowAsync(draft.Id)).State);
    }

    [Fact]
    public async Task A_move_taken_from_an_older_version_is_refused_and_says_to_read_it_again()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var draft = await editorial.AsWriter().DraftedAsync();

        // Somebody else moved it on while this caller was reading it.
        await editorial.MovedAsync(draft.Id, draft.Version, EditorialTransitions.Submit);

        var stale = await editorial.MoveAsync(draft.Id, draft.Version, EditorialTransitions.Submit);

        Assert.Equal(EditorialErrorCodes.Stale, stale.Error?.Code);
        Assert.Equal(EditorialStates.InReview, (await editorial.RowAsync(draft.Id)).State);
    }

    [Fact]
    public async Task A_writer_cannot_send_or_change_another_writers_piece()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var mine = await editorial.AsWriter().DraftedAsync();

        editorial.AsWriter(editorial.OtherWriterAccountId);

        var sending = await editorial.MoveAsync(mine.Id, mine.Version, EditorialTransitions.Submit);
        Assert.Equal(EditorialErrorCodes.NotTheirs, sending.Error?.Code);

        var saving = await editorial.Desk(desk => desk.SaveAsync(
            mine.Id, new SaveEditorialItemViewModel(mine.Version, "Somebody else's title", null, null), Cancel));
        Assert.Equal(EditorialErrorCodes.NotTheirs, saving.Error?.Code);

        // The desk is a shared workspace, so they can read it; it is theirs to act on that they are refused.
        var read = await editorial.ReadAsync(mine.Id);
        Assert.False(read.Item.Editable);
        Assert.Empty(read.Item.Available);
    }

    [Fact]
    public async Task An_editor_changes_and_sends_anybodys_draft()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var theirs = await editorial.AsWriter().DraftedAsync();

        editorial.AsEditor();

        var saved = await editorial.Desk(desk => desk.SaveAsync(
            theirs.Id, new SaveEditorialItemViewModel(theirs.Version, "Roasting a chicken", null, "A standfirst."), Cancel));

        Assert.True(saved.Succeeded, saved.Error?.Code);
        Assert.Equal("Roasting a chicken", saved.Value!.Item.Title);

        // The writer stays whoever wrote it: an editor's save is not a byline.
        Assert.Equal(editorial.WriterAccountId, saved.Value!.Item.WriterAccountId);

        var submitted = await editorial.MovedAsync(
            saved.Value!.Item.Id, saved.Value!.Item.Version, EditorialTransitions.Submit);
        Assert.Equal(EditorialStates.InReview, submitted.State);
    }

    [Fact]
    public async Task Only_a_draft_can_be_changed()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var approved = await editorial.ApprovedAsync();

        var refused = await editorial.Desk(desk => desk.SaveAsync(
            approved.Id, new SaveEditorialItemViewModel(approved.Version, "A new title", null, null), Cancel));

        Assert.Equal(EditorialErrorCodes.StateConflict, refused.Error?.Code);
    }

    [Fact]
    public async Task A_slug_another_piece_of_the_same_kind_holds_is_refused_and_one_of_another_kind_is_not()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        editorial.AsWriter();

        await editorial.DraftedAsync(slug: "winter-stews");

        var taken = await editorial.Desk(desk => desk.CreateAsync(
            new CreateEditorialItemViewModel(EditorialKinds.Article, "Another piece", "winter-stews", null), Cancel));

        Assert.Equal(EditorialErrorCodes.SlugTaken, taken.Error?.Code);
        Assert.Contains("slug", taken.Error!.FieldErrors.Keys, StringComparer.Ordinal);

        // A hub and an article are read at different prefixes, so they may share a slug.
        var hub = await editorial.Desk(desk => desk.CreateAsync(
            new CreateEditorialItemViewModel(EditorialKinds.Hub, "Winter stews", "winter-stews", null), Cancel));

        Assert.True(hub.Succeeded, hub.Error?.Code);
    }

    [Fact]
    public async Task An_omitted_slug_keeps_the_one_the_piece_has()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var draft = await editorial.AsWriter().DraftedAsync(slug: "winter-stews");

        var saved = await editorial.Desk(desk => desk.SaveAsync(
            draft.Id, new SaveEditorialItemViewModel(draft.Version, "Winter stews, revisited", null, null), Cancel));

        // An omission must not destroy a URL (PC-116's rule).
        Assert.Equal("winter-stews", saved.Value!.Item.Slug);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Winter Stews")]
    [InlineData("winter stews")]
    [InlineData("-winter-stews")]
    [InlineData("winter--stews")]
    public async Task A_slug_that_is_not_one_is_refused(string? slug)
    {
        await using var editorial = await EditorialHost.CreateAsync();
        editorial.AsWriter();

        var refused = await editorial.Desk(desk => desk.CreateAsync(
            new CreateEditorialItemViewModel(EditorialKinds.Article, "Winter stews", slug, null), Cancel));

        Assert.Equal(EditorialErrorCodes.ItemInvalid, refused.Error?.Code);
        Assert.Contains("slug", refused.Error!.FieldErrors.Keys, StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_kind_the_desk_does_not_publish_is_refused_and_a_kind_never_changes()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        editorial.AsWriter();

        var refused = await editorial.Desk(desk => desk.CreateAsync(
            new CreateEditorialItemViewModel("podcast", "A podcast", "a-podcast", null), Cancel));

        Assert.Equal(EditorialErrorCodes.ItemInvalid, refused.Error?.Code);

        // There is no field for it on a save: the body that will hang off a piece is its kind's own, so a piece that
        // changed kind would be a body belonging to nothing.
        Assert.DoesNotContain(
            nameof(CreateEditorialItemViewModel.Kind),
            typeof(SaveEditorialItemViewModel).GetProperties().Select(property => property.Name),
            StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_move_the_desk_does_not_make_is_refused_and_names_the_ones_it_does()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var draft = await editorial.AsWriter().DraftedAsync();

        var refused = await editorial.MoveAsync(draft.Id, draft.Version, "unpublish");

        Assert.Equal(EditorialErrorCodes.TransitionInvalid, refused.Error?.Code);
        Assert.Contains(
            EditorialTransitions.Submit,
            refused.Error!.FieldErrors["verb"][0],
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_piece_nobody_has_is_not_found()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        editorial.AsWriter();

        var read = await editorial.Desk(desk => desk.GetAsync(Guid.CreateVersion7(), Cancel));

        Assert.Equal(EditorialErrorCodes.ItemNotFound, read.Error?.Code);
    }

    [Fact]
    public async Task The_desk_answers_one_state_and_one_kind_and_refuses_what_it_does_not_hold()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        editorial.AsWriter();

        await editorial.DraftedAsync(slug: "one");
        var second = await editorial.DraftedAsync(slug: "two");
        await editorial.MovedAsync(second.Id, second.Version, EditorialTransitions.Submit);

        var drafts = await editorial.Desk(desk => desk.ListAsync(EditorialStates.Draft, null, null, null, Cancel));
        Assert.True(drafts.Succeeded, drafts.Error?.Code);
        Assert.Equal(["one"], drafts.Value!.Items.Select(item => item.Slug));

        var everything = await editorial.Desk(desk => desk.ListAsync(null, null, null, null, Cancel));
        Assert.Equal(2, everything.Value!.Items.Count);

        var menus = await editorial.Desk(desk => desk.ListAsync(null, EditorialKinds.Menu, null, null, Cancel));
        Assert.Empty(menus.Value!.Items);

        foreach (var (state, kind, field) in new[]
        {
            ("retired", (string?)null, "state"),
            (null, "podcast", "kind"),
        })
        {
            var refused = await editorial.Desk(desk => desk.ListAsync(state, kind, null, null, Cancel));
            Assert.Equal(EditorialErrorCodes.DeskInvalid, refused.Error?.Code);
            Assert.Contains(field, refused.Error!.FieldErrors.Keys, StringComparer.Ordinal);
        }
    }

    [Fact]
    public async Task An_account_that_both_writes_and_edits_cannot_pass_its_own_work()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var both = Guid.CreateVersion7();

        editorial.As(both, PlatformRoleNames.Writer, PlatformRoleNames.Editor);
        var mine = await editorial.DraftedAsync();
        var submitted = await editorial.MovedAsync(mine.Id, mine.Version, EditorialTransitions.Submit);

        // "A writer cannot approve their own piece" is the separation the four roles exist for, and it would mean
        // nothing if one account holding both could pass its own work (`.claude/rules/auth.md`).
        foreach (var verb in new[] { EditorialTransitions.Approve, EditorialTransitions.RequestChanges })
        {
            var refused = await editorial.MoveAsync(
                submitted.Id, submitted.Version, verb, note: "Tighten the standfirst.");

            Assert.Equal(EditorialErrorCodes.NotTheirs, refused.Error?.Code);
        }

        // And the server offers them neither: `available` and the refusal are one answer.
        Assert.Empty((await editorial.ReadAsync(submitted.Id)).Item.Available);

        // Another editor reads it and may.
        var passed = await editorial.AsEditor().MovedAsync(
            submitted.Id, submitted.Version, EditorialTransitions.Approve);

        Assert.Equal(EditorialStates.Approved, passed.State);
    }

    [Fact]
    public async Task The_desk_pages_on_with_the_cursor_it_wrote_and_refuses_one_it_did_not()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        editorial.AsWriter();

        foreach (var slug in new[] { "one", "two", "three" })
        {
            await editorial.DraftedAsync(slug: slug, title: slug);

            // Each a moment apart, so the page's order is the order they changed in.
            editorial.Host.Clock.Advance(TimeSpan.FromMinutes(1));
        }

        var first = await editorial.Desk(desk => desk.ListAsync(null, null, null, 2, Cancel));
        Assert.True(first.Succeeded, first.Error?.Code);
        Assert.Equal(["three", "two"], first.Value!.Items.Select(item => item.Slug));
        Assert.NotNull(first.Value!.NextCursor);

        var second = await editorial.Desk(desk => desk.ListAsync(null, null, first.Value!.NextCursor, 2, Cancel));
        Assert.True(second.Succeeded, second.Error?.Code);
        Assert.Equal(["one"], second.Value!.Items.Select(item => item.Slug));
        Assert.Null(second.Value!.NextCursor);

        var refused = await editorial.Desk(desk => desk.ListAsync(null, null, "not-a-cursor", null, Cancel));
        Assert.Equal(EditorialErrorCodes.CursorInvalid, refused.Error?.Code);
    }

    [Fact]
    public async Task A_created_piece_is_recorded_against_its_own_id_so_its_history_can_be_read()
    {
        await using var editorial = await EditorialHost.CreateAsync();

        var draft = await editorial.AsWriter().DraftedAsync(slug: "winter-stews");

        // The Business decides the action and the data layer decides the id, so the row keyed by the slug is
        // rewritten with the piece's own id before it is written. Without it the one row saying a piece was created
        // would be the one row an administrator could not find by asking for that piece's history.
        var created = Assert.Single(
            await editorial.Host.AdminAuditAsync(),
            row => row.Action == BuildingBlocks.Audit.AdminAuditActions.EditorialCreated);

        Assert.Equal((draft.Id, "winter-stews"), (created.SubjectId, created.SubjectKey));
    }

    [Fact]
    public async Task Only_scheduling_says_it_needs_an_instant_and_only_a_refusal_says_it_needs_words()
    {
        // What a move needs travels beside the verb, so the page never keeps its own copy of the workflow (PC-363).
        await Task.CompletedTask;

        Assert.Equal(
            [EditorialTransitions.Schedule],
            EditorialTransitions.All.Where(move => move.RequiresInstant).Select(move => move.Verb));

        Assert.Equal(
            [EditorialTransitions.RequestChanges],
            EditorialTransitions.All.Where(move => move.RequiresNote).Select(move => move.Verb));

        Assert.False(EditorialTransitions.ScheduledPublish.RequiresInstant);
    }

    [Fact]
    public async Task Every_move_the_table_holds_starts_from_a_state_and_ends_in_one()
    {
        // The workflow is one table, read by the route, the Business, the audit row and the desk's buttons alike. A
        // move to a state that is not a state would be a piece nothing could be done to next.
        await Task.CompletedTask;

        Assert.All(EditorialTransitions.All, move =>
        {
            Assert.True(EditorialStates.IsKnown(move.From), move.From);
            Assert.True(EditorialStates.IsKnown(move.To), move.To);
            Assert.NotEmpty(move.Roles);
        });

        // Nothing leaves the archive.
        Assert.DoesNotContain(
            EditorialTransitions.All,
            move => string.Equals(move.From, EditorialStates.Archived, StringComparison.Ordinal));

        // And publishing at a scheduled instant is not a verb a caller may POST: a caller who could would be
        // publishing a piece that was not approved to go out yet.
        Assert.DoesNotContain(
            EditorialStates.Scheduled,
            EditorialTransitions.All
                .Where(move => string.Equals(move.Verb, EditorialTransitions.Publish, StringComparison.Ordinal))
                .Select(move => move.From),
            StringComparer.Ordinal);
    }
}
