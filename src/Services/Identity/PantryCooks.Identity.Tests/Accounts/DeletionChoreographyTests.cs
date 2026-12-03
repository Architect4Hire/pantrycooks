using Microsoft.EntityFrameworkCore;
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
    public async Task The_deletion_completes_when_every_participant_has_answered()
    {
        var accountId = await SignedUpAndDeletedAsync();

        Assert.Null(await CompletedAtAsync(accountId));

        var completed = await identity.ErasureAnsweredAsync(accountId.ToString(), AccountDeletionParticipants.Media);

        Assert.True(completed);
        Assert.Equal(identity.Host.Clock.UtcNow, await CompletedAtAsync(accountId));

        var answer = await identity.Host.QueryAsync(context =>
            context.AccountDeletionAcknowledgements.SingleAsync(row => row.AccountId == accountId));
        Assert.Equal(AccountDeletionParticipants.Media, answer.Service);
    }

    [Fact]
    public async Task A_participants_answer_delivered_twice_completes_the_deletion_once()
    {
        var accountId = await SignedUpAndDeletedAsync();

        Assert.True(await identity.ErasureAnsweredAsync(accountId.ToString(), AccountDeletionParticipants.Media));
        var completedAt = await CompletedAtAsync(accountId);

        // Not "completed again": the instant stays the one it was finished at.
        Assert.False(await identity.ErasureAnsweredAsync(accountId.ToString(), AccountDeletionParticipants.Media));
        Assert.Equal(completedAt, await CompletedAtAsync(accountId));

        Assert.Equal(1, await identity.Host.QueryAsync(context =>
            context.AccountDeletionAcknowledgements.CountAsync(row => row.AccountId == accountId)));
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
