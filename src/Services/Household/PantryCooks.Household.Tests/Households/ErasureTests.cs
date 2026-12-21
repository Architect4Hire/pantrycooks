using PantryCooks.BuildingBlocks.Testing;
using PantryCooks.Household.Domain.Managers.Households;
using PantryCooks.Household.Tests.Support;
using static PantryCooks.Household.Tests.Support.HouseholdHost;

namespace PantryCooks.Household.Tests.Households;

/// <summary>Household's part of an account's deletion (PC-53, PC-411).</summary>
public sealed class ErasureTests : IAsyncLifetime
{
    private readonly Guid robert = Guid.CreateVersion7();
    private readonly Guid sam = Guid.CreateVersion7();
    private readonly Guid alex = Guid.CreateVersion7();

    private HouseholdHost host = null!;

    public async ValueTask InitializeAsync() => host = await CreateAsync();

    public async ValueTask DisposeAsync() => await host.DisposeAsync();

    [Fact]
    public async Task An_owners_deletion_passes_the_household_to_whoever_has_been_there_longest()
    {
        var slug = await host.SharedAsync(robert);
        await host.JoinedAsync(robert, slug, sam, "Sam");
        await host.JoinedAsync(robert, slug, alex, "Alex");
        var token = await host.LinkTokenAsync(robert, slug);
        await host.ListAsync(robert);

        Assert.Equal(DeliveryKind.Completed, (await host.DeletedAsync(robert)).Kind);

        var after = Succeeded(await host.Read(alex, slug));
        Assert.Equal([("Sam", HouseholdRoles.Owner), ("Alex", HouseholdRoles.Member)],
            after.Members.Select(member => (member.Name!, member.Role)));
        Assert.Equal(2, (await host.ListAsync(sam)).Single(household => household.Slug == slug).MemberCount);

        // What the deleted owner had handed out is dead, and the new one can hand out their own.
        Refused(await host.Accept(Guid.CreateVersion7(), token), HouseholdErrorCodes.InvitationNotFound);
        Succeeded(await host.Invite(sam, slug));
    }

    [Fact]
    public async Task Nothing_the_service_holds_names_a_deleted_account_but_its_tombstone()
    {
        var mine = await host.SharedAsync(robert);
        var theirs = await host.SharedAsync(sam, "Sam's");
        await host.JoinedAsync(robert, mine, sam, "Sam");
        await host.JoinedAsync(sam, theirs, robert, "Robert elsewhere");
        await host.Invite(robert, mine, "alex@example.com");
        await host.ListAsync(robert);

        await host.DeletedAsync(robert);

        Assert.DoesNotContain(await host.RowsAsync<HouseholdMember>(), row => row.AccountId == robert);
        Assert.DoesNotContain(await host.RowsAsync<HouseholdRoot>(), row => row.PersonalAccountId == robert);
        Assert.DoesNotContain(await host.RowsAsync<InvitationMade>(), row => row.AccountId == robert);
        Assert.DoesNotContain(await host.RowsAsync<HouseholdInvitation>(), row => row.InvitedByAccountId == robert);
        var activity = await host.RowsAsync<HouseholdActivity>();
        Assert.DoesNotContain(activity, row => row.SubjectAccountId == robert || row.ActorAccountId == robert);
        Assert.Contains(activity, row => row.Kind == HouseholdActivityKinds.Inherited && row.SubjectAccountId == sam && row.ActorAccountId is null);

        Assert.Equal(robert, Assert.Single(await host.RowsAsync<HouseholdAccountErasure>()).AccountId);

        // Sam's household never belonged to Robert, so nothing of it moved.
        Assert.Equal(HouseholdRoles.Owner, Assert.Single(Succeeded(await host.Read(sam, theirs)).Members).Role);
    }

    [Fact]
    public async Task A_household_with_nobody_left_goes_with_them()
    {
        await host.SharedAsync(robert);
        await host.ListAsync(robert);

        await host.DeletedAsync(robert);

        Assert.Empty(await host.RowsAsync<HouseholdRoot>());
        Assert.Empty(await host.RowsAsync<HouseholdActivity>());
    }

    [Fact]
    public async Task It_answers_identity_once_even_for_an_account_it_never_heard_of()
    {
        await host.DeletedAsync(robert);

        var answer = Assert.Single(await host.Host.OutboxAsync());
        Assert.Equal(("Household.AccountDataErased.v1", "household-events", robert.ToString()),
            (answer.EventType, answer.Destination, answer.AccountId));
    }

    [Fact]
    public async Task Asked_twice_it_erases_once_and_answers_again()
    {
        var slug = await host.SharedAsync(robert);
        await host.JoinedAsync(robert, slug, sam, "Sam");

        await host.DeletedAsync(robert);
        Assert.Equal(DeliveryKind.Completed, (await host.DeletedAsync(robert)).Kind);

        Assert.Equal(1, (await host.ListAsync(sam)).Single(household => household.Slug == slug).MemberCount);
        Assert.Single(await host.RowsAsync<HouseholdAccountErasure>());
    }

    [Fact]
    public async Task A_deleted_account_is_given_nothing_again()
    {
        var slug = await host.SharedAsync(sam, "Sam's", "Sam");
        var token = await host.LinkTokenAsync(sam, slug);
        await host.DeletedAsync(robert);

        // The registration, delivered after the deletion that followed it.
        Assert.Equal(DeliveryKind.Completed, (await host.RegisteredAsync(robert)).Kind);

        // And the session, which the gateway checks again only every few minutes.
        Assert.False((await host.Create(robert)).Succeeded);
        Refused(await host.Accept(robert, token), HouseholdErrorCodes.NotFound);

        Assert.DoesNotContain(await host.RowsAsync<HouseholdMember>(), row => row.AccountId == robert);
        Assert.Equal(1, (await host.ListAsync(sam)).Single(household => household.Slug == slug).MemberCount);

        // The place it nearly took, and the invitation, are both still there for somebody else.
        Succeeded(await host.Accept(alex, token, "Alex"));
    }
}
