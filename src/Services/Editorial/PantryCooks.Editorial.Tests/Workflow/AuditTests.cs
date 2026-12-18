using PantryCooks.BuildingBlocks.Audit;
using PantryCooks.BuildingBlocks.Auth;
using PantryCooks.Editorial.Contracts;
using PantryCooks.Editorial.Domain.Managers.Workflow;
using PantryCooks.Editorial.Tests.Support;

namespace PantryCooks.Editorial.Tests.Workflow;

/// <summary>
/// Every state change is audited (the prompt's restriction, RP.3.1, AD-09): one append-only row per transition,
/// naming the account and the platform role it was taken in, written in the transaction that made the change — so a
/// refused move records nothing.
/// </summary>
public sealed class AuditTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Every_transition_writes_one_row_naming_who_took_it_and_in_which_role()
    {
        await using var editorial = await EditorialHost.CreateAsync();

        var draft = await editorial.AsWriter().DraftedAsync(slug: "winter-stews");
        var submitted = await editorial.MovedAsync(draft.Id, draft.Version, EditorialTransitions.Submit);
        var approved = await editorial.AsEditor().MovedAsync(
            submitted.Id, submitted.Version, EditorialTransitions.Approve);
        var scheduled = await editorial.AsPublisher().MovedAsync(
            approved.Id, approved.Version, EditorialTransitions.Schedule,
            publishAt: editorial.Host.Clock.UtcNow.AddHours(1));
        var unscheduled = await editorial.MovedAsync(
            scheduled.Id, scheduled.Version, EditorialTransitions.Unschedule);
        var published = await editorial.MovedAsync(
            unscheduled.Id, unscheduled.Version, EditorialTransitions.Publish);
        await editorial.MovedAsync(published.Id, published.Version, EditorialTransitions.Archive);

        var rows = await editorial.Host.AdminAuditAsync();

        Assert.Equal(
            [
                AdminAuditActions.EditorialCreated,
                AdminAuditActions.EditorialSubmitted,
                AdminAuditActions.EditorialApproved,
                AdminAuditActions.EditorialScheduled,
                AdminAuditActions.EditorialUnscheduled,
                AdminAuditActions.EditorialPublished,
                AdminAuditActions.EditorialArchived,
            ],
            rows.Select(row => row.Action));

        // Every row says which role it was taken in, and no role implies another.
        Assert.Equal(
            [
                PlatformRoleNames.Writer,
                PlatformRoleNames.Writer,
                PlatformRoleNames.Editor,
                PlatformRoleNames.Publisher,
                PlatformRoleNames.Publisher,
                PlatformRoleNames.Publisher,
                PlatformRoleNames.Publisher,
            ],
            rows.Select(row => row.ActorRole));

        Assert.Equal(
            [
                editorial.WriterAccountId,
                editorial.WriterAccountId,
                editorial.EditorAccountId,
                editorial.PublisherAccountId,
                editorial.PublisherAccountId,
                editorial.PublisherAccountId,
                editorial.PublisherAccountId,
            ],
            rows.Select(row => row.ActorAccountId));

        // Each names what it was done to, by the key a person reads it by, and the states it moved between.
        Assert.All(rows, row => Assert.Equal("winter-stews", row.SubjectKey));
        Assert.Equal(
            (EditorialStates.Published, EditorialStates.Archived),
            (rows[^1].FromState, rows[^1].ToState));
    }

    [Fact]
    public async Task A_refused_move_records_nothing()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var draft = await editorial.AsWriter().DraftedAsync();

        // One row so far: the creation.
        Assert.Single(await editorial.Host.AdminAuditAsync());

        // A writer trying to approve their own piece, a move from the wrong state, and a move from an older version.
        await editorial.MoveAsync(draft.Id, draft.Version, EditorialTransitions.Approve);
        await editorial.AsEditor().MoveAsync(draft.Id, draft.Version, EditorialTransitions.Publish);
        await editorial.MoveAsync(draft.Id, draft.Version + 7, EditorialTransitions.Submit);

        // Nothing happened, so nothing is written down: the row is recorded inside the transaction the change is made
        // in, and a refusal rolls it back with itself.
        Assert.Single(await editorial.Host.AdminAuditAsync());
    }

    [Fact]
    public async Task Sending_a_piece_back_records_the_editors_words_and_an_approval_records_none()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var draft = await editorial.AsWriter().DraftedAsync();
        var submitted = await editorial.MovedAsync(draft.Id, draft.Version, EditorialTransitions.Submit);

        await editorial.AsEditor().MovedAsync(
            submitted.Id, submitted.Version, EditorialTransitions.RequestChanges, note: "Tighten the standfirst.");

        var sentBack = Assert.Single(
            await editorial.Host.AdminAuditAsync(),
            row => row.Action == AdminAuditActions.EditorialChangesRequested);

        Assert.Equal("Tighten the standfirst.", sentBack.Reason);

        var again = await editorial.AsWriter().MovedAsync(
            sentBack.SubjectId!.Value, (await editorial.ReadAsync(sentBack.SubjectId!.Value)).Item.Version,
            EditorialTransitions.Submit);

        await editorial.AsEditor().MovedAsync(again.Id, again.Version, EditorialTransitions.Approve);

        // An approval needs no justifying (PC-258's rule).
        var approved = Assert.Single(
            await editorial.Host.AdminAuditAsync(),
            row => row.Action == AdminAuditActions.EditorialApproved);

        Assert.Null(approved.Reason);
    }

    [Fact]
    public async Task A_refused_save_records_nothing_and_a_successful_one_records_one_row()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var draft = await editorial.AsWriter().DraftedAsync(slug: "winter-stews");
        await editorial.DraftedAsync(slug: "summer-salads");

        var before = (await editorial.Host.AdminAuditAsync()).Count;

        // A slug another piece of the same kind holds.
        var refused = await editorial.Desk(desk => desk.SaveAsync(
            draft.Id, new SaveEditorialItemViewModel(draft.Version, "Winter stews", "summer-salads", null), Cancel));

        Assert.Equal(EditorialErrorCodes.SlugTaken, refused.Error?.Code);
        Assert.Equal(before, (await editorial.Host.AdminAuditAsync()).Count);

        var saved = await editorial.Desk(desk => desk.SaveAsync(
            draft.Id, new SaveEditorialItemViewModel(draft.Version, "Winter stews, revisited", null, null), Cancel));

        Assert.True(saved.Succeeded, saved.Error?.Code);
        Assert.Equal(before + 1, (await editorial.Host.AdminAuditAsync()).Count);
    }

    [Fact]
    public async Task Only_a_move_that_takes_words_records_them()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var draft = await editorial.AsWriter().DraftedAsync();

        // Words sent with a move that does not take any. The log is append-only and an account's erasure cannot
        // clear a reason, so a sentence that reached it on an approval would outlive the person it was about.
        var submitted = await editorial.MovedAsync(
            draft.Id, draft.Version, EditorialTransitions.Submit, note: "Something said in passing.");

        await editorial.AsEditor().MovedAsync(
            submitted.Id, submitted.Version, EditorialTransitions.Approve, note: "And again.");

        Assert.All(
            (await editorial.Host.AdminAuditAsync()).Where(row =>
                row.Action != AdminAuditActions.EditorialChangesRequested),
            row => Assert.Null(row.Reason));
    }

    [Fact]
    public void Every_editorial_action_belongs_to_editorial_and_names_the_roles_that_may_take_it()
    {
        var declared = AdminAuditActions.For("editorial");

        Assert.Equal(
            [
                AdminAuditActions.EditorialApproved,
                AdminAuditActions.EditorialArchived,
                AdminAuditActions.EditorialChangesRequested,
                AdminAuditActions.EditorialCreated,
                AdminAuditActions.EditorialPublished,
                AdminAuditActions.EditorialSaved,
                AdminAuditActions.EditorialScheduled,
                AdminAuditActions.EditorialSubmitted,
                AdminAuditActions.EditorialUnscheduled,

                // The test kitchen's own two (ED-01, RP.4.2), which are not moves through the workflow: a verdict on
                // a recipe is a fact about somebody else's page, not content the desk publishes.
                AdminAuditActions.RecipeTestRecorded,
                AdminAuditActions.RecipeTestWithdrawn,
            ],
            declared.Select(action => action.Name));

        // Only sending a piece back requires words, because its writer reads them. The test kitchen's notes are not
        // words of that kind: they belong to the verdict, where a cook reads them, and an append-only log an
        // account's erasure cannot clear a sentence from is no place for them (PC-367's rule).
        Assert.Equal(
            [AdminAuditActions.EditorialChangesRequested],
            declared.Where(action => action.RequiresReason).Select(action => action.Name));

        // Every move in the workflow table is a declared action, and the roles agree: the log refuses a row whose
        // actor holds none of the action's roles, so a table that disagreed with the catalogue would be a transition
        // nobody could take.
        Assert.All(EditorialTransitions.All, move =>
        {
            var action = AdminAuditActions.Of(move.AuditAction);
            Assert.NotNull(action);
            Assert.Equal("editorial", action.Service);
            Assert.Equal(move.RequiresNote, action.RequiresReason);
            Assert.All(move.Roles, role => Assert.Contains(role, action.Roles, StringComparer.Ordinal));
        });
    }
}
