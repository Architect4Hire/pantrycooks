using Microsoft.EntityFrameworkCore;
using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Identity.Contracts;
using PantryCooks.Identity.Domain.Managers.DataRights;
using PantryCooks.Identity.Tests.Support;

namespace PantryCooks.Identity.Tests.Accounts;

/// <summary>
/// The deletion workflow across services (PC-53): Identity erases its own rows at once and tells the services that
/// hold the account's data to erase theirs, then completes the deletion when every one of them has answered.
/// </summary>
/// <remarks>
/// Media (RP.1.1) is the first participant. The account's sign-in and address are gone the moment they ask; what
/// waits is the record that everybody is done, not the erasure.
/// </remarks>
public sealed class DeletionChoreographyTests : IAsyncLifetime
{
    private IdentityHost identity = null!;

    public async ValueTask InitializeAsync() => identity = await IdentityHost.CreateAsync();

    public async ValueTask DisposeAsync() => await identity.DisposeAsync();

    [Fact]
    public async Task Identity_tells_the_other_services_to_erase_in_the_erasures_own_transaction()
    {
        var accountId = await SignedUpAndDeletedAsync();

        var published = Assert.Single(
            await identity.Host.OutboxAsync(),
            row => row.EventType == "Identity.AccountDeletionRequested.v1");

        Assert.Equal("identity-events", published.Destination);
        Assert.Equal(accountId.ToString(), published.AccountId);

        // The opaque account id and an instant, and nothing of the person: no address, no name, no reason.
        Assert.Contains(accountId.ToString(), published.Body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("example.com", published.Body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task The_erasure_event_survives_the_erasure_of_the_accounts_own_messages()
    {
        var accountId = await SignedUpAndDeletedAsync();

        // TransportDataErasure deletes sent messages about the account and leaves unsent ones, because one of them
        // is the event that tells the other services to erase.
        await identity.Host.DispatchAsync();

        Assert.Single(
            identity.Host.Published,
            message => message.EventType == "Identity.AccountDeletionRequested.v1"
                && message.Properties["AccountId"].ToString() == accountId.ToString());
    }

    [Fact]
    public async Task The_deletion_completes_when_every_participant_has_answered_and_not_before()
    {
        var accountId = await SignedUpAndDeletedAsync();

        Assert.Null(await CompletedAtAsync(accountId));

        // Written over the list rather than over today's two services, so a service joining the workflow does not
        // need this test rewritten — only its own handler and its name on the list.
        var remaining = AccountDeletionParticipants.All.Count;

        foreach (var participant in AccountDeletionParticipants.All)
        {
            var completed = await identity.ErasureAnsweredAsync(accountId.ToString(), participant);

            // The point of the list: an account is not finished with while one service still holds its data.
            Assert.Equal(--remaining == 0, completed);
            Assert.Equal(remaining == 0 ? identity.Host.Clock.UtcNow : null, await CompletedAtAsync(accountId));
        }

        var answers = await identity.Host.QueryAsync(context => context.AccountDeletionAcknowledgements
            .Where(row => row.AccountId == accountId)
            .Select(row => row.Service)
            .ToListAsync());

        Assert.Equal(AccountDeletionParticipants.All.Order(StringComparer.Ordinal), answers.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task A_participants_answer_delivered_twice_completes_the_deletion_once()
    {
        var accountId = await SignedUpAndDeletedAsync();

        foreach (var participant in AccountDeletionParticipants.All)
        {
            await identity.ErasureAnsweredAsync(accountId.ToString(), participant);
        }

        var completedAt = await CompletedAtAsync(accountId);
        Assert.NotNull(completedAt);

        // Not "completed again": the instant stays the one it was finished at.
        Assert.False(await identity.ErasureAnsweredAsync(
            accountId.ToString(), AccountDeletionParticipants.All[0]));
        Assert.Equal(completedAt, await CompletedAtAsync(accountId));

        Assert.Equal(
            AccountDeletionParticipants.All.Count,
            await identity.Host.QueryAsync(context =>
                context.AccountDeletionAcknowledgements.CountAsync(row => row.AccountId == accountId)));
    }

    [Fact]
    public async Task One_participants_answer_alone_does_not_complete_a_deletion()
    {
        var accountId = await SignedUpAndDeletedAsync();

        // One answers and the others have not. Identity must not mark the account finished with: Recipes still holds
        // its projection of that account's photographs, credit lines and all, Catalog still names it as the editor of
        // every ingredient it changed (RP.3.1), Community still names it on what it submitted and on what it decided
        // as a moderator (RP.3.2), and the AI service still holds its allowance and the provenance of every provider
        // call it paid for (RP.3.3).
        //
        // Every participant but the last, in order, then the last: written from the list rather than naming the
        // services, so a participant added without this test being changed still proves what it is here to prove.
        foreach (var participant in AccountDeletionParticipants.All.SkipLast(1))
        {
            Assert.False(await identity.ErasureAnsweredAsync(accountId.ToString(), participant));
            Assert.Null(await CompletedAtAsync(accountId));
        }

        Assert.True(await identity.ErasureAnsweredAsync(accountId.ToString(), AccountDeletionParticipants.All[^1]));
        Assert.NotNull(await CompletedAtAsync(accountId));
    }

    [Fact]
    public async Task Every_participants_answer_reaches_identity_through_its_own_subscription()
    {
        var accountId = await SignedUpAndDeletedAsync();

        // Delivered the way a real answer arrives — the broker, the inbox, the handler — rather than by calling the
        // facade. A participant Identity waits for but has no consumer for would be completed and ignored
        // (MessageProcessor's "a type this source does not handle"), and its deletion would never finish: the gap
        // RP.3.2 left for Community until this test was written.
        foreach (var participant in AccountDeletionParticipants.All)
        {
            var delivered = await identity.DeliverErasureAnswerAsync(accountId.ToString(), participant);

            Assert.Equal(DeliveryKind.Completed, delivered.Kind);
            var recorded = await identity.Host.QueryAsync(context => context.AccountDeletionAcknowledgements
                .AnyAsync(row => row.AccountId == accountId && row.Service == participant));

            Assert.True(recorded, $"{participant}'s answer did not reach Identity.");
        }

        Assert.NotNull(await CompletedAtAsync(accountId));
    }

    [Fact]
    public async Task An_answer_from_a_service_the_deletion_does_not_wait_for_is_refused()
    {
        var accountId = await SignedUpAndDeletedAsync();

        // A message cannot vouch for which service sent it, so the participant is named in code and checked here.
        await Assert.ThrowsAsync<ArgumentException>(() => identity.ErasureAnsweredAsync(accountId.ToString(), "search"));
        Assert.Null(await CompletedAtAsync(accountId));
    }

    [Fact]
    public async Task An_answer_about_a_deletion_identity_has_no_tombstone_for_completes_nothing()
    {
        // A replay long after the fact is not evidence that a new deletion finished.
        Assert.False(await identity.ErasureAnsweredAsync(Guid.NewGuid().ToString(), AccountDeletionParticipants.Media));

        Assert.Empty(await identity.Host.QueryAsync(context => context.AccountDeletions.ToListAsync()));
    }

    [Fact]
    public async Task An_account_id_that_is_not_one_is_refused()
    {
        await Assert.ThrowsAsync<ArgumentException>(() =>
            identity.ErasureAnsweredAsync("not-an-account", AccountDeletionParticipants.Media));
    }

    [Fact]
    public void Every_participant_is_a_service_name_the_platform_uses()
    {
        Assert.NotEmpty(AccountDeletionParticipants.All);
        Assert.All(AccountDeletionParticipants.All, participant =>
            Assert.Equal(participant.ToLowerInvariant(), participant));
    }

    private async Task<Guid> SignedUpAndDeletedAsync()
    {
        var accountId = await identity.ConfirmedAccountAsync("sam@example.com");
        await identity.SignedInAgreeingAsync(accountId);

        var deleted = await identity.DataRights(rights =>
            rights.DeleteAccountAsync(new DeleteAccountViewModel(IdentityHost.Password), CancellationToken.None));
        Assert.True(deleted.Succeeded, deleted.Error?.Code);

        return accountId;
    }

    private Task<DateTimeOffset?> CompletedAtAsync(Guid accountId) => identity.Host.QueryAsync(context =>
        context.AccountDeletions.Where(row => row.AccountId == accountId).Select(row => row.CompletedAt).SingleAsync());
}
