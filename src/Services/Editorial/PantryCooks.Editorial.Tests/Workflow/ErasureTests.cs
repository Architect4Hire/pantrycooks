using System.Text.Json;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Editorial.Contracts;
using PantryCooks.Editorial.Domain.Managers.Workflow;
using PantryCooks.Editorial.Tests.Support;

namespace PantryCooks.Editorial.Tests.Workflow;

/// <summary>
/// Editorial's part of an account's deletion (PC-53): every piece it wrote loses its byline and keeps its place, and
/// Editorial answers, in the same transaction.
/// </summary>
public sealed class ErasureTests
{
    [Fact]
    public async Task A_deleted_writers_pieces_keep_their_place_and_lose_the_writer()
    {
        await using var editorial = await EditorialHost.CreateAsync();

        var draft = await editorial.AsWriter().DraftedAsync(slug: "winter-stews");
        var published = await editorial.ApprovedAsync("summer-salads");
        await editorial.AsPublisher().MovedAsync(
            published.Id, published.Version, EditorialTransitions.Publish);

        var delivered = await editorial.DeliverDeletionAsync(editorial.WriterAccountId);
        Assert.Equal(DeliveryKind.Completed, delivered.Kind);

        // Both rows stay: a published article is content the site keeps and it loses its byline (PC-137's rule), and
        // a draft deleted out from under an editor's review would be a URL that stopped working because somebody
        // closed their account.
        var draftRow = await editorial.RowAsync(draft.Id);
        var publishedRow = await editorial.RowAsync(published.Id);

        Assert.Null(draftRow.Writer);
        Assert.Null(publishedRow.Writer);
        Assert.Equal(EditorialStates.Draft, draftRow.State);
        Assert.Equal(EditorialStates.Published, publishedRow.State);
    }

    [Fact]
    public async Task The_editors_words_go_with_the_writer_they_were_written_to()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        var draft = await editorial.AsWriter().DraftedAsync();
        var submitted = await editorial.MovedAsync(draft.Id, draft.Version, EditorialTransitions.Submit);

        await editorial.AsEditor().MovedAsync(
            submitted.Id, submitted.Version, EditorialTransitions.RequestChanges, note: "Tighten the standfirst.");

        Assert.NotNull((await editorial.RowAsync(draft.Id)).Note);

        await editorial.DeliverDeletionAsync(editorial.WriterAccountId);

        // There is nobody left to read them. What the desk did is still in the admin audit log, which is the record of
        // the platform's own actions.
        Assert.Null((await editorial.RowAsync(draft.Id)).Note);
        Assert.Contains(
            await editorial.Host.AdminAuditAsync(),
            row => row.Action == BuildingBlocks.Audit.AdminAuditActions.EditorialChangesRequested);
    }

    [Fact]
    public async Task Editorial_answers_identity_in_the_same_transaction_as_the_erasure()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        await editorial.AsWriter().DraftedAsync();

        await editorial.DeliverDeletionAsync(editorial.WriterAccountId);

        var answer = Assert.Single(
            await editorial.EventsAsync(),
            row => row.EventType == "Editorial.AccountDataErased.v1");

        var payload = JsonSerializer.Deserialize<AccountDataErasedV1>(
            answer.Body, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

        Assert.Equal(editorial.WriterAccountId.ToString(), payload.AccountId);
    }

    [Fact]
    public async Task An_account_that_never_wrote_anything_still_answers()
    {
        await using var editorial = await EditorialHost.CreateAsync();

        var delivered = await editorial.DeliverDeletionAsync(Guid.CreateVersion7());

        // Identity is owed a reply from every participating service, and "nothing to erase" is a complete answer.
        Assert.Equal(DeliveryKind.Completed, delivered.Kind);
        Assert.Single(await editorial.EventsAsync());
    }

    [Fact]
    public async Task A_redelivered_deletion_erases_once_and_answers_once()
    {
        await using var editorial = await EditorialHost.CreateAsync();
        await editorial.AsWriter().DraftedAsync();

        var messageId = Guid.CreateVersion7();
        await editorial.DeliverDeletionAsync(editorial.WriterAccountId, envelope => envelope.MessageId = messageId);
        var again = await editorial.DeliverDeletionAsync(
            editorial.WriterAccountId, envelope => envelope.MessageId = messageId);

        Assert.Equal(DeliveryKind.Completed, again.Kind);
        Assert.Single(await editorial.EventsAsync());
        Assert.Equal(1, await editorial.Host.InboxCountAsync());
    }

    [Fact]
    public async Task An_account_id_that_is_not_one_is_dead_lettered_rather_than_retried()
    {
        await using var editorial = await EditorialHost.CreateAsync();

        var delivered = await editorial.Host.DeliverAsync(
            new Identity.Contracts.AccountDeletionRequestedV1("not-an-account", editorial.Host.Clock.UtcNow));

        // An id that is not one will never become one, however often it is delivered.
        Assert.Equal(DeliveryKind.DeadLettered, delivered.Kind);
        Assert.Empty(await editorial.EventsAsync());
    }
}
